using System.Collections.ObjectModel;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;
using ControleFinanceiro.Repositorios;

namespace ControleFinanceiro.ViewModels
{
    /// <summary>Cartões de crédito: compras parceladas, faturas e pagamento da fatura.</summary>
    public class CartoesViewModel : PaginaBase
    {
        public const string ModoCompra = "compra";
        public const string ModoCartao = "cartao";
        public const string ModoPagar = "pagar";

        public static readonly string[] Cores = { "#8A05BE", "#FF7A00", "#2F5FE0", "#0F8A57", "#C2402C", "#1C2129", "#B78CFF", "#4FC6D8" };

        private List<Categoria> _categorias = new List<Categoria>();
        private List<Cartao> _todos = new List<Cartao>();
        private int _cartaoSelId;
        private string _mesSel;

        public CartoesViewModel(MainViewModel principal) : base(principal)
        {
            SelecionarCartaoCommand = new RelayCommand(p => { if (p is LinhaCartao l) { _cartaoSelId = l.Modelo.Id; _mesSel = null; CarregarDados(); } });
            NovoCartaoCommand = new RelayCommand(NovoCartao);
            EditarCartaoCommand = new RelayCommand(EditarCartao, () => CartaoSelecionado != null);
            SalvarCartaoCommand = new RelayCommand(SalvarCartao);
            ExcluirCartaoCommand = new RelayCommand(ExcluirCartao, () => EditandoCartaoId > 0);
            EscolherCorCommand = new RelayCommand(p => { if (p is string c) CartaoCor = c; });

            NovaCompraCommand = new RelayCommand(NovaCompra);
            SalvarCompraCommand = new RelayCommand(SalvarCompra);
            ExcluirCompraCommand = new RelayCommand(ExcluirCompra, () => EditandoCompraId > 0);

            AbrirPagamentoCommand = new RelayCommand(AbrirPagamento, () => PodePagar);
            ConfirmarPagamentoCommand = new RelayCommand(ConfirmarPagamento);
            DesfazerPagamentoCommand = new RelayCommand(DesfazerPagamento);
            CancelarPainelCommand = new RelayCommand(NovaCompra);

            NovaCompra();
        }

        public override string Titulo => "Cartões de crédito";
        public override string Subtitulo => "Compras, parcelas e faturas de cada cartão";
        public override bool UsaMes => false;

        // ================================================================ cartões
        public List<LinhaCartao> Cartoes { get; private set; } = new List<LinhaCartao>();
        public bool SemCartoes => Cartoes.Count == 0;
        public bool TemCartoes => Cartoes.Count > 0;
        public Cartao CartaoSelecionado => _todos.FirstOrDefault(c => c.Id == _cartaoSelId);
        public List<Cartao> CartoesAtivos => _todos.Where(c => c.Ativo).ToList();

        // ================================================================ fatura
        public List<Opcao> Faturas { get; private set; } = new List<Opcao>();

        private Opcao _fatura;
        public Opcao Fatura
        {
            get => _fatura;
            set
            {
                if (!Set(ref _fatura, value) || value == null) return;
                _mesSel = value.Valor;
                CarregarFatura();
            }
        }

        public string FaturaTitulo { get; private set; }
        public string FaturaStatus { get; private set; }
        public string FaturaTom { get; private set; }
        public string FaturaInfo { get; private set; }
        public string FaturaTotal { get; private set; }
        public bool PodePagar { get; private set; }
        public bool FaturaPaga { get; private set; }
        private decimal _totalFatura;

        public ObservableCollection<LinhaParcela> Itens { get; } = new ObservableCollection<LinhaParcela>();
        public bool FaturaVazia => Itens.Count == 0;

        private LinhaParcela _itemSelecionado;
        public LinhaParcela ItemSelecionado
        {
            get => _itemSelecionado;
            set
            {
                if (!Set(ref _itemSelecionado, value) || value == null) return;
                EditarCompra(value.CompraId);
            }
        }

        // ================================================================ painel lateral
        private string _modo = ModoCompra;
        public string Modo
        {
            get => _modo;
            private set
            {
                Set(ref _modo, value);
                OnPropertyChanged(nameof(ModoCompraAtivo));
                OnPropertyChanged(nameof(ModoCartaoAtivo));
                OnPropertyChanged(nameof(ModoPagarAtivo));
            }
        }
        public bool ModoCompraAtivo => Modo == ModoCompra;
        public bool ModoCartaoAtivo => Modo == ModoCartao;
        public bool ModoPagarAtivo => Modo == ModoPagar;

        public List<ContaBancaria> Contas { get; private set; } = new List<ContaBancaria>();

        // ---------------- compra
        private int _editandoCompraId;
        public int EditandoCompraId
        {
            get => _editandoCompraId;
            private set { Set(ref _editandoCompraId, value); OnPropertyChanged(nameof(TituloCompra)); OnPropertyChanged(nameof(EditandoCompra)); }
        }
        public bool EditandoCompra => EditandoCompraId > 0;
        public string TituloCompra => EditandoCompraId > 0 ? "Editar compra" : "Nova compra no cartão";

        private Cartao _compraCartao;
        public Cartao CompraCartao { get => _compraCartao; set { if (Set(ref _compraCartao, value)) AtualizarInfoCompra(); } }

        private string _compraValor;
        public string CompraValor { get => _compraValor; set { if (Set(ref _compraValor, value)) { MontarParcelas(); AtualizarInfoCompra(); AtualizarAjuste(); } } }

        private string _compraDescricao;
        public string CompraDescricao { get => _compraDescricao; set => Set(ref _compraDescricao, value); }

        private DateTime? _compraData = DateTime.Today;
        public DateTime? CompraData { get => _compraData; set { if (Set(ref _compraData, value)) AtualizarInfoCompra(); } }

        public List<Opcao> OpcoesParcelas { get; private set; } = new List<Opcao>();

        private Opcao _compraParcelas;
        public Opcao CompraParcelas
        {
            get => _compraParcelas;
            set
            {
                if (!Set(ref _compraParcelas, value)) return;
                AtualizarInfoCompra();
                OnPropertyChanged(nameof(MostrarAjuste));
                AtualizarAjuste();
            }
        }

        private int NumeroParcelas => int.TryParse(CompraParcelas?.Valor, out int n) ? n : 1;

        // ---- ajuste manual das parcelas (juros, 1ª parcela com centavos a mais)
        public bool MostrarAjuste => NumeroParcelas > 1;

        private bool _ajustarParcelas;
        public bool AjustarParcelas
        {
            get => _ajustarParcelas;
            set
            {
                if (!Set(ref _ajustarParcelas, value)) return;
                if (value && string.IsNullOrWhiteSpace(CompraPrimeira) && string.IsNullOrWhiteSpace(CompraDemais)) PreencherAjuste();
                AtualizarAjuste();
            }
        }

        private string _compraPrimeira;
        public string CompraPrimeira { get => _compraPrimeira; set { if (Set(ref _compraPrimeira, value)) AtualizarAjuste(); } }

        private string _compraDemais;
        public string CompraDemais { get => _compraDemais; set { if (Set(ref _compraDemais, value)) AtualizarAjuste(); } }

        public string ResumoAjuste { get; private set; }
        public string TomAjuste { get; private set; }

        /// <summary>Preenche os campos com a divisão automática, como ponto de partida.</summary>
        private void PreencherAjuste()
        {
            int n = NumeroParcelas;
            decimal total = Dinheiro.LerOuZero(CompraValor);
            if (n < 2 || total <= 0) return;
            var partes = CartaoRepo.DividirAutomatico(Dinheiro.ParaCentavos(total), n);
            _compraPrimeira = Dinheiro.Numero(Dinheiro.DeCentavos(partes[0]), 2);
            _compraDemais = Dinheiro.Numero(Dinheiro.DeCentavos(partes[1]), 2);
            OnPropertyChanged(nameof(CompraPrimeira));
            OnPropertyChanged(nameof(CompraDemais));
        }

        private void AtualizarAjuste()
        {
            ResumoAjuste = null;
            TomAjuste = null;
            int n = NumeroParcelas;
            if (AjustarParcelas && n > 1 && Dinheiro.TentarLer(CompraPrimeira, out decimal p1) && Dinheiro.TentarLer(CompraDemais, out decimal pd))
            {
                decimal total = p1 + pd * (n - 1);
                decimal compra = Dinheiro.LerOuZero(CompraValor);
                decimal dif = total - compra;
                ResumoAjuste = $"1ª de {Dinheiro.Formatar(p1)} + {n - 1}x de {Dinheiro.Formatar(pd)} = {Dinheiro.Formatar(total)} no cartão.";
                if (compra > 0 && dif != 0)
                {
                    ResumoAjuste += dif > 0
                        ? $" São {Dinheiro.Formatar(dif)} a mais que o valor da compra (juros, {Dinheiro.Percentual(dif / compra)})."
                        : $" São {Dinheiro.Formatar(-dif)} a menos que o valor da compra.";
                    TomAjuste = dif > 0 ? "aviso" : null;
                }
            }
            OnPropertyChanged(nameof(ResumoAjuste));
            OnPropertyChanged(nameof(TomAjuste));
        }

        public List<Categoria> Categorias => _categorias;

        private Categoria _compraCategoria;
        public Categoria CompraCategoria
        {
            get => _compraCategoria;
            set
            {
                if (!Set(ref _compraCategoria, value)) return;
                Subcategorias = value?.Subcategorias ?? new List<Subcategoria>();
                CompraSubcategoria = null;
            }
        }

        private List<Subcategoria> _subcategorias = new List<Subcategoria>();
        public List<Subcategoria> Subcategorias { get => _subcategorias; private set => Set(ref _subcategorias, value); }

        private Subcategoria _compraSubcategoria;
        public Subcategoria CompraSubcategoria { get => _compraSubcategoria; set => Set(ref _compraSubcategoria, value); }

        private string _compraObs;
        public string CompraObs { get => _compraObs; set => Set(ref _compraObs, value); }

        public string CompraInfo { get; private set; }

        // ---------------- cartão
        private int _editandoCartaoId;
        public int EditandoCartaoId
        {
            get => _editandoCartaoId;
            private set { Set(ref _editandoCartaoId, value); OnPropertyChanged(nameof(TituloCartao)); OnPropertyChanged(nameof(EditandoCartao)); }
        }
        public bool EditandoCartao => EditandoCartaoId > 0;
        public string TituloCartao => EditandoCartaoId > 0 ? "Editar cartão" : "Novo cartão";
        public List<string> CoresCartao => Cores.ToList();

        private string _cartaoNome;
        public string CartaoNome { get => _cartaoNome; set => Set(ref _cartaoNome, value); }
        private string _cartaoCor = Cores[0];
        public string CartaoCor { get => _cartaoCor; set => Set(ref _cartaoCor, value); }
        private string _cartaoLimite;
        public string CartaoLimite { get => _cartaoLimite; set => Set(ref _cartaoLimite, value); }
        private string _cartaoFecha;
        public string CartaoFecha { get => _cartaoFecha; set => Set(ref _cartaoFecha, value); }
        private string _cartaoVence;
        public string CartaoVence { get => _cartaoVence; set => Set(ref _cartaoVence, value); }
        private ContaBancaria _cartaoConta;
        public ContaBancaria CartaoConta { get => _cartaoConta; set => Set(ref _cartaoConta, value); }
        private bool _cartaoAtivo = true;
        public bool CartaoAtivo { get => _cartaoAtivo; set => Set(ref _cartaoAtivo, value); }

        // ---------------- pagar fatura
        public string PagarTitulo { get; private set; }
        private string _pagarValor;
        public string PagarValor { get => _pagarValor; set => Set(ref _pagarValor, value); }
        private DateTime? _pagarData = DateTime.Today;
        public DateTime? PagarData { get => _pagarData; set => Set(ref _pagarData, value); }
        private ContaBancaria _pagarConta;
        public ContaBancaria PagarConta { get => _pagarConta; set => Set(ref _pagarConta, value); }
        public string[] Formas => FormaPagamento.Opcoes;
        private string _pagarForma = FormaPagamento.Padrao;
        public string PagarForma { get => _pagarForma; set => Set(ref _pagarForma, value); }
        public string PagoResumo { get; private set; }

        // ================================================================ comandos
        public RelayCommand SelecionarCartaoCommand { get; }
        public RelayCommand NovoCartaoCommand { get; }
        public RelayCommand EditarCartaoCommand { get; }
        public RelayCommand SalvarCartaoCommand { get; }
        public RelayCommand ExcluirCartaoCommand { get; }
        public RelayCommand EscolherCorCommand { get; }
        public RelayCommand NovaCompraCommand { get; }
        public RelayCommand SalvarCompraCommand { get; }
        public RelayCommand ExcluirCompraCommand { get; }
        public RelayCommand AbrirPagamentoCommand { get; }
        public RelayCommand ConfirmarPagamentoCommand { get; }
        public RelayCommand DesfazerPagamentoCommand { get; }
        public RelayCommand CancelarPainelCommand { get; }

        // ================================================================ carga

        public override void Carregar()
        {
            _categorias = CategoriaRepo.Listar("D");
            Contas = ContaBancariaRepo.Listar();
            OnPropertyChanged(nameof(Categorias));
            OnPropertyChanged(nameof(Contas));
            CarregarDados();
        }

        private void CarregarDados()
        {
            _todos = CartaoRepo.Listar(incluirArquivados: true);
            var ativos = _todos.Where(c => c.Ativo).ToList();
            if (ativos.All(c => c.Id != _cartaoSelId)) _cartaoSelId = ativos.FirstOrDefault()?.Id ?? 0;

            Cartoes = ativos.Select(c =>
            {
                decimal usado = CartaoRepo.LimiteUsado(c.Id);
                var totais = CartaoRepo.TotaisPorFatura(c.Id);
                string atual = CartaoRepo.FaturaAtual(c);
                decimal aberta = totais.TryGetValue(atual, out var v) ? v : 0m;
                return new LinhaCartao(c, usado, aberta, c.Id == _cartaoSelId);
            }).ToList();

            OnPropertyChanged(nameof(Cartoes));
            OnPropertyChanged(nameof(SemCartoes));
            OnPropertyChanged(nameof(TemCartoes));
            OnPropertyChanged(nameof(CartoesAtivos));
            OnPropertyChanged(nameof(CartaoSelecionado));

            if (CompraCartao == null || ativos.All(c => c.Id != CompraCartao.Id))
                CompraCartao = ativos.FirstOrDefault(c => c.Id == _cartaoSelId) ?? ativos.FirstOrDefault();
            else
                CompraCartao = ativos.First(c => c.Id == CompraCartao.Id);

            MontarFaturas();
        }

        private void MontarFaturas()
        {
            var c = CartaoSelecionado;
            if (c == null)
            {
                Faturas = new List<Opcao>();
                _fatura = null;
                Itens.Clear();
                OnPropertyChanged(nameof(Faturas));
                OnPropertyChanged(nameof(Fatura));
                LimparResumoFatura();
                return;
            }

            var totais = CartaoRepo.TotaisPorFatura(c.Id);
            var pagos = CartaoRepo.Pagamentos(c.Id);
            string atual = CartaoRepo.FaturaAtual(c);
            DateTime ini = CartaoRepo.InicioDoMes(atual);

            // Duas faturas para trás, a atual e as futuras que já têm parcelas (até 6 abas)
            var meses = Enumerable.Range(-2, 15).Select(i => CartaoRepo.Mes(ini.AddMonths(i)))
                .Where(m => m == atual || (totais.TryGetValue(m, out var t) && t > 0) || pagos.ContainsKey(m))
                .Take(7).ToList();

            Faturas = meses.Select(m =>
            {
                var (status, _) = Situacao(c, m, pagos);
                return new Opcao(m, $"{Dinheiro.NomeMes(CartaoRepo.InicioDoMes(m).Month)} · {status.ToLower(Dinheiro.PtBr)}");
            }).ToList();
            OnPropertyChanged(nameof(Faturas));

            // Mês a mostrar: o escolhido antes; senão a mais antiga fechada sem pagar; senão a atual
            string mostrar = _mesSel != null && meses.Contains(_mesSel)
                ? _mesSel
                : meses.FirstOrDefault(m => string.CompareOrdinal(m, atual) < 0 && !(pagos.TryGetValue(m, out var p) && p.PagoEm.HasValue)
                                            && totais.TryGetValue(m, out var t) && t > 0)
                  ?? atual;
            _mesSel = mostrar;
            _fatura = Faturas.FirstOrDefault(f => f.Valor == mostrar);
            OnPropertyChanged(nameof(Fatura));
            CarregarFatura();
        }

        /// <summary>Situação de uma fatura: Paga, Aberta, Fechada ou Vencida (com o "tom" para a cor).</summary>
        private static (string Texto, string Tom) Situacao(Cartao c, string mes, Dictionary<string, CartaoRepo.Pagamento> pagos)
        {
            if (pagos.TryGetValue(mes, out var p) && p.PagoEm.HasValue) return ("Paga", "pos");
            DateTime hoje = DateTime.Today;
            if (hoje < CartaoRepo.Fechamento(c, mes)) return ("Aberta", "destaque");
            if (hoje <= CartaoRepo.Vencimento(c, mes)) return ("Fechada", "aviso");
            return ("Vencida", "neg");
        }

        private void CarregarFatura()
        {
            var c = CartaoSelecionado;
            if (c == null || _mesSel == null) { LimparResumoFatura(); return; }

            var pagos = CartaoRepo.Pagamentos(c.Id);
            var (status, tom) = Situacao(c, _mesSel, pagos);
            DateTime fech = CartaoRepo.Fechamento(c, _mesSel), venc = CartaoRepo.Vencimento(c, _mesSel);

            Itens.Clear();
            foreach (var p in CartaoRepo.ParcelasDaFatura(c.Id, _mesSel)) Itens.Add(new LinhaParcela(p));
            _totalFatura = Itens.Sum(i => i.ValorNum);

            FaturaTitulo = $"Fatura de {Dinheiro.NomeMes(CartaoRepo.InicioDoMes(_mesSel).Month).ToLower(Dinheiro.PtBr)} — {c.Nome}";
            FaturaStatus = status;
            FaturaTom = tom;
            FaturaTotal = Dinheiro.Formatar(_totalFatura);
            FaturaPaga = status == "Paga";
            if (FaturaPaga)
            {
                var p = pagos[_mesSel];
                FaturaInfo = $"Paga em {p.PagoEm:dd/MM/yyyy}" + (string.IsNullOrEmpty(p.ContaNome) ? "" : $" pela conta {p.ContaNome}") +
                             (string.IsNullOrEmpty(p.FormaPagamento) ? "" : $" ({p.FormaPagamento})") +
                             (p.ValorPago.HasValue ? $" · {Dinheiro.Formatar(p.ValorPago.Value)}" : "");
            }
            else if (status == "Aberta")
                FaturaInfo = $"Fecha em {fech:dd/MM} · vence em {venc:dd/MM/yyyy}";
            else
                FaturaInfo = (status == "Vencida" ? "Venceu em " : "Fechou em " + fech.ToString("dd/MM") + " · vence em ") + venc.ToString("dd/MM/yyyy");
            PodePagar = !FaturaPaga && _totalFatura > 0;

            foreach (var n in new[] { nameof(FaturaTitulo), nameof(FaturaStatus), nameof(FaturaTom), nameof(FaturaTotal), nameof(FaturaInfo),
                                      nameof(PodePagar), nameof(FaturaPaga), nameof(FaturaVazia) })
                OnPropertyChanged(n);
        }

        private void LimparResumoFatura()
        {
            Itens.Clear();
            FaturaTitulo = "Nenhum cartão cadastrado";
            FaturaStatus = null;
            FaturaInfo = "Cadastre seu primeiro cartão no botão \"Novo cartão\".";
            FaturaTotal = Dinheiro.Formatar(0);
            PodePagar = false;
            FaturaPaga = false;
            foreach (var n in new[] { nameof(FaturaTitulo), nameof(FaturaStatus), nameof(FaturaTotal), nameof(FaturaInfo), nameof(PodePagar), nameof(FaturaPaga), nameof(FaturaVazia) })
                OnPropertyChanged(n);
        }

        // ================================================================ compra

        private void MontarParcelas()
        {
            int sel = int.TryParse(CompraParcelas?.Valor, out int s) ? s : 1;
            decimal total = Dinheiro.LerOuZero(CompraValor);
            OpcoesParcelas = Enumerable.Range(1, 24).Select(n =>
                new Opcao(n.ToString(), n == 1 ? "À vista" : total > 0 ? $"{n}x de {Dinheiro.Formatar(Math.Round(total / n, 2))}" : $"{n}x")).ToList();
            OnPropertyChanged(nameof(OpcoesParcelas));
            _compraParcelas = OpcoesParcelas[Math.Min(Math.Max(sel, 1), 24) - 1];
            OnPropertyChanged(nameof(CompraParcelas));
        }

        private void AtualizarInfoCompra()
        {
            var c = CompraCartao;
            if (c == null) { CompraInfo = "Cadastre um cartão para lançar compras."; OnPropertyChanged(nameof(CompraInfo)); return; }
            DateTime data = CompraData ?? DateTime.Today;
            string primeira = CartaoRepo.FaturaDaCompra(c, data);
            int n = int.TryParse(CompraParcelas?.Valor, out int x) ? x : 1;
            string nomePrimeira = Dinheiro.MesAno(CartaoRepo.InicioDoMes(primeira)).ToLower(Dinheiro.PtBr);
            string quando = data.Day >= c.DiaFechamento || CartaoRepo.Mes(data) != primeira
                ? $"Compra no dia do fechamento ou depois (dia {c.DiaFechamento}): "
                : $"Compra antes do fechamento (dia {c.DiaFechamento}): ";
            CompraInfo = quando + (n == 1
                ? $"cai na fatura de {nomePrimeira}."
                : $"a 1ª parcela cai na fatura de {nomePrimeira} e a última em {Dinheiro.MesAno(CartaoRepo.InicioDoMes(primeira).AddMonths(n - 1)).ToLower(Dinheiro.PtBr)}.");
            OnPropertyChanged(nameof(CompraInfo));
        }

        private void NovaCompra()
        {
            _itemSelecionado = null;
            OnPropertyChanged(nameof(ItemSelecionado));
            EditandoCompraId = 0;
            _compraValor = "";
            OnPropertyChanged(nameof(CompraValor));
            CompraDescricao = "";
            _compraData = DateTime.Today;
            OnPropertyChanged(nameof(CompraData));
            CompraCategoria = null;
            CompraObs = "";
            _compraParcelas = null;
            MontarParcelas();
            LimparAjuste();
            if (CompraCartao == null && _todos.Count > 0) CompraCartao = _todos.FirstOrDefault(c => c.Id == _cartaoSelId) ?? _todos.FirstOrDefault(c => c.Ativo);
            else if (CartaoSelecionado != null) CompraCartao = CartaoSelecionado;
            AtualizarInfoCompra();
            Modo = ModoCompra;
        }

        private void LimparAjuste()
        {
            _ajustarParcelas = false;
            _compraPrimeira = "";
            _compraDemais = "";
            foreach (var n in new[] { nameof(AjustarParcelas), nameof(CompraPrimeira), nameof(CompraDemais), nameof(MostrarAjuste) }) OnPropertyChanged(n);
            AtualizarAjuste();
        }

        private void EditarCompra(int compraId)
        {
            var c = CartaoRepo.ObterCompra(compraId);
            if (c == null) return;
            EditandoCompraId = c.Id;
            _compraCartao = _todos.FirstOrDefault(x => x.Id == c.CartaoId);
            OnPropertyChanged(nameof(CompraCartao));
            _compraValor = Dinheiro.Numero(c.ValorTotal, 2);
            OnPropertyChanged(nameof(CompraValor));
            CompraDescricao = c.Descricao;
            _compraData = c.Data;
            OnPropertyChanged(nameof(CompraData));
            _compraParcelas = new Opcao(c.Parcelas.ToString(), "");
            MontarParcelas();
            LimparAjuste();
            // Parcelas diferentes da divisão automática = a compra foi ajustada à mão
            if (c.Parcelas > 1 && c.Valores.Count == c.Parcelas &&
                !CartaoRepo.DividirAutomatico(Dinheiro.ParaCentavos(c.ValorTotal), c.Parcelas)
                    .SequenceEqual(c.Valores.Select(Dinheiro.ParaCentavos)))
            {
                _compraPrimeira = Dinheiro.Numero(c.Valores[0], 2);
                _compraDemais = Dinheiro.Numero(c.Valores[1], 2);
                _ajustarParcelas = true;
                foreach (var n in new[] { nameof(AjustarParcelas), nameof(CompraPrimeira), nameof(CompraDemais) }) OnPropertyChanged(n);
                AtualizarAjuste();
            }
            CompraCategoria = _categorias.FirstOrDefault(x => x.Id == c.CategoriaId);
            CompraSubcategoria = Subcategorias.FirstOrDefault(s => s.Id == c.SubcategoriaId);
            CompraObs = c.Obs;
            AtualizarInfoCompra();
            Modo = ModoCompra;
        }

        private void SalvarCompra()
        {
            if (CompraCartao == null)
            {
                Mensagens.Atencao("Cadastre um cartão antes de lançar compras.", "Nenhum cartão");
                return;
            }
            bool ajustado = AjustarParcelas && NumeroParcelas > 1;
            decimal? primeira = null, demais = null;
            if (ajustado)
            {
                if (!Dinheiro.TentarLer(CompraPrimeira, out decimal p1) || p1 <= 0 || !Dinheiro.TentarLer(CompraDemais, out decimal pd) || pd <= 0)
                {
                    Mensagens.Atencao("Informe o valor da 1ª parcela e o das demais, como aparecem na fatura.");
                    return;
                }
                primeira = p1;
                demais = pd;
            }
            if (!Dinheiro.TentarLer(CompraValor, out decimal valor) || valor <= 0)
            {
                if (!ajustado)
                {
                    Mensagens.Atencao("Informe o valor total da compra, por exemplo 1.299,00.");
                    return;
                }
                valor = primeira.Value + demais.Value * (NumeroParcelas - 1);
            }
            CartaoRepo.SalvarCompra(CompraCartao, new CartaoCompra
            {
                Id = EditandoCompraId,
                CartaoId = CompraCartao.Id,
                Data = CompraData ?? DateTime.Today,
                Descricao = CompraDescricao,
                CategoriaId = CompraCategoria?.Id,
                SubcategoriaId = CompraSubcategoria?.Id,
                ValorTotal = valor,
                Parcelas = NumeroParcelas,
                Obs = string.IsNullOrWhiteSpace(CompraObs) ? null : CompraObs.Trim(),
                ValorPrimeira = primeira,
                ValorDemais = demais
            });
            Mensagens.Aviso(EditandoCompraId == 0 ? "Compra lançada" : "Compra alterada");
            _cartaoSelId = CompraCartao.Id;
            NovaCompra();
            CarregarDados();
        }

        private void ExcluirCompra()
        {
            if (EditandoCompraId == 0) return;
            if (!Mensagens.ConfirmarExclusao("A compra e todas as suas parcelas serão apagadas.", "Excluir compra")) return;
            CartaoRepo.ExcluirCompra(EditandoCompraId);
            Mensagens.Aviso("Compra excluída");
            NovaCompra();
            CarregarDados();
        }

        // ================================================================ cartão

        private void NovoCartao()
        {
            EditandoCartaoId = 0;
            CartaoNome = "";
            CartaoCor = Cores[_todos.Count % Cores.Length];
            CartaoLimite = "";
            CartaoFecha = "";
            CartaoVence = "";
            CartaoConta = Contas.FirstOrDefault();
            CartaoAtivo = true;
            Modo = ModoCartao;
        }

        private void EditarCartao()
        {
            var c = CartaoSelecionado;
            if (c == null) return;
            EditandoCartaoId = c.Id;
            CartaoNome = c.Nome;
            CartaoCor = c.Cor;
            CartaoLimite = Dinheiro.Numero(c.Limite, 2);
            CartaoFecha = c.DiaFechamento.ToString();
            CartaoVence = c.DiaVencimento.ToString();
            CartaoConta = Contas.FirstOrDefault(x => x.Id == c.ContaPagamentoId) ?? Contas.FirstOrDefault();
            CartaoAtivo = c.Ativo;
            Modo = ModoCartao;
        }

        private void SalvarCartao()
        {
            if (!int.TryParse(CartaoFecha, out int fecha) || !int.TryParse(CartaoVence, out int vence))
            {
                Mensagens.Atencao("Informe os dias de fechamento e de vencimento (números de 1 a 31).");
                return;
            }
            decimal limite = 0m;
            if (!string.IsNullOrWhiteSpace(CartaoLimite) && !Dinheiro.TentarLer(CartaoLimite, out limite))
            {
                Mensagens.Atencao("Limite inválido. Use, por exemplo, 5.000,00.");
                return;
            }
            var c = new Cartao
            {
                Id = EditandoCartaoId,
                Nome = CartaoNome,
                Cor = CartaoCor,
                Limite = limite,
                DiaFechamento = fecha,
                DiaVencimento = vence,
                ContaPagamentoId = CartaoConta?.Id,
                Ativo = CartaoAtivo
            };
            CartaoRepo.Salvar(c);
            Mensagens.Aviso(EditandoCartaoId == 0 ? "Cartão cadastrado" : "Cartão atualizado");
            if (c.Ativo) _cartaoSelId = c.Id;
            _mesSel = null;
            CarregarDados();
            NovaCompra();
        }

        private void ExcluirCartao()
        {
            if (EditandoCartaoId == 0) return;
            if (CartaoRepo.TemCompras(EditandoCartaoId))
            {
                if (Mensagens.Confirmar("Este cartão tem compras lançadas e não pode ser excluído sem apagar o histórico.\n\n" +
                                        "Você pode arquivá-lo: ele some da tela, mas as compras continuam nos gastos.",
                                        "Cartão com compras", "Arquivar"))
                {
                    CartaoAtivo = false;
                    SalvarCartao();
                }
                return;
            }
            if (!Mensagens.ConfirmarExclusao($"O cartão \"{CartaoNome}\" será apagado.", "Excluir cartão")) return;
            CartaoRepo.Excluir(EditandoCartaoId);
            Mensagens.Aviso("Cartão excluído");
            CarregarDados();
            NovaCompra();
        }

        // ================================================================ pagamento da fatura

        private void AbrirPagamento()
        {
            var c = CartaoSelecionado;
            if (c == null || !PodePagar) return;
            if (Contas.Count == 0)
            {
                Mensagens.Atencao("Cadastre uma conta bancária em Cadastros para pagar a fatura.");
                return;
            }
            PagarTitulo = FaturaTitulo;
            PagarValor = Dinheiro.Numero(_totalFatura, 2);
            PagarData = DateTime.Today;
            PagarConta = Contas.FirstOrDefault(x => x.Id == c.ContaPagamentoId) ?? Contas.FirstOrDefault();
            PagarForma = FormaPagamento.Padrao;
            OnPropertyChanged(nameof(PagarTitulo));
            Modo = ModoPagar;
        }

        private void ConfirmarPagamento()
        {
            var c = CartaoSelecionado;
            if (c == null || _mesSel == null) return;
            if (!Dinheiro.TentarLer(PagarValor, out decimal valor) || valor <= 0)
            {
                Mensagens.Atencao("Informe o valor pago.");
                return;
            }
            if (valor < _totalFatura &&
                !Mensagens.Confirmar($"O valor é menor que o total da fatura ({Dinheiro.Formatar(_totalFatura)}). A fatura será marcada como paga mesmo assim.",
                    "Pagamento parcial", "Registrar"))
                return;
            CartaoRepo.PagarFatura(c.Id, _mesSel, PagarData ?? DateTime.Today, valor, PagarConta?.Id, PagarForma);
            Mensagens.Aviso("Fatura paga");
            NovaCompra();
            CarregarDados();
        }

        private void DesfazerPagamento()
        {
            var c = CartaoSelecionado;
            if (c == null || _mesSel == null || !FaturaPaga) return;
            if (!Mensagens.Confirmar("A fatura volta a ficar em aberto e o valor volta para o saldo da conta.", "Desfazer pagamento", "Desfazer", perigo: true))
                return;
            CartaoRepo.DesfazerPagamento(c.Id, _mesSel);
            Mensagens.Aviso("Pagamento desfeito");
            CarregarDados();
        }
    }

    public class LinhaCartao
    {
        public LinhaCartao(Cartao c, decimal usado, decimal faturaAberta, bool selecionado)
        {
            Modelo = c;
            Nome = c.Nome;
            Cor = c.Cor;
            Dias = $"fecha dia {c.DiaFechamento} · vence dia {c.DiaVencimento}";
            FaturaAberta = Dinheiro.Formatar(faturaAberta);
            double pct = c.Limite > 0 ? (double)Math.Min(100m, usado / c.Limite * 100m) : 0;
            Uso = pct;
            TomUso = pct > 80 ? "neg" : pct > 60 ? "aviso" : null;
            Limite = c.Limite > 0
                ? $"{Dinheiro.Formatar(Math.Max(0m, c.Limite - usado))} disponíveis de {Dinheiro.Formatar(c.Limite)}"
                : $"{Dinheiro.Formatar(usado)} em faturas a pagar";
            Selecionado = selecionado;
        }

        public Cartao Modelo { get; }
        public string Nome { get; }
        public string Cor { get; }
        public string Dias { get; }
        public string FaturaAberta { get; }
        public double Uso { get; }
        public string TomUso { get; }
        public string Limite { get; }
        public bool Selecionado { get; }
    }

    public class LinhaParcela
    {
        public LinhaParcela(CartaoParcela p)
        {
            CompraId = p.CompraId;
            Data = p.DataCompra.ToString("dd/MM/yy");
            Descricao = p.Descricao;
            Categoria = PainelViewModel.JuntarCategoria(p.CategoriaNome, p.SubcategoriaNome);
            Parcela = p.Parcelas <= 1 ? "à vista" : $"{p.Numero}/{p.Parcelas}";
            TomParcela = p.Parcelas <= 1 ? null : "destaque";
            ValorNum = p.Valor;
            Valor = Dinheiro.Formatar(p.Valor);
        }

        public int CompraId { get; }
        public string Data { get; }
        public string Descricao { get; }
        public string Categoria { get; }
        public string Parcela { get; }
        public string TomParcela { get; }
        public decimal ValorNum { get; }
        public string Valor { get; }
    }
}
