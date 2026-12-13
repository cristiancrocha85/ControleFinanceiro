using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;
using ControleFinanceiro.Repositorios;

namespace ControleFinanceiro.ViewModels
{
    public class PlanejamentoViewModel : PaginaBase
    {
        public PlanejamentoViewModel(MainViewModel principal) : base(principal)
        {
            EditarMesCommand = new RelayCommand(p => { if (p is CartaoMes m) SelecionarMes(m.Mes); });
            SalvarPrevistaCommand = new RelayCommand(SalvarPrevista);
            RemoverPrevistaCommand = new RelayCommand(RemoverPrevista);
            EditarLimiteCommand = new RelayCommand(p => { if (p is LinhaOrcamento o) SelecionarCategoria(o.CategoriaId); });
            SalvarLimiteCommand = new RelayCommand(SalvarLimite);
            RemoverLimiteCommand = new RelayCommand(RemoverLimite);
        }

        public override string Titulo => "Planejamento";
        public override string Subtitulo => "Receita prevista, orçamento por categoria e projeção de saldo";

        // ================================================================ receita prevista
        public string TituloAno { get; private set; }
        public string PrevistoAno { get; private set; }
        public List<CartaoMes> MesesAno { get; private set; }

        private int _mesEditando;
        public string MesEditandoNome { get; private set; }

        private string _valorPrevisto;
        public string ValorPrevisto { get => _valorPrevisto; set => Set(ref _valorPrevisto, value); }

        private bool _repetirAteDezembro;
        public bool RepetirAteDezembro { get => _repetirAteDezembro; set => Set(ref _repetirAteDezembro, value); }

        // ================================================================ orçamento
        public string TituloOrcamento { get; private set; }
        public List<LinhaOrcamento> Orcamento { get; private set; }
        public List<Categoria> CategoriasDespesa { get; private set; }

        private Categoria _categoriaLimite;
        public Categoria CategoriaLimite
        {
            get => _categoriaLimite;
            set
            {
                if (!Set(ref _categoriaLimite, value)) return;
                ValorLimite = value?.LimiteMensal.HasValue == true ? Dinheiro.Numero(value.LimiteMensal.Value, 2) : "";
            }
        }

        private string _valorLimite;
        public string ValorLimite { get => _valorLimite; set => Set(ref _valorLimite, value); }

        // ================================================================ projeção
        public string TituloProjecao { get; private set; }
        public List<LinhaProjecao> Projecao { get; private set; }
        public string ProjecaoTotal { get; private set; }
        public string ProjecaoNota { get; private set; }

        public RelayCommand EditarMesCommand { get; }
        public RelayCommand SalvarPrevistaCommand { get; }
        public RelayCommand RemoverPrevistaCommand { get; }
        public RelayCommand EditarLimiteCommand { get; }
        public RelayCommand SalvarLimiteCommand { get; }
        public RelayCommand RemoverLimiteCommand { get; }

        public override void Carregar()
        {
            int ano = InicioMes.Year;
            DateTime hoje = DateTime.Today;

            // ---- Receita prevista × realizada (12 meses do ano)
            var previstas = PlanejamentoRepo.ReceitaPrevista(ano);
            var realizadas = LancamentoRepo.TotaisPorMes(new DateTime(ano, 1, 1), new DateTime(ano, 12, 31));
            TituloAno = $"Receita prevista × realizada — {ano}";
            PrevistoAno = "Previsto no ano: " + Dinheiro.Formatar(previstas.Values.Sum());
            MesesAno = Enumerable.Range(1, 12).Select(m =>
            {
                bool temPrev = previstas.TryGetValue(m, out decimal prev);
                bool temReal = realizadas.TryGetValue($"{ano:0000}-{m:00}", out var real);
                bool futuro = new DateTime(ano, m, 1) > hoje;
                bool selecionado = m == InicioMes.Month;
                string realTexto;
                string tom;
                if (temReal && real.Receita > 0)
                {
                    realTexto = (futuro ? "lançado " : "realizado ") + Dinheiro.Formatar(real.Receita);
                    tom = !temPrev ? "suave" : (real.Receita >= prev ? "pos" : (futuro ? "suave" : "neg"));
                }
                else
                {
                    realTexto = futuro ? "ainda não realizado" : "nada recebido";
                    tom = "suave";
                }
                return new CartaoMes
                {
                    Mes = m,
                    Nome = Dinheiro.NomeMesCurto(m) + (selecionado ? " · selecionado" : ""),
                    Previsto = temPrev ? Dinheiro.Formatar(prev) : "sem previsão",
                    Realizado = realTexto,
                    TomRealizado = tom,
                    TomCartao = selecionado ? "destaque" : null
                };
            }).ToList();
            if (_mesEditando == 0) SelecionarMes(InicioMes.Month);
            else SelecionarMes(_mesEditando);

            // ---- Orçamento por categoria
            TituloOrcamento = "Orçamento por categoria — " + Dinheiro.NomeMes(InicioMes.Month).ToLower(Dinheiro.PtBr);
            var gastos = LancamentoRepo.DespesasPorCategoria(InicioMes, FimMes);
            CategoriasDespesa = CategoriaRepo.Listar("D");
            Orcamento = gastos.Where(g => g.Limite.HasValue && g.Limite.Value > 0)
                .Select(g =>
                {
                    decimal frac = g.Total / g.Limite.Value;
                    return new LinhaOrcamento
                    {
                        CategoriaId = g.CategoriaId,
                        Nome = g.Nome,
                        Gasto = Dinheiro.Formatar(g.Total),
                        Limite = "de " + Dinheiro.Formatar(g.Limite.Value),
                        Resta = g.Total > g.Limite.Value
                            ? "passou " + Dinheiro.Formatar(g.Total - g.Limite.Value)
                            : "restam " + Dinheiro.Formatar(g.Limite.Value - g.Total),
                        Percentual = (double)Math.Min(100m, frac * 100m),
                        Tom = frac > 1m ? "neg" : (frac >= 0.9m ? "aviso" : "pos")
                    };
                })
                .OrderByDescending(o => o.Percentual)
                .ToList();
            int? catSel = CategoriaLimite?.Id;
            _categoriaLimite = CategoriasDespesa.FirstOrDefault(c => c.Id == catSel) ?? CategoriasDespesa.FirstOrDefault();
            ValorLimite = _categoriaLimite?.LimiteMensal.HasValue == true ? Dinheiro.Numero(_categoriaLimite.LimiteMensal.Value, 2) : "";

            // ---- Projeção por conta até o fim do mês
            TituloProjecao = $"Projeção para {FimMes:dd/MM}";
            var contas = ContaBancariaRepo.Listar();
            var saldos = ContaBancariaRepo.Saldos();
            var pendentes = LancamentoRepo.PendentesPorConta(FimMes);
            var abertas = ContaPagarRepo.AbertasAte(FimMes);
            var faturas = CartaoRepo.FaturasAPagarAte(FimMes);

            var linhas = new List<LinhaProjecao>();
            decimal total = 0m;
            foreach (var c in contas)
            {
                decimal atual = saldos.TryGetValue(c.Id, out var s) ? s : c.SaldoInicial;
                pendentes.TryGetValue(c.Id, out var pend);
                decimal contasDaConta = abertas.Where(a => a.ContaId == c.Id).Sum(a => a.Valor)
                                        + faturas.Where(f => f.Cartao.ContaPagamentoId == c.Id).Sum(f => f.Total);
                decimal receber = pend.Receber;
                decimal pagar = pend.Pagar + contasDaConta;
                decimal fim = atual + receber - pagar;
                total += fim;
                linhas.Add(new LinhaProjecao
                {
                    Nome = c.Nome,
                    Atual = "Hoje " + Dinheiro.Formatar(atual),
                    Receber = "+ " + Dinheiro.Formatar(receber),
                    Pagar = "− " + Dinheiro.Formatar(pagar),
                    Fim = Dinheiro.Formatar(fim),
                    Tom = fim < 0 ? "neg" : null
                });
            }

            decimal semConta = abertas.Where(a => !a.ContaId.HasValue || contas.All(c => c.Id != a.ContaId)).Sum(a => a.Valor)
                               + faturas.Where(f => !f.Cartao.ContaPagamentoId.HasValue || contas.All(c => c.Id != f.Cartao.ContaPagamentoId)).Sum(f => f.Total);
            if (semConta > 0)
            {
                total -= semConta;
                linhas.Add(new LinhaProjecao
                {
                    Nome = "Contas sem conta definida",
                    Atual = "",
                    Receber = "",
                    Pagar = "− " + Dinheiro.Formatar(semConta),
                    Fim = "− " + Dinheiro.Formatar(semConta),
                    Tom = "neg"
                });
            }

            decimal prevMes = PlanejamentoRepo.ReceitaPrevista(InicioMes.Year, InicioMes.Month) ?? 0m;
            decimal lancadoMes = LancamentoRepo.Somar(TipoLancamento.Receita, InicioMes, FimMes, efetivado: null);
            decimal falta = Math.Max(0m, prevMes - lancadoMes);
            ProjecaoNota = falta > 0
                ? $"Inclui {Dinheiro.Formatar(falta)} de receita prevista que ainda não foi lançada."
                : null;
            total += falta;

            Projecao = linhas;
            ProjecaoTotal = Dinheiro.Formatar(total);

            OnPropertyChanged(string.Empty);
        }

        private void SelecionarMes(int mes)
        {
            _mesEditando = mes;
            MesEditandoNome = $"Receita prevista de {Dinheiro.NomeMes(mes).ToLower(Dinheiro.PtBr)} de {InicioMes.Year}";
            decimal? v = PlanejamentoRepo.ReceitaPrevista(InicioMes.Year, mes);
            ValorPrevisto = v.HasValue ? Dinheiro.Numero(v.Value, 2) : "";
            RepetirAteDezembro = false;
            OnPropertyChanged(nameof(MesEditandoNome));
        }

        private void SalvarPrevista()
        {
            if (!Dinheiro.TentarLer(ValorPrevisto, out decimal v) || v < 0)
            {
                Mensagens.Atencao("Informe um valor válido, por exemplo 9.200,00.");
                return;
            }
            if (RepetirAteDezembro) PlanejamentoRepo.RepetirAteDezembro(InicioMes.Year, _mesEditando, v);
            else PlanejamentoRepo.GravarReceitaPrevista(InicioMes.Year, _mesEditando, v);
            Mensagens.Aviso("Receita prevista salva");
            Carregar();
        }

        private void RemoverPrevista()
        {
            PlanejamentoRepo.GravarReceitaPrevista(InicioMes.Year, _mesEditando, null);
            Mensagens.Aviso("Previsão removida");
            Carregar();
        }

        private void SelecionarCategoria(int id)
        {
            CategoriaLimite = CategoriasDespesa?.FirstOrDefault(c => c.Id == id);
        }

        private void SalvarLimite()
        {
            if (CategoriaLimite == null) return;
            if (!Dinheiro.TentarLer(ValorLimite, out decimal v) || v <= 0)
            {
                Mensagens.Atencao("Informe um limite válido, por exemplo 1.400,00.");
                return;
            }
            CategoriaRepo.DefinirLimite(CategoriaLimite.Id, v);
            Mensagens.Aviso("Limite salvo");
            Carregar();
        }

        private void RemoverLimite()
        {
            if (CategoriaLimite == null) return;
            CategoriaRepo.DefinirLimite(CategoriaLimite.Id, null);
            Mensagens.Aviso("Limite removido");
            Carregar();
        }

        public class CartaoMes
        {
            public int Mes { get; set; }
            public string Nome { get; set; }
            public string Previsto { get; set; }
            public string Realizado { get; set; }
            public string TomRealizado { get; set; }
            public string TomCartao { get; set; }
        }

        public class LinhaOrcamento
        {
            public int CategoriaId { get; set; }
            public string Nome { get; set; }
            public string Gasto { get; set; }
            public string Limite { get; set; }
            public string Resta { get; set; }
            public double Percentual { get; set; }
            public string Tom { get; set; }
        }

        public class LinhaProjecao
        {
            public string Nome { get; set; }
            public string Atual { get; set; }
            public string Receber { get; set; }
            public string Pagar { get; set; }
            public string Fim { get; set; }
            public string Tom { get; set; }
        }
    }
}
