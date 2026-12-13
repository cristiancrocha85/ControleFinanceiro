using System.Collections.ObjectModel;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;
using ControleFinanceiro.Repositorios;
using ControleFinanceiro.Servicos;

namespace ControleFinanceiro.ViewModels
{
    public class ContasViewModel : PaginaBase
    {
        private List<Categoria> _categorias = new List<Categoria>();

        public ContasViewModel(MainViewModel principal) : base(principal)
        {
            Abas = new List<Opcao>
            {
                new Opcao(ContaPagarRepo.FiltroAbertas, "Em aberto"),
                new Opcao(ContaPagarRepo.FiltroVencidas, "Vencidas"),
                new Opcao(ContaPagarRepo.FiltroPagas, "Pagas"),
                new Opcao(ContaPagarRepo.FiltroTodas, "Todas do mês")
            };
            _aba = Abas[0];

            NovaContaCommand = new RelayCommand(NovaConta);
            SalvarContaCommand = new RelayCommand(SalvarConta);
            ExcluirContaCommand = new RelayCommand(ExcluirConta, () => EditandoId > 0);
            PagarCommand = new RelayCommand(p => { if (p is LinhaConta l) IniciarPagamento(l.Modelo); });
            ConfirmarPagamentoCommand = new RelayCommand(ConfirmarPagamento);
            DesfazerPagamentoCommand = new RelayCommand(DesfazerPagamento);
            FecharPainelCommand = new RelayCommand(NovaConta);

            NovaConta();
        }

        public override string Titulo => "Contas a pagar";
        public override string Subtitulo => "Vencimentos, juros, multa e pagamentos";

        // ================================================================ resumo
        public string EmAbertoTotal { get; private set; }
        public string EmAbertoQtd { get; private set; }
        public string VencidasTotal { get; private set; }
        public string VencidasQtd { get; private set; }
        public string PagasTotal { get; private set; }
        public string PagasQtd { get; private set; }
        public string ProximoMesTotal { get; private set; }
        public string ProximoMesTitulo { get; private set; }

        // ================================================================ lista
        public List<Opcao> Abas { get; }
        private Opcao _aba;
        public Opcao Aba
        {
            get => _aba;
            set { if (Set(ref _aba, value)) CarregarLista(); }
        }

        public ObservableCollection<LinhaConta> Itens { get; } = new ObservableCollection<LinhaConta>();
        public bool ListaVazia => Itens.Count == 0;

        private LinhaConta _selecionada;
        public LinhaConta Selecionada
        {
            get => _selecionada;
            set
            {
                if (!Set(ref _selecionada, value) || value == null) return;
                if (value.Modelo.Paga) MostrarPaga(value.Modelo);
                else EditarConta(value.Modelo);
            }
        }

        // ================================================================ painel lateral
        // Modo: "form" (nova/editar), "pagar" (registrar pagamento) ou "paga" (detalhes de conta paga)
        private string _modo = "form";
        public string Modo
        {
            get => _modo;
            private set
            {
                Set(ref _modo, value);
                OnPropertyChanged(nameof(ModoForm));
                OnPropertyChanged(nameof(ModoPagar));
                OnPropertyChanged(nameof(ModoPaga));
                OnPropertyChanged(nameof(MostrarNova));
            }
        }
        public bool ModoForm => Modo == "form";
        public bool ModoPagar => Modo == "pagar";
        public bool ModoPaga => Modo == "paga";

        public List<ContaBancaria> ContasBancarias { get; private set; } = new List<ContaBancaria>();

        // ---------------- formulário
        private int _editandoId;
        public int EditandoId
        {
            get => _editandoId;
            private set
            {
                Set(ref _editandoId, value);
                OnPropertyChanged(nameof(TituloForm));
                OnPropertyChanged(nameof(Editando));
                OnPropertyChanged(nameof(PodeParcelar));
                OnPropertyChanged(nameof(MostrarNova));
            }
        }
        public bool Editando => EditandoId > 0;
        /// <summary>Botão "+ Nova conta" no topo do painel: aparece quando o painel não está no cadastro de uma nova.</summary>
        public bool MostrarNova => !(ModoForm && EditandoId == 0);
        public bool PodeParcelar => EditandoId == 0;
        public string TituloForm => EditandoId > 0 ? "Editar conta" : "Nova conta";

        private string _descricao;
        public string Descricao { get => _descricao; set => Set(ref _descricao, value); }

        private string _valor;
        public string Valor { get => _valor; set { if (Set(ref _valor, value)) OnPropertyChanged(nameof(ResumoParcelas)); } }

        private DateTime? _vencimento = DateTime.Today;
        public DateTime? Vencimento { get => _vencimento; set { if (Set(ref _vencimento, value)) OnPropertyChanged(nameof(ResumoParcelas)); } }

        public List<Categoria> Categorias => _categorias;

        private Categoria _categoria;
        public Categoria Categoria
        {
            get => _categoria;
            set
            {
                if (!Set(ref _categoria, value)) return;
                Subcategorias = value?.Subcategorias ?? new List<Subcategoria>();
                Subcategoria = null;
            }
        }

        private List<Subcategoria> _subcategorias = new List<Subcategoria>();
        public List<Subcategoria> Subcategorias { get => _subcategorias; private set => Set(ref _subcategorias, value); }

        private Subcategoria _subcategoria;
        public Subcategoria Subcategoria { get => _subcategoria; set => Set(ref _subcategoria, value); }

        private ContaBancaria _contaPrevista;
        public ContaBancaria ContaPrevista { get => _contaPrevista; set => Set(ref _contaPrevista, value); }

        private bool _fixa;
        public bool Fixa { get => _fixa; set { if (Set(ref _fixa, value) && value) Parcelado = false; } }

        private bool _parcelado;
        public bool Parcelado { get => _parcelado; set { if (Set(ref _parcelado, value) && value) Fixa = false; } }

        private string _parcelas = "2";
        public string Parcelas { get => _parcelas; set { if (Set(ref _parcelas, value)) OnPropertyChanged(nameof(ResumoParcelas)); } }

        /// <summary>"Começa em jan/2027 e termina em jun/2027 · 6 × R$ 100,00 = R$ 600,00"</summary>
        public string ResumoParcelas
        {
            get
            {
                if (!int.TryParse(Parcelas, out int n) || n < 2 || n > 120) return "Informe de 2 a 120 parcelas.";
                DateTime ini = Vencimento ?? DateTime.Today, fim = ini.AddMonths(n - 1);
                string MesAno(DateTime d) => d.ToString("MMM/yyyy", Dinheiro.PtBr).Replace(".", "");
                string texto = $"1ª parcela em {ini:dd/MM/yyyy} ({MesAno(ini)})\núltima ({n}ª) em {fim:dd/MM/yyyy} ({MesAno(fim)})";
                if (Dinheiro.TentarLer(Valor, out decimal v) && v > 0)
                    texto += $"\n{n} × {Dinheiro.Formatar(v)} = {Dinheiro.Formatar(v * n)}";
                return texto;
            }
        }

        private string _obs;
        public string Obs { get => _obs; set => Set(ref _obs, value); }

        // ---------------- pagamento
        private ContaPagar _pagando;
        public string PagandoTitulo { get; private set; }
        private string _pagandoValor;
        /// <summary>Valor desta fatura (dá para mudar na hora de pagar: conta fixa vem zerada).</summary>
        public string PagandoValor { get => _pagandoValor; set { if (Set(ref _pagandoValor, value)) Recalcular(); } }

        private DateTime? _dataPagamento = DateTime.Today;
        public DateTime? DataPagamento { get => _dataPagamento; set { if (Set(ref _dataPagamento, value)) Recalcular(); } }

        private string _multaPct;
        public string MultaPct { get => _multaPct; set { if (Set(ref _multaPct, value)) Recalcular(); } }

        private string _jurosDiaPct;
        public string JurosDiaPct { get => _jurosDiaPct; set { if (Set(ref _jurosDiaPct, value)) Recalcular(); } }

        public string DiasAtraso { get; private set; }
        public string MultaValor { get; private set; }
        public string JurosValor { get; private set; }
        public string TotalPagar { get; private set; }
        public bool TemAtraso { get; private set; }

        private ContaBancaria _contaPagamento;
        public ContaBancaria ContaPagamento { get => _contaPagamento; set => Set(ref _contaPagamento, value); }

        public string[] Formas => FormaPagamento.Opcoes;

        private string _formaPagamento = FormaPagamento.Padrao;
        public string FormaPagamentoPagar { get => _formaPagamento; set => Set(ref _formaPagamento, value); }

        private bool _gerarLancamento = true;
        public bool GerarLancamento { get => _gerarLancamento; set => Set(ref _gerarLancamento, value); }

        private bool _criarProxima = true;
        public bool CriarProxima { get => _criarProxima; set => Set(ref _criarProxima, value); }
        public bool PagandoFixa => _pagando?.Fixa == true;

        private decimal _encargosCalculados;

        // ---------------- conta paga (detalhes)
        public string PagaResumo { get; private set; }

        public RelayCommand NovaContaCommand { get; }
        public RelayCommand SalvarContaCommand { get; }
        public RelayCommand ExcluirContaCommand { get; }
        public RelayCommand PagarCommand { get; }
        public RelayCommand ConfirmarPagamentoCommand { get; }
        public RelayCommand DesfazerPagamentoCommand { get; }
        public RelayCommand FecharPainelCommand { get; }

        // ================================================================ carga

        public override void Carregar()
        {
            ContasBancarias = ContaBancariaRepo.Listar();
            _categorias = CategoriaRepo.Listar("D");
            OnPropertyChanged(nameof(ContasBancarias));
            OnPropertyChanged(nameof(Categorias));
            if (ModoForm && EditandoId == 0)
            {
                Categoria = null;
                ContaPrevista = ContasBancarias.FirstOrDefault();
            }
            CarregarResumo();
            CarregarLista();
        }

        private void CarregarResumo()
        {
            DateTime hoje = DateTime.Today;
            decimal multa = ConfigRepo.LerDecimal("multa_pct", 2m);
            decimal juros = ConfigRepo.LerDecimal("juros_dia_pct", 0.033m);

            var abertas = ContaPagarRepo.AbertasAte(FimMes);
            EmAbertoTotal = Dinheiro.Formatar(abertas.Sum(c => c.Valor));
            EmAbertoQtd = Plural(abertas.Count, "conta", "contas");

            var vencidas = abertas.Where(c => c.Vencimento < hoje).ToList();
            decimal vencidasComEncargos = vencidas.Sum(c =>
            {
                var e = Calculos.Encargos(c.Valor, c.Vencimento, hoje, multa, juros);
                return c.Valor + e.Multa + e.Juros;
            });
            VencidasTotal = Dinheiro.Formatar(vencidasComEncargos);
            VencidasQtd = Plural(vencidas.Count, "conta", "contas");

            PagasTotal = Dinheiro.Formatar(ContaPagarRepo.TotalPagoEntre(InicioMes, FimMes));
            PagasQtd = Plural(ContaPagarRepo.ContarPagasEntre(InicioMes, FimMes), "conta", "contas");

            DateTime iniProx = InicioMes.AddMonths(1), fimProx = iniProx.AddMonths(1).AddDays(-1);
            ProximoMesTotal = Dinheiro.Formatar(ContaPagarRepo.AbertasEntre(iniProx, fimProx).Sum(c => c.Valor));
            ProximoMesTitulo = "Previstas para " + Dinheiro.NomeMes(iniProx.Month).ToLower(Dinheiro.PtBr);

            foreach (var p in new[] { nameof(EmAbertoTotal), nameof(EmAbertoQtd), nameof(VencidasTotal), nameof(VencidasQtd),
                                      nameof(PagasTotal), nameof(PagasQtd), nameof(ProximoMesTotal), nameof(ProximoMesTitulo) })
                OnPropertyChanged(p);
        }

        private void CarregarLista()
        {
            decimal multa = ConfigRepo.LerDecimal("multa_pct", 2m);
            decimal juros = ConfigRepo.LerDecimal("juros_dia_pct", 0.033m);
            Itens.Clear();
            foreach (var c in ContaPagarRepo.Listar(Aba?.Valor, InicioMes, FimMes))
                Itens.Add(new LinhaConta(c, multa, juros));
            OnPropertyChanged(nameof(ListaVazia));
        }

        private static string Plural(int n, string um, string varios) => n == 1 ? $"1 {um}" : $"{n} {varios}";

        // ================================================================ formulário

        private void NovaConta()
        {
            _selecionada = null;
            OnPropertyChanged(nameof(Selecionada));
            Modo = "form";
            EditandoId = 0;
            Descricao = "";
            Valor = "";
            Vencimento = DateTime.Today >= InicioMes && DateTime.Today <= FimMes ? DateTime.Today : InicioMes.AddDays(9);
            Categoria = null;
            ContaPrevista = ContasBancarias.FirstOrDefault();
            Fixa = false;
            Parcelado = false;
            Parcelas = "2";
            Obs = "";
        }

        private void EditarConta(ContaPagar c)
        {
            Modo = "form";
            EditandoId = c.Id;
            Descricao = c.Descricao;
            Valor = Dinheiro.Numero(c.Valor, 2);
            Vencimento = c.Vencimento;
            Categoria = Categorias.FirstOrDefault(x => x.Id == c.CategoriaId);
            Subcategoria = Subcategorias.FirstOrDefault(s => s.Id == c.SubcategoriaId);
            ContaPrevista = ContasBancarias.FirstOrDefault(x => x.Id == c.ContaId);
            Fixa = c.Fixa;
            Parcelado = false;
            Obs = c.Obs;
        }

        private void SalvarConta()
        {
            if (!Dinheiro.TentarLer(Valor, out decimal valor) || valor <= 0)
            {
                Mensagens.Atencao("Informe um valor válido, por exemplo 214,37.");
                return;
            }
            var c = new ContaPagar
            {
                Id = EditandoId,
                Descricao = Descricao,
                Valor = valor,
                Vencimento = Vencimento ?? DateTime.Today,
                CategoriaId = Categoria?.Id,
                SubcategoriaId = Subcategoria?.Id,
                ContaId = ContaPrevista?.Id,
                Fixa = Fixa,
                Obs = string.IsNullOrWhiteSpace(Obs) ? null : Obs.Trim()
            };

            if (EditandoId == 0 && Parcelado)
            {
                if (!int.TryParse(Parcelas, out int n) || n < 2 || n > 120)
                {
                    Mensagens.Atencao("Informe de 2 a 120 parcelas.");
                    return;
                }
                ContaPagarRepo.InserirParcelado(c, n);
                Mensagens.Aviso($"{n} parcelas criadas");
            }
            else
            {
                ContaPagarRepo.Salvar(c);
                Mensagens.Aviso(EditandoId == 0 ? "Conta salva" : "Alterações salvas");
            }
            NovaConta();
            CarregarResumo();
            CarregarLista();
        }

        private void ExcluirConta()
        {
            if (EditandoId == 0 || !Mensagens.ConfirmarExclusao("Esta conta a pagar será apagada.", "Excluir conta")) return;
            ContaPagarRepo.Excluir(EditandoId);
            Mensagens.Aviso("Conta excluída");
            NovaConta();
            CarregarResumo();
            CarregarLista();
        }

        // ================================================================ pagamento

        private void IniciarPagamento(ContaPagar c)
        {
            if (c.Paga) { MostrarPaga(c); return; }
            if (ContasBancarias.Count == 0)
            {
                Mensagens.Atencao("Cadastre uma conta bancária em Cadastros para registrar pagamentos.");
                return;
            }
            _pagando = c;
            PagandoTitulo = $"{c.Descricao} — vence em {c.Vencimento:dd/MM/yyyy}";
            _pagandoValor = c.Valor > 0 ? Dinheiro.Numero(c.Valor, 2) : "";
            _multaPct = Dinheiro.Numero(ConfigRepo.LerDecimal("multa_pct", 2m), 2);
            _jurosDiaPct = Dinheiro.Numero(ConfigRepo.LerDecimal("juros_dia_pct", 0.033m), 3);
            _dataPagamento = DateTime.Today;
            ContaPagamento = ContasBancarias.FirstOrDefault(x => x.Id == c.ContaId) ?? ContasBancarias.FirstOrDefault();
            GerarLancamento = true;
            FormaPagamentoPagar = c.Descricao != null && c.Descricao.Contains("boleto", StringComparison.OrdinalIgnoreCase)
                ? "Boleto" : FormaPagamento.Padrao;
            CriarProxima = c.Fixa;
            Modo = "pagar";
            OnPropertyChanged(nameof(PagandoTitulo));
            OnPropertyChanged(nameof(PagandoValor));
            OnPropertyChanged(nameof(MultaPct));
            OnPropertyChanged(nameof(JurosDiaPct));
            OnPropertyChanged(nameof(DataPagamento));
            OnPropertyChanged(nameof(PagandoFixa));
            Recalcular();
        }

        private void Recalcular()
        {
            if (_pagando == null) return;
            decimal valor = Dinheiro.LerOuZero(PagandoValor);
            var e = Calculos.Encargos(valor, _pagando.Vencimento, DataPagamento ?? DateTime.Today,
                Dinheiro.LerOuZero(MultaPct), Dinheiro.LerOuZero(JurosDiaPct));
            _encargosCalculados = e.Multa + e.Juros;
            TemAtraso = e.Dias > 0;
            DiasAtraso = e.Dias == 0 ? "Em dia" : (e.Dias == 1 ? "1 dia" : $"{e.Dias} dias");
            MultaValor = Dinheiro.Formatar(e.Multa);
            JurosValor = Dinheiro.Formatar(e.Juros);
            TotalPagar = Dinheiro.Formatar(valor + _encargosCalculados);
            foreach (var p in new[] { nameof(TemAtraso), nameof(DiasAtraso), nameof(MultaValor), nameof(JurosValor), nameof(TotalPagar) })
                OnPropertyChanged(p);
        }

        private void ConfirmarPagamento()
        {
            if (_pagando == null) return;
            decimal valor = Dinheiro.LerOuZero(PagandoValor);
            if (valor <= 0)
            {
                Mensagens.Atencao("Informe o valor desta fatura.", "Registrar pagamento");
                return;
            }
            if (valor != _pagando.Valor)
            {
                Db.Executar("UPDATE contas_pagar SET valor=@v WHERE id=@id;", ("@v", Dinheiro.ParaCentavos(valor)), ("@id", _pagando.Id));
                _pagando.Valor = valor;
                Recalcular();
            }
            ContaPagarRepo.Pagar(_pagando, DataPagamento ?? DateTime.Today, _encargosCalculados,
                ContaPagamento?.Id ?? 0, GerarLancamento, CriarProxima, FormaPagamentoPagar);
            Mensagens.Aviso("Pagamento registrado");
            _pagando = null;
            NovaConta();
            CarregarResumo();
            CarregarLista();
        }

        private void MostrarPaga(ContaPagar c)
        {
            _pagando = c;
            PagandoTitulo = c.Descricao;
            string comEncargos = c.Encargos.HasValue && c.Encargos.Value > 0
                ? $" (com {Dinheiro.Formatar(c.Encargos.Value)} de juros/multa)"
                : "";
            PagaResumo = $"Paga em {c.PagoEm:dd/MM/yyyy}, no valor de {Dinheiro.Formatar(c.ValorPago ?? c.Valor)}{comEncargos}" +
                         (string.IsNullOrEmpty(c.ContaNome) ? "" : $", pela conta {c.ContaNome}") +
                         (string.IsNullOrEmpty(c.FormaPagamento) ? "." : $", via {c.FormaPagamento}.");
            Modo = "paga";
            OnPropertyChanged(nameof(PagandoTitulo));
            OnPropertyChanged(nameof(PagaResumo));
        }

        private void DesfazerPagamento()
        {
            if (_pagando == null || !_pagando.Paga) return;
            if (!Mensagens.Confirmar("A conta volta para \"em aberto\" e o lançamento gerado pelo pagamento é apagado.", "Desfazer pagamento", "Desfazer", perigo: true)) return;
            ContaPagarRepo.DesfazerPagamento(_pagando);
            Mensagens.Aviso("Pagamento desfeito");
            _pagando = null;
            NovaConta();
            CarregarResumo();
            CarregarLista();
        }
    }

    public class LinhaConta
    {
        public LinhaConta(ContaPagar c, decimal multaPct, decimal jurosDiaPct)
        {
            Modelo = c;
            Vencimento = c.Vencimento.ToString("dd/MM/yyyy");
            Descricao = c.Descricao;
            Categoria = PainelViewModel.JuntarCategoria(c.CategoriaNome, c.SubcategoriaNome);
            Fixa = c.Fixa;
            Valor = c.Valor > 0 || c.Paga ? Dinheiro.Formatar(c.Valor) : "A definir";
            DateTime hoje = DateTime.Today;

            if (c.Paga)
            {
                Encargos = c.Encargos.HasValue && c.Encargos.Value > 0 ? Dinheiro.Formatar(c.Encargos.Value) : "—";
                APagar = Dinheiro.Formatar(c.ValorPago ?? c.Valor);
                Situacao = $"Paga em {c.PagoEm:dd/MM}";
                Tom = "pos";
                PodePagar = false;
            }
            else
            {
                var e = Calculos.Encargos(c.Valor, c.Vencimento, hoje, multaPct, jurosDiaPct);
                decimal enc = e.Multa + e.Juros;
                Encargos = enc > 0 ? Dinheiro.Formatar(enc) : "—";
                TomEncargos = enc > 0 ? "neg" : "suave";
                APagar = Dinheiro.Formatar(c.Valor + enc);
                int dias = (c.Vencimento - hoje).Days;
                if (dias < 0) { Situacao = $"Vencida há {-dias} {(dias == -1 ? "dia" : "dias")}"; Tom = "neg"; }
                else if (dias == 0) { Situacao = "Vence hoje"; Tom = "aviso"; }
                else if (dias <= 3) { Situacao = $"Vence em {dias} {(dias == 1 ? "dia" : "dias")}"; Tom = "aviso"; }
                else { Situacao = $"Vence em {dias} dias"; Tom = null; }
                PodePagar = true;
            }
        }

        public ContaPagar Modelo { get; }
        public string Vencimento { get; }
        public string Descricao { get; }
        public string Categoria { get; }
        public bool Fixa { get; }
        public string Valor { get; }
        public string Encargos { get; }
        public string TomEncargos { get; } = "suave";
        public string APagar { get; }
        public string Situacao { get; }
        public string Tom { get; }
        public bool PodePagar { get; }
    }
}
