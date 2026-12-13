using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;
using ControleFinanceiro.Repositorios;
using ControleFinanceiro.Servicos;

namespace ControleFinanceiro.ViewModels
{
    public class PainelViewModel : PaginaBase
    {
        public PainelViewModel(MainViewModel principal) : base(principal)
        {
            VerContasCommand = new RelayCommand(() => Principal.IrPara("contas"));
            VerPlanejamentoCommand = new RelayCommand(() => Principal.IrPara("planejamento"));
            VerInvestimentosCommand = new RelayCommand(() => Principal.IrPara("investimentos"));
            SincronizarCelularCommand = new AsyncCommand(SincronizarCelularAsync);
        }

        // ---- app do celular (atalho para não precisar ir em Configurações)
        public bool CelularLigado => AppCelularServico.Ligado;
        private string _celularStatus;
        public string CelularStatus { get => _celularStatus; private set => Set(ref _celularStatus, value); }
        public AsyncCommand SincronizarCelularCommand { get; }

        private void AtualizarCelular()
        {
            OnPropertyChanged(nameof(CelularLigado));
            string em = ConfigRepo.Ler("app_celular_em", "");
            CelularStatus = string.IsNullOrEmpty(em) ? "App do celular: ainda não sincronizou" : $"App do celular · última sincronização {em}";
        }

        private async Task SincronizarCelularAsync()
        {
            CelularStatus = "App do celular · sincronizando…";
            try
            {
                var r = await AppCelularServico.SincronizarAsync();
                int n = r.Importados + r.Corrigidos;
                Mensagens.Aviso(n == 0 ? "Celular sincronizado: nada novo" : n == 1 ? "1 lançamento do celular importado" : $"{n} lançamentos do celular importados");
                if (r.Avisos.Count > 0) Mensagens.Atencao("Com erro (ficam em pendentes\\erros, com o motivo):\n" + string.Join("\n", r.Avisos), "App do celular");
                if (n > 0) Carregar(); else AtualizarCelular();
            }
            catch (Exception ex)
            {
                AtualizarCelular();
                Mensagens.Atencao("Não foi possível sincronizar com a pasta do celular:\n\n" + ex.Message, "App do celular");
            }
        }

        public override string Titulo => "Painel";
        public override string Subtitulo => "Visão geral de " + Dinheiro.MesAno(InicioMes).ToLower(Dinheiro.PtBr);

        // Cartões
        public string SaldoTotal { get; private set; }
        public string SaldoFimMes { get; private set; }
        public string ReceitaRealizada { get; private set; }
        public double ReceitaPct { get; private set; }
        public string ReceitaTexto { get; private set; }
        public string DespesaRealizada { get; private set; }
        public double DespesaPct { get; private set; }
        public string DespesaTexto { get; private set; }
        public string DespesaTom { get; private set; }
        public string VencendoTotal { get; private set; }
        public string VencendoTexto { get; private set; }
        public string VencidasTexto { get; private set; }

        // Listas
        public List<BarraMes> Meses { get; private set; }
        public List<LinhaBanco> Bancos { get; private set; }
        public List<LinhaVencimento> Vencimentos { get; private set; }
        public List<LinhaCategoria> Categorias { get; private set; }
        public bool SemBancos => Bancos == null || Bancos.Count == 0;
        public bool SemVencimentos => Vencimentos == null || Vencimentos.Count == 0;
        public bool SemGastos => Categorias == null || Categorias.Count == 0;

        // Patrimônio
        public string PatrimonioTotal { get; private set; }
        public List<LinhaPatrimonio> PatrimonioPartes { get; private set; } = new List<LinhaPatrimonio>();

        public RelayCommand VerInvestimentosCommand { get; }
        public RelayCommand VerContasCommand { get; }
        public RelayCommand VerPlanejamentoCommand { get; }

        public override void Carregar()
        {
            AtualizarCelular();
            DateTime ini = InicioMes, fim = FimMes, hoje = DateTime.Today;

            // ---- Saldos e projeção
            var contas = ContaBancariaRepo.Listar();
            var saldos = ContaBancariaRepo.Saldos();
            var saldosFim = ContaBancariaRepo.Saldos(fim);
            var abertasAteFim = ContaPagarRepo.AbertasAte(fim);
            var faturasAteFim = CartaoRepo.FaturasAPagarAte(fim);

            decimal receitaPrevista = PlanejamentoRepo.ReceitaPrevista(ini.Year, ini.Month) ?? 0m;
            decimal receitaLancada = LancamentoRepo.Somar(TipoLancamento.Receita, ini, fim, efetivado: null);
            decimal receitaAindaNaoLancada = Math.Max(0m, receitaPrevista - receitaLancada);

            decimal saldoTotal = contas.Sum(c => saldos.TryGetValue(c.Id, out var s) ? s : c.SaldoInicial);
            decimal saldoFim = contas.Sum(c => saldosFim.TryGetValue(c.Id, out var s) ? s : c.SaldoInicial)
                               - abertasAteFim.Sum(c => c.Valor) - faturasAteFim.Sum(f => f.Total) + receitaAindaNaoLancada;

            SaldoTotal = Dinheiro.Formatar(saldoTotal);
            SaldoFimMes = Dinheiro.Formatar(saldoFim);

            Bancos = contas.Select(c =>
            {
                decimal atual = saldos.TryGetValue(c.Id, out var s) ? s : c.SaldoInicial;
                decimal projetado = (saldosFim.TryGetValue(c.Id, out var sf) ? sf : c.SaldoInicial)
                                    - abertasAteFim.Where(a => a.ContaId == c.Id).Sum(a => a.Valor)
                                    - faturasAteFim.Where(f => f.Cartao.ContaPagamentoId == c.Id).Sum(f => f.Total);
                return new LinhaBanco
                {
                    Sigla = c.Sigla,
                    Nome = c.Nome,
                    Tipo = c.Tipo,
                    Saldo = Dinheiro.Formatar(atual),
                    Projecao = Dinheiro.Formatar(projetado),
                    Tom = atual < 0 ? "neg" : null
                };
            }).ToList();

            // ---- Receitas
            decimal receitaReal = LancamentoRepo.Somar(TipoLancamento.Receita, ini, fim, efetivado: true);
            ReceitaRealizada = Dinheiro.Formatar(receitaReal);
            decimal baseReceita = receitaPrevista > 0 ? receitaPrevista : receitaLancada;
            ReceitaPct = baseReceita > 0 ? (double)Math.Min(100m, receitaReal / baseReceita * 100m) : 0;
            ReceitaTexto = receitaPrevista > 0
                ? $"{Dinheiro.Percentual(receitaReal / receitaPrevista)} de {Dinheiro.Formatar(receitaPrevista)} previstos"
                : "Sem receita prevista para o mês";

            // ---- Despesas
            decimal despesaReal = LancamentoRepo.Somar(TipoLancamento.Despesa, ini, fim, efetivado: true);
            DespesaRealizada = Dinheiro.Formatar(despesaReal);
            var porCategoria = LancamentoRepo.DespesasPorCategoria(ini, fim);
            decimal orcamento = porCategoria.Where(c => c.Limite.HasValue).Sum(c => c.Limite.Value);
            if (orcamento > 0)
            {
                decimal frac = despesaReal / orcamento;
                DespesaPct = (double)Math.Min(100m, frac * 100m);
                DespesaTexto = $"{Dinheiro.Percentual(frac)} do orçamento de {Dinheiro.Formatar(orcamento)}";
                DespesaTom = frac > 1m ? "aviso" : "neg";
            }
            else
            {
                decimal previsto = LancamentoRepo.Somar(TipoLancamento.Despesa, ini, fim, efetivado: null)
                                   + ContaPagarRepo.AbertasEntre(ini, fim).Sum(c => c.Valor);
                DespesaPct = previsto > 0 ? (double)Math.Min(100m, despesaReal / previsto * 100m) : 0;
                DespesaTexto = $"{Dinheiro.Formatar(previsto)} previstos no mês";
                DespesaTom = "neg";
            }

            // ---- Vencimentos
            var proximas = ContaPagarRepo.AbertasAte(hoje.AddDays(7));
            int vencidas = proximas.Count(c => c.Vencimento < hoje);
            VencendoTotal = Dinheiro.Formatar(proximas.Sum(c => c.Valor));
            VencendoTexto = proximas.Count == 1 ? "1 conta" : $"{proximas.Count} contas";
            VencidasTexto = vencidas == 0 ? null : (vencidas == 1 ? "1 vencida" : $"{vencidas} vencidas");

            Vencimentos = ContaPagarRepo.AbertasAte(hoje.AddDays(20)).Take(6).Select(c =>
            {
                int dias = (c.Vencimento - hoje).Days;
                string status, tom;
                if (dias < 0) { status = $"{-dias} {(dias == -1 ? "dia" : "dias")} de atraso"; tom = "neg"; }
                else if (dias == 0) { status = "vence hoje"; tom = "aviso"; }
                else if (dias <= 3) { status = $"em {dias} {(dias == 1 ? "dia" : "dias")}"; tom = "aviso"; }
                else { status = $"em {dias} dias"; tom = null; }
                return new LinhaVencimento
                {
                    Dia = c.Vencimento.Day.ToString("00"),
                    Mes = Dinheiro.NomeMesCurto(c.Vencimento.Month).ToUpper(Dinheiro.PtBr),
                    Nome = c.Descricao,
                    Categoria = JuntarCategoria(c.CategoriaNome, c.SubcategoriaNome),
                    Status = status,
                    Tom = tom,
                    Valor = Dinheiro.Formatar(c.Valor)
                };
            }).ToList();

            // ---- Gastos por categoria
            decimal totalGasto = porCategoria.Sum(c => c.Total);
            decimal maior = porCategoria.Count > 0 ? porCategoria.Max(c => c.Total) : 0m;
            Categorias = porCategoria.Where(c => c.Total > 0).Take(7).Select(c => new LinhaCategoria
            {
                Nome = c.Nome,
                Cor = c.Cor,
                Valor = Dinheiro.Formatar(c.Total),
                Percentual = totalGasto > 0 ? Dinheiro.Percentual(c.Total / totalGasto) : "0%",
                Largura = maior > 0 ? (double)(c.Total / maior * 100m) : 0
            }).ToList();

            // ---- Gráfico dos últimos 6 meses
            DateTime inicioGrafico = ini.AddMonths(-5);
            var totais = LancamentoRepo.TotaisPorMes(inicioGrafico, fim);
            decimal maxValor = totais.Count == 0 ? 0m : totais.Values.Max(v => Math.Max(v.Receita, v.Despesa));
            const double alturaMax = 170;
            Meses = Enumerable.Range(0, 6).Select(i =>
            {
                DateTime m = inicioGrafico.AddMonths(i);
                totais.TryGetValue(m.ToString("yyyy-MM"), out var t);
                return new BarraMes
                {
                    Nome = Dinheiro.NomeMesCurto(m.Month),
                    // altura proporcional ao maior valor dos 6 meses; mês sem valor: coluna some;
                    // valor muito pequeno: 2px só para não sumir (o valor exato aparece escrito embaixo)
                    AlturaReceita = maxValor > 0 && t.Receita > 0 ? Math.Max(2, (double)(t.Receita / maxValor) * alturaMax) : 0,
                    AlturaDespesa = maxValor > 0 && t.Despesa > 0 ? Math.Max(2, (double)(t.Despesa / maxValor) * alturaMax) : 0,
                    ValorReceita = t.Receita > 0 ? Compacto(t.Receita) : "—",
                    ValorDespesa = t.Despesa > 0 ? Compacto(t.Despesa) : "—",
                    DicaReceita = "Receitas: " + Dinheiro.Formatar(t.Receita),
                    DicaDespesa = "Despesas: " + Dinheiro.Formatar(t.Despesa),
                    Atual = i == 5
                };
            }).ToList();

            // ---- Patrimônio total (contas + investimentos + cripto)
            var pat = CarteiraServico.CalcularPatrimonio();
            PatrimonioTotal = Dinheiro.Formatar(pat.Total);
            decimal baseBarra = new[] { pat.Contas, pat.RendaFixa, pat.Acoes, pat.Cripto }.Where(v => v > 0).Sum();
            LinhaPatrimonio Parte(string nome, string recurso, decimal v) => new LinhaPatrimonio
            {
                Nome = nome,
                Valor = Dinheiro.Formatar(v),
                Recurso = recurso,
                Peso = baseBarra > 0 && v > 0 ? (double)(v / baseBarra) : 0
            };
            PatrimonioPartes = new List<LinhaPatrimonio>
            {
                Parte("Contas", "Destaque", pat.Contas),
                Parte("Renda fixa", "Positivo", pat.RendaFixa),
                Parte("Ações e FIIs", "Aviso", pat.Acoes),
                Parte("Moedas digitais", "Roxo", pat.Cripto)
            };

            OnPropertyChanged(string.Empty); // atualiza todos os campos da tela
        }

        /// <summary>Valor curto para caber embaixo das colunas: R$ 15, R$ 980, R$ 5,2 mil, R$ 1,3 mi.</summary>
        public static string Compacto(decimal v)
        {
            if (v >= 1_000_000m) return "R$ " + (v / 1_000_000m).ToString("0.#", Dinheiro.PtBr) + " mi";
            if (v >= 10_000m) return "R$ " + (v / 1_000m).ToString("0", Dinheiro.PtBr) + " mil";
            if (v >= 1_000m) return "R$ " + (v / 1_000m).ToString("0.#", Dinheiro.PtBr) + " mil";
            return "R$ " + v.ToString("0", Dinheiro.PtBr);
        }

        public static string JuntarCategoria(string cat, string sub) =>
            string.IsNullOrEmpty(sub) ? (cat ?? "") : $"{cat} › {sub}";

        public class LinhaPatrimonio
        {
            public string Nome { get; set; }
            public string Valor { get; set; }
            /// <summary>Nome da cor do tema (Destaque, Positivo...).</summary>
            public string Recurso { get; set; }
            /// <summary>Fração do total (0 a 1), para a largura na barra.</summary>
            public double Peso { get; set; }
            public System.Windows.GridLength Largura => new System.Windows.GridLength(Math.Max(Peso, 0.0001), System.Windows.GridUnitType.Star);
            public bool Visivel => Peso > 0;
        }

        public class BarraMes
        {
            public string Nome { get; set; }
            public double AlturaReceita { get; set; }
            public double AlturaDespesa { get; set; }
            public string DicaReceita { get; set; }
            public string DicaDespesa { get; set; }
            public string ValorReceita { get; set; }
            public string ValorDespesa { get; set; }
            public bool Atual { get; set; }
        }

        public class LinhaBanco
        {
            public string Sigla { get; set; }
            public string Nome { get; set; }
            public string Tipo { get; set; }
            public string Saldo { get; set; }
            public string Projecao { get; set; }
            public string Tom { get; set; }
        }

        public class LinhaVencimento
        {
            public string Dia { get; set; }
            public string Mes { get; set; }
            public string Nome { get; set; }
            public string Categoria { get; set; }
            public string Status { get; set; }
            public string Tom { get; set; }
            public string Valor { get; set; }
        }

        public class LinhaCategoria
        {
            public string Nome { get; set; }
            public string Cor { get; set; }
            public string Valor { get; set; }
            public string Percentual { get; set; }
            public double Largura { get; set; }
        }
    }
}
