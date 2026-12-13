using System.Collections.ObjectModel;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;
using ControleFinanceiro.Repositorios;
using ControleFinanceiro.Servicos;

namespace ControleFinanceiro.ViewModels
{
    /// <summary>
    /// Investimentos: renda fixa (valor atualizado pelo usuário) e ações/FIIs (cotação da brapi.dev).
    /// Aplicar/comprar tira dinheiro da conta escolhida; resgatar/vender devolve. Nada disso conta como despesa.
    /// </summary>
    public class InvestimentosViewModel : PaginaBase
    {
        public const string ModoNovaRf = "novaRf";
        public const string ModoDetalheRf = "detalheRf";
        public const string ModoAcao = "acao";

        private DateTime _ultimaBusca = DateTime.MinValue;

        public InvestimentosViewModel(MainViewModel principal) : base(principal)
        {
            Abas = new List<Opcao> { new Opcao("fixa", "Renda fixa"), new Opcao("acoes", "Ações e FIIs") };
            _aba = Abas[0];
            OperacoesAcao = new List<Opcao> { new Opcao("C", "Compra"), new Opcao("V", "Venda"), new Opcao("P", "Provento") };
            _acOp = OperacoesAcao[0];
            TiposRf = RendaFixaRepo.Tipos.ToList();
            Indexadores = RendimentoServico.Indexadores.Select(x => new Opcao(x.Codigo, x.Nome)).ToList();
            AtualizarRendimentosCommand = new AsyncCommand(() => AtualizarRendimentosAsync(true));

            NovaAplicacaoCommand = new RelayCommand(NovaAplicacao);
            SalvarRfCommand = new RelayCommand(SalvarRf);
            AtualizarValorCommand = new RelayCommand(AtualizarValor);
            AportarCommand = new RelayCommand(Aportar);
            ResgatarCommand = new RelayCommand(Resgatar);
            EditarDadosRfCommand = new RelayCommand(EditarDadosRf);
            ExcluirRfCommand = new RelayCommand(ExcluirRf);
            FecharDetalheCommand = new RelayCommand(NovaAplicacao);
            SalvarAcaoCommand = new RelayCommand(SalvarAcao);
            NovaOperacaoCommand = new RelayCommand(NovaOperacao);
            ExcluirAcaoCommand = new RelayCommand(ExcluirAcao, () => EditandoAcaoId > 0 || EditandoProventoId > 0);
            AtualizarCotacoesCommand = new AsyncCommand(() => AtualizarCotacoesAsync(true));
            IrConfiguracoesCommand = new RelayCommand(() => Principal.IrPara("config"));

            NovaAplicacao();
            NovaOperacao();
        }

        public override string Titulo => "Investimentos";
        public override string Subtitulo => "Renda fixa, ações e fundos imobiliários";
        public override bool UsaMes => true;

        // ================================================================ resumo
        public string TotalInvestido { get; private set; }
        public string RendaFixaTotal { get; private set; }
        public string RendaFixaDetalhe { get; private set; }
        public string AcoesTotal { get; private set; }
        public string AcoesResultado { get; private set; }
        public string AcoesResultadoTom { get; private set; }
        public string RendeuTitulo { get; private set; }
        public string RendeuMes { get; private set; }
        public string RendeuTom { get; private set; }

        // ================================================================ abas
        public List<Opcao> Abas { get; }
        private Opcao _aba;
        public Opcao Aba
        {
            get => _aba;
            set
            {
                if (!Set(ref _aba, value)) return;
                OnPropertyChanged(nameof(AbaFixa));
                OnPropertyChanged(nameof(AbaAcoes));
                if (AbaAcoes) Modo = ModoAcao;
                else NovaAplicacao();
            }
        }
        public bool AbaFixa => Aba?.Valor == "fixa";
        public bool AbaAcoes => Aba?.Valor == "acoes";

        // ================================================================ listas
        public ObservableCollection<LinhaRendaFixa> RendaFixa { get; } = new ObservableCollection<LinhaRendaFixa>();
        public bool SemRendaFixa => RendaFixa.Count == 0;
        public List<LinhaAcao> Acoes { get; private set; } = new List<LinhaAcao>();
        public bool SemAcoes => Acoes.Count == 0;
        public ObservableCollection<LinhaOperacaoAcao> Operacoes { get; } = new ObservableCollection<LinhaOperacaoAcao>();
        public bool SemOperacoes => Operacoes.Count == 0;
        public List<LinhaDistribuicao> Distribuicao { get; private set; } = new List<LinhaDistribuicao>();
        public bool SemDistribuicao => Distribuicao.Count == 0;

        private string _statusCotacao;
        public string StatusCotacao { get => _statusCotacao; private set => Set(ref _statusCotacao, value); }

        // ---------------- rendimento automático (renda fixa)
        public AsyncCommand AtualizarRendimentosCommand { get; }
        private string _statusRendimento;
        public string StatusRendimento { get => _statusRendimento; private set => Set(ref _statusRendimento, value); }
        public bool TemAutomaticas => RendaFixa.Any(l => l.Modelo.Automatico);
        public bool SemAutomaticas => !TemAutomaticas;

        public List<Opcao> Indexadores { get; }
        private Opcao _rfIndexador;
        public Opcao RfIndexador
        {
            get => _rfIndexador;
            set
            {
                if (!Set(ref _rfIndexador, value)) return;
                OnPropertyChanged(nameof(RfManual));
                OnPropertyChanged(nameof(MostrarIndice));
                OnPropertyChanged(nameof(RotuloIndice));
                OnPropertyChanged(nameof(DicaIndice));
            }
        }
        public bool RfManual => RfIndexador == null || RfIndexador.Valor == "manual";
        public bool MostrarIndice => !RfManual && RfIndexador.Valor != "poupanca";
        public string RotuloIndice => RfIndexador?.Valor switch
        {
            "cdi" => "Percentual do CDI",
            "selic" => "Percentual da Selic",
            "ipca" => "Taxa além do IPCA (% ao ano)",
            "pre" => "Taxa (% ao ano)",
            _ => "Taxa"
        };
        public string DicaIndice => RfIndexador?.Valor switch
        {
            "cdi" => "Ex.: 100 para \"100% do CDI\" (caixinhas Nubank e Inter), 110 para \"110% do CDI\".",
            "selic" => "Tesouro Selic: 100.",
            "ipca" => "Ex.: 6,5 para \"IPCA + 6,5%\" (Tesouro IPCA+).",
            "pre" => "Ex.: 12,5 para \"12,5% ao ano\" (CDB ou Tesouro Prefixado).",
            "poupanca" => "Calcula pela regra da poupança (0,5% ao mês ou 70% da Selic).",
            _ => "Você copia o saldo do app do banco quando quiser."
        };
        private string _rfIndiceTaxa;
        public string RfIndiceTaxa { get => _rfIndiceTaxa; set => Set(ref _rfIndiceTaxa, value); }

        public bool DetAutomatico { get; private set; }
        public bool DetManual => !DetAutomatico;

        private LinhaRendaFixa _rfSelecionada;
        public LinhaRendaFixa RfSelecionada
        {
            get => _rfSelecionada;
            set
            {
                if (!Set(ref _rfSelecionada, value) || value == null) return;
                AbrirDetalhe(value.Modelo);
            }
        }

        private LinhaOperacaoAcao _operacaoSelecionada;
        public LinhaOperacaoAcao OperacaoSelecionada
        {
            get => _operacaoSelecionada;
            set
            {
                if (!Set(ref _operacaoSelecionada, value) || value == null) return;
                EditarOperacao(value);
            }
        }

        // ================================================================ painel lateral
        private string _modo = ModoNovaRf;
        public string Modo
        {
            get => _modo;
            private set
            {
                Set(ref _modo, value);
                OnPropertyChanged(nameof(ModoNovaRfAtivo));
                OnPropertyChanged(nameof(ModoDetalheRfAtivo));
                OnPropertyChanged(nameof(ModoAcaoAtivo));
            }
        }
        public bool ModoNovaRfAtivo => Modo == ModoNovaRf;
        public bool ModoDetalheRfAtivo => Modo == ModoDetalheRf;
        public bool ModoAcaoAtivo => Modo == ModoAcao;

        /// <summary>Contas para escolher de onde sai / para onde volta o dinheiro (inclui "não movimentar").</summary>
        public List<ContaBancaria> ContasMovimento { get; private set; } = new List<ContaBancaria>();
        public List<ContaBancaria> ContasProvento { get; private set; } = new List<ContaBancaria>();
        public List<string> TiposRf { get; }

        // ---------------- nova aplicação / editar dados
        private int _editandoRfId;
        public int EditandoRfId
        {
            get => _editandoRfId;
            private set { Set(ref _editandoRfId, value); OnPropertyChanged(nameof(TituloFormRf)); OnPropertyChanged(nameof(NovaRf)); }
        }
        public bool NovaRf => EditandoRfId == 0;
        public string TituloFormRf => EditandoRfId > 0 ? "Editar dados da aplicação" : "Nova aplicação";

        private string _rfNome;
        public string RfNome { get => _rfNome; set => Set(ref _rfNome, value); }
        private string _rfTipo;
        public string RfTipo
        {
            get => _rfTipo;
            set { if (Set(ref _rfTipo, value) && value == "Poupança / Caixinha") RfLiquidez = true; }
        }
        private string _rfInstituicao;
        public string RfInstituicao { get => _rfInstituicao; set => Set(ref _rfInstituicao, value); }
        private string _rfValor;
        public string RfValor { get => _rfValor; set => Set(ref _rfValor, value); }
        private DateTime? _rfData = DateTime.Today;
        public DateTime? RfData { get => _rfData; set => Set(ref _rfData, value); }
        private string _rfTaxa;
        public string RfTaxa { get => _rfTaxa; set => Set(ref _rfTaxa, value); }
        private DateTime? _rfVencimento;
        public DateTime? RfVencimento { get => _rfVencimento; set => Set(ref _rfVencimento, value); }
        private bool _rfLiquidez;
        public bool RfLiquidez { get => _rfLiquidez; set => Set(ref _rfLiquidez, value); }
        private ContaBancaria _rfConta;
        public ContaBancaria RfConta { get => _rfConta; set => Set(ref _rfConta, value); }
        private string _rfObs;
        public string RfObs { get => _rfObs; set => Set(ref _rfObs, value); }

        // ---------------- detalhe de uma aplicação
        private Investimento _detalhe;
        public string DetTitulo { get; private set; }
        public string DetResumo { get; private set; }
        public string DetValorAtualTexto { get; private set; }
        public string DetRendimentoTexto { get; private set; }
        public string DetRendimentoTom { get; private set; }

        private string _detValor;
        public string DetValor { get => _detValor; set => Set(ref _detValor, value); }
        private DateTime? _detData = DateTime.Today;
        public DateTime? DetData { get => _detData; set => Set(ref _detData, value); }
        private string _detAporte;
        public string DetAporte { get => _detAporte; set => Set(ref _detAporte, value); }
        private ContaBancaria _detContaAporte;
        public ContaBancaria DetContaAporte { get => _detContaAporte; set => Set(ref _detContaAporte, value); }
        private string _detResgate;
        public string DetResgate { get => _detResgate; set => Set(ref _detResgate, value); }
        private ContaBancaria _detContaResgate;
        public ContaBancaria DetContaResgate { get => _detContaResgate; set => Set(ref _detContaResgate, value); }
        private bool _detResgateTotal;
        public bool DetResgateTotal
        {
            get => _detResgateTotal;
            set
            {
                if (!Set(ref _detResgateTotal, value)) return;
                if (value && _detalhe != null) DetResgate = Dinheiro.Numero(_detalhe.ValorAtual, 2);
            }
        }

        // ---------------- ações: compra / venda / provento
        public List<Opcao> OperacoesAcao { get; }
        private Opcao _acOp;
        public Opcao AcOp
        {
            get => _acOp;
            set
            {
                if (!Set(ref _acOp, value)) return;
                OnPropertyChanged(nameof(AcEhProvento));
                OnPropertyChanged(nameof(AcNaoProvento));
                OnPropertyChanged(nameof(RotuloContaAcao));
                CalcularTotalAcao();
            }
        }
        public bool AcEhProvento => AcOp?.Valor == "P";
        public bool AcNaoProvento => !AcEhProvento;
        public string RotuloContaAcao => AcOp?.Valor == "C" ? "Dinheiro saiu de" : (AcOp?.Valor == "V" ? "Dinheiro entrou em" : "Caiu na conta");

        private int _editandoAcaoId;
        public int EditandoAcaoId
        {
            get => _editandoAcaoId;
            private set { Set(ref _editandoAcaoId, value); OnPropertyChanged(nameof(TituloFormAcao)); OnPropertyChanged(nameof(EditandoOperacao)); }
        }
        private int _editandoProventoId;
        public int EditandoProventoId
        {
            get => _editandoProventoId;
            private set { Set(ref _editandoProventoId, value); OnPropertyChanged(nameof(TituloFormAcao)); OnPropertyChanged(nameof(EditandoOperacao)); }
        }
        private AcaoProvento _proventoEditando;
        public bool EditandoOperacao => EditandoAcaoId > 0 || EditandoProventoId > 0;
        public string TituloFormAcao => EditandoOperacao ? "Editar operação" : "Registrar compra, venda ou provento";

        private string _acTicker;
        public string AcTicker { get => _acTicker; set => Set(ref _acTicker, value?.ToUpperInvariant()); }
        private DateTime? _acData = DateTime.Today;
        public DateTime? AcData { get => _acData; set => Set(ref _acData, value); }
        private string _acQtd;
        public string AcQtd { get => _acQtd; set { if (Set(ref _acQtd, value)) CalcularTotalAcao(); } }
        private string _acPreco;
        public string AcPreco { get => _acPreco; set { if (Set(ref _acPreco, value)) CalcularTotalAcao(); } }
        private string _acTaxa = "0,00";
        public string AcTaxa { get => _acTaxa; set { if (Set(ref _acTaxa, value)) CalcularTotalAcao(); } }
        private string _acValorProvento;
        public string AcValorProvento { get => _acValorProvento; set { if (Set(ref _acValorProvento, value)) CalcularTotalAcao(); } }
        private ContaBancaria _acConta;
        public ContaBancaria AcConta { get => _acConta; set => Set(ref _acConta, value); }
        private string _acObs;
        public string AcObs { get => _acObs; set => Set(ref _acObs, value); }
        public string AcTotal { get; private set; } = "R$ 0,00";

        public bool SemChaveBrapi => string.IsNullOrWhiteSpace(ConfigRepo.Ler("brapi_token", ""));

        // ================================================================ comandos
        public RelayCommand NovaAplicacaoCommand { get; }
        public RelayCommand SalvarRfCommand { get; }
        public RelayCommand AtualizarValorCommand { get; }
        public RelayCommand AportarCommand { get; }
        public RelayCommand ResgatarCommand { get; }
        public RelayCommand EditarDadosRfCommand { get; }
        public RelayCommand ExcluirRfCommand { get; }
        public RelayCommand FecharDetalheCommand { get; }
        public RelayCommand SalvarAcaoCommand { get; }
        public RelayCommand NovaOperacaoCommand { get; }
        public RelayCommand ExcluirAcaoCommand { get; }
        public AsyncCommand AtualizarCotacoesCommand { get; }
        public RelayCommand IrConfiguracoesCommand { get; }

        // ================================================================ carga

        public override void Carregar()
        {
            var contas = ContaBancariaRepo.Listar();
            var mov = new List<ContaBancaria> { new ContaBancaria { Id = 0, Nome = "Não movimentar nenhuma conta" } };
            mov.AddRange(contas);
            ContasMovimento = mov;
            ContasProvento = contas;
            OnPropertyChanged(nameof(ContasMovimento));
            OnPropertyChanged(nameof(ContasProvento));
            OnPropertyChanged(nameof(SemChaveBrapi));

            if (RfConta == null || mov.All(c => c.Id != RfConta.Id)) RfConta = mov.Count > 1 ? mov[1] : mov[0];
            else RfConta = mov.First(c => c.Id == RfConta.Id);
            if (AcConta == null || mov.All(c => c.Id != AcConta.Id)) AcConta = mov.Count > 1 ? mov[1] : mov[0];
            else AcConta = mov.First(c => c.Id == AcConta.Id);

            CarregarDados();

            if (TemAutomaticas && !RendimentoServico.AtualizadoHoje && !_buscandoRendimentos)
                AtualizarRendimentosCommand.Execute(null);

            bool temAcoes = Acoes.Count > 0;
            if (temAcoes && DateTime.Now - _ultimaBusca > TimeSpan.FromMinutes(15))
                AtualizarCotacoesCommand.Execute(null);
        }

        private void CarregarDados()
        {
            DateTime hoje = DateTime.Today;

            // ---- renda fixa
            var aplicacoes = RendaFixaRepo.Listar();
            RendaFixa.Clear();
            foreach (var i in aplicacoes) RendaFixa.Add(new LinhaRendaFixa(i, hoje));
            OnPropertyChanged(nameof(TemAutomaticas));
            OnPropertyChanged(nameof(SemAutomaticas));
            if (StatusRendimento == null && aplicacoes.Any(x => x.Automatico && x.AtualizadoEm.HasValue))
                StatusRendimento = $"Rendimentos calculados até {aplicacoes.Where(x => x.Automatico).Max(x => x.AtualizadoEm):dd/MM/yyyy} (taxas do Banco Central)";
            decimal totalRf = aplicacoes.Sum(i => i.ValorAtual);
            int instituicoes = aplicacoes.Select(i => (i.Instituicao ?? "").Trim().ToLowerInvariant()).Where(s => s.Length > 0).Distinct().Count();
            RendaFixaTotal = Dinheiro.Formatar(totalRf);
            RendaFixaDetalhe = aplicacoes.Count == 0
                ? "nenhuma aplicação ainda"
                : $"{Plural(aplicacoes.Count, "aplicação", "aplicações")}" + (instituicoes > 0 ? $" · {Plural(instituicoes, "instituição", "instituições")}" : "");

            // ---- ações e FIIs
            var transacoes = AcoesRepo.Transacoes();
            var proventos = AcoesRepo.Proventos();
            var posicoes = CarteiraServico.PosicoesAcoes(transacoes).Where(p => p.Quantidade > 0).OrderByDescending(p => p.ValorAtual).ToList();
            var provAno = proventos.Where(p => p.Data.Year == hoje.Year)
                .GroupBy(p => p.Ticker, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Sum(p => p.Valor), StringComparer.OrdinalIgnoreCase);
            Acoes = posicoes.Select(p => new LinhaAcao(p, provAno.TryGetValue(p.Ticker, out var v) ? v : 0m)).ToList();
            decimal totalAcoes = posicoes.Sum(p => p.ValorAtual);
            decimal resultadoAcoes = posicoes.Sum(p => p.Resultado);
            AcoesTotal = Dinheiro.Formatar(totalAcoes);
            AcoesResultado = posicoes.Count == 0 ? "nenhum ativo ainda" : Dinheiro.ComSinal(resultadoAcoes) + " sobre o preço médio";
            AcoesResultadoTom = posicoes.Count == 0 ? "suave" : (resultadoAcoes > 0 ? "pos" : (resultadoAcoes < 0 ? "neg" : null));

            Operacoes.Clear();
            var linhas = transacoes.Select(t => new LinhaOperacaoAcao(t))
                .Concat(proventos.Select(p => new LinhaOperacaoAcao(p)))
                .OrderByDescending(l => l.DataOrdem).ThenByDescending(l => l.IdOrdem);
            foreach (var l in linhas) Operacoes.Add(l);

            // ---- total e rendimento do mês escolhido
            TotalInvestido = Dinheiro.Formatar(totalRf + totalAcoes);
            decimal rendeuRf = RendaFixaRepo.RendimentoNoPeriodo(InicioMes, FimMes);
            decimal provMes = proventos.Where(p => p.Data >= InicioMes && p.Data <= FimMes).Sum(p => p.Valor);
            decimal rendeu = rendeuRf + provMes;
            RendeuTitulo = "Rendeu em " + Dinheiro.NomeMes(InicioMes.Month).ToLower(Dinheiro.PtBr);
            RendeuMes = Dinheiro.ComSinal(rendeu);
            RendeuTom = rendeu > 0 ? "pos" : (rendeu < 0 ? "neg" : null);

            // ---- distribuição por tipo
            var grupos = aplicacoes.GroupBy(i => i.Tipo).Select(g => (Nome: g.Key, Valor: g.Sum(i => i.ValorAtual))).ToList();
            decimal acoesSo = posicoes.Where(p => !p.EhFii).Sum(p => p.ValorAtual);
            decimal fiis = posicoes.Where(p => p.EhFii).Sum(p => p.ValorAtual);
            if (acoesSo > 0) grupos.Add(("Ações", acoesSo));
            if (fiis > 0) grupos.Add(("FIIs", fiis));
            decimal soma = grupos.Sum(g => g.Valor);
            string[] cores = { "#6E9BFF", "#3DCB8E", "#F5B33F", "#FF7A66", "#B78CFF", "#4FC6D8", "#E86FB0" };
            Distribuicao = grupos.Where(g => g.Valor > 0).OrderByDescending(g => g.Valor)
                .Select((g, idx) => new LinhaDistribuicao
                {
                    Nome = g.Nome,
                    Valor = Dinheiro.Formatar(g.Valor),
                    Percentual = soma > 0 ? Dinheiro.Percentual(g.Valor / soma) : "0%",
                    Largura = soma > 0 ? (double)(g.Valor / soma * 100m) : 0,
                    Cor = cores[idx % cores.Length]
                }).ToList();

            var ultima = AcoesRepo.Cotacoes().Values.Where(c => c.Em.HasValue).Select(c => c.Em.Value).DefaultIfEmpty().Max();
            if (string.IsNullOrEmpty(StatusCotacao) || !StatusCotacao.StartsWith("Buscando"))
                StatusCotacao = ultima == default ? "Cotações ainda não carregadas" : $"Cotações de {ultima:dd/MM/yyyy HH:mm} (brapi.dev)";

            // mantém o detalhe aberto atualizado
            if (Modo == ModoDetalheRf && _detalhe != null)
            {
                var atual = RendaFixaRepo.Obter(_detalhe.Id);
                if (atual != null && atual.Ativo) PreencherDetalhe(atual);
                else NovaAplicacao();
            }

            foreach (var n in new[]
                     {
                         nameof(TotalInvestido), nameof(RendaFixaTotal), nameof(RendaFixaDetalhe), nameof(AcoesTotal),
                         nameof(AcoesResultado), nameof(AcoesResultadoTom), nameof(RendeuTitulo), nameof(RendeuMes), nameof(RendeuTom),
                         nameof(SemRendaFixa), nameof(Acoes), nameof(SemAcoes), nameof(SemOperacoes), nameof(Distribuicao), nameof(SemDistribuicao)
                     })
                OnPropertyChanged(n);
        }

        private static string Plural(int n, string um, string varios) => n == 1 ? $"1 {um}" : $"{n} {varios}";

        private bool _buscandoRendimentos;

        private async Task AtualizarRendimentosAsync(bool avisar)
        {
            if (_buscandoRendimentos) return;
            if (!TemAutomaticas)
            {
                if (avisar) Mensagens.Atencao("Nenhuma aplicação está com cálculo automático. Abra uma aplicação, clique em \"Editar dados\" e escolha como ela rende (% do CDI, IPCA + taxa...).",
                    "Rendimento automático");
                return;
            }
            _buscandoRendimentos = true;
            StatusRendimento = "Buscando taxas do Banco Central…";
            try
            {
                StatusRendimento = await RendimentoServico.AtualizarAsync();
            }
            finally
            {
                _buscandoRendimentos = false;
            }
            CarregarDados();
            if (_detalhe != null)
            {
                var atual = RendaFixaRepo.Obter(_detalhe.Id);
                if (atual != null && Modo == ModoDetalheRf) PreencherDetalhe(atual);
            }
            if (avisar) Mensagens.Aviso("Rendimentos atualizados");
        }

        private async Task AtualizarCotacoesAsync(bool avisar)
        {
            var tickers = CarteiraServico.PosicoesAcoes(AcoesRepo.Transacoes()).Where(p => p.Quantidade > 0).Select(p => p.Ticker).ToList();
            if (tickers.Count == 0)
            {
                if (avisar) Mensagens.Aviso("Nenhum ativo na carteira");
                return;
            }
            _ultimaBusca = DateTime.Now;
            StatusCotacao = "Buscando cotações…";
            string chave = ConfigRepo.Ler("brapi_token", "");
            var precos = await CotacaoServico.AcoesAsync(tickers, chave);
            DateTime agora = DateTime.Now;
            foreach (var kv in precos) AcoesRepo.GravarCotacao(kv.Key, kv.Value.Preco, kv.Value.Nome, agora);

            int faltaram = tickers.Count(t => !precos.ContainsKey(t));
            if (precos.Count == 0)
            {
                StatusCotacao = string.IsNullOrWhiteSpace(chave)
                    ? "Não foi possível buscar as cotações. Sem a chave da brapi.dev, só PETR4, VALE3, MGLU3 e ITUB4 funcionam."
                    : "Não foi possível buscar as cotações agora (sem internet ou chave inválida). Mostrando as últimas salvas.";
                _ultimaBusca = DateTime.MinValue;
            }
            else
            {
                StatusCotacao = $"Cotações de {agora:dd/MM/yyyy HH:mm} (brapi.dev)" +
                                (faltaram > 0 ? $" · {Plural(faltaram, "ativo sem cotação", "ativos sem cotação")}" : "");
            }
            CarregarDados();
            if (avisar && precos.Count > 0) Mensagens.Aviso("Cotações atualizadas");
        }

        // ================================================================ renda fixa

        private void NovaAplicacao()
        {
            _rfSelecionada = null;
            OnPropertyChanged(nameof(RfSelecionada));
            _detalhe = null;
            EditandoRfId = 0;
            RfNome = "";
            RfTipo = TiposRf[1];
            RfInstituicao = "";
            RfValor = "";
            RfData = DateTime.Today;
            RfTaxa = "";
            RfIndexador = Indexadores.First(x => x.Valor == "cdi");
            RfIndiceTaxa = "100";
            RfVencimento = null;
            RfLiquidez = false;
            RfObs = "";
            if (RfConta == null && ContasMovimento.Count > 0) RfConta = ContasMovimento.Count > 1 ? ContasMovimento[1] : ContasMovimento[0];
            Modo = AbaAcoes ? ModoAcao : ModoNovaRf;
        }

        private void SalvarRf()
        {
            string indexador = RfIndexador?.Valor ?? "manual";
            decimal? indice = null;
            if (indexador is "cdi" or "selic" or "ipca" or "pre")
            {
                if (!Dinheiro.TentarLer(RfIndiceTaxa, out decimal t) || t <= 0 || t > 1000)
                {
                    Mensagens.Atencao($"Informe o campo \"{RotuloIndice}\". {DicaIndice}");
                    return;
                }
                indice = t;
            }
            var i = new Investimento
            {
                Id = EditandoRfId,
                Nome = RfNome,
                Tipo = RfTipo,
                Instituicao = string.IsNullOrWhiteSpace(RfInstituicao) ? null : RfInstituicao.Trim(),
                DataAplicacao = RfData ?? DateTime.Today,
                Taxa = indexador != "manual" ? RendimentoServico.DescreverTaxa(indexador, indice)
                     : string.IsNullOrWhiteSpace(RfTaxa) ? null : RfTaxa.Trim(),
                Indexador = indexador,
                IndiceTaxa = indice,
                Vencimento = RfLiquidez ? null : RfVencimento,
                LiquidezDiaria = RfLiquidez,
                Obs = string.IsNullOrWhiteSpace(RfObs) ? null : RfObs.Trim()
            };

            if (EditandoRfId > 0)
            {
                RendaFixaRepo.SalvarDados(i);
                RendimentoServico.Recalcular(i.Id);
                Mensagens.Aviso("Dados atualizados");
                var atual = RendaFixaRepo.Obter(i.Id);
                CarregarDados();
                if (atual != null) AbrirDetalhe(atual);
                return;
            }

            if (!Dinheiro.TentarLer(RfValor, out decimal valor) || valor <= 0)
            {
                Mensagens.Atencao("Informe o valor aplicado, por exemplo 5.000,00.");
                return;
            }
            RendaFixaRepo.Aplicar(i, valor, RfConta?.Id > 0 ? RfConta.Id : null);
            RendimentoServico.Recalcular(i.Id);
            Mensagens.Aviso("Aplicação registrada");
            if (i.Automatico && i.DataAplicacao < DateTime.Today) AtualizarRendimentosCommand.Execute(null);
            NovaAplicacao();
            CarregarDados();
        }

        private void AbrirDetalhe(Investimento i)
        {
            PreencherDetalhe(i);
            DetValor = Dinheiro.Numero(i.ValorAtual, 2);
            DetData = DateTime.Today;
            DetAporte = "";
            DetResgate = "";
            _detResgateTotal = false;
            OnPropertyChanged(nameof(DetResgateTotal));
            var padrao = ContasMovimento.Count > 1 ? ContasMovimento[1] : ContasMovimento.FirstOrDefault();
            DetContaAporte = padrao;
            DetContaResgate = padrao;
            Modo = ModoDetalheRf;
        }

        private void PreencherDetalhe(Investimento i)
        {
            _detalhe = i;
            DetTitulo = i.Nome;
            var partes = new List<string> { i.Tipo };
            if (!string.IsNullOrEmpty(i.Instituicao)) partes.Add(i.Instituicao);
            if (!string.IsNullOrEmpty(i.Taxa)) partes.Add(i.Taxa);
            partes.Add(i.LiquidezDiaria ? "liquidez diária" : (i.Vencimento.HasValue ? "vence " + i.Vencimento.Value.ToString("dd/MM/yyyy") : "sem vencimento"));
            DetResumo = string.Join(" · ", partes);
            DetValorAtualTexto = Dinheiro.Formatar(i.ValorAtual) +
                                 (i.AtualizadoEm.HasValue ? $" (atualizado em {i.AtualizadoEm.Value:dd/MM/yyyy})" : "");
            DetRendimentoTexto = $"{Dinheiro.ComSinal(i.Rendimento)} sobre {Dinheiro.Formatar(i.Investido)} investidos";
            DetRendimentoTom = i.Rendimento > 0 ? "pos" : (i.Rendimento < 0 ? "neg" : null);
            DetAutomatico = i.Automatico;
            if (i.Automatico)
                DetValorAtualTexto = Dinheiro.Formatar(i.ValorAtual) +
                                     (i.AtualizadoEm.HasValue ? $" (calculado até {i.AtualizadoEm.Value:dd/MM/yyyy})" : "");
            foreach (var n in new[] { nameof(DetTitulo), nameof(DetResumo), nameof(DetValorAtualTexto), nameof(DetRendimentoTexto),
                         nameof(DetRendimentoTom), nameof(DetAutomatico), nameof(DetManual) })
                OnPropertyChanged(n);
        }

        private void AtualizarValor()
        {
            if (_detalhe == null) return;
            if (!Dinheiro.TentarLer(DetValor, out decimal v) || v < 0)
            {
                Mensagens.Atencao("Informe o valor que aparece no app do banco, por exemplo 10.982,40.");
                return;
            }
            RendaFixaRepo.AtualizarValor(_detalhe.Id, v, DetData ?? DateTime.Today);
            Mensagens.Aviso("Valor atualizado");
            CarregarDados();
        }

        private void Aportar()
        {
            if (_detalhe == null) return;
            if (!Dinheiro.TentarLer(DetAporte, out decimal v) || v <= 0)
            {
                Mensagens.Atencao("Informe quanto você vai aplicar a mais.");
                return;
            }
            RendaFixaRepo.Aportar(_detalhe, v, DetData ?? DateTime.Today, DetContaAporte?.Id > 0 ? DetContaAporte.Id : null);
            RendimentoServico.Recalcular(_detalhe.Id);
            Mensagens.Aviso("Aplicação registrada");
            DetAporte = "";
            CarregarDados();
        }

        private void Resgatar()
        {
            if (_detalhe == null) return;
            if (!Dinheiro.TentarLer(DetResgate, out decimal v) || v <= 0)
            {
                Mensagens.Atencao("Informe o valor que caiu na conta com o resgate.");
                return;
            }
            bool total = DetResgateTotal;
            if (!total && v >= _detalhe.ValorAtual)
            {
                total = Mensagens.Confirmar("O valor é igual ou maior que o saldo da aplicação. Encerrar a aplicação (resgate total)?",
                    "Resgate total?", "Encerrar aplicação", "Manter aberta");
            }
            RendaFixaRepo.Resgatar(_detalhe, v, DetData ?? DateTime.Today, DetContaResgate?.Id > 0 ? DetContaResgate.Id : null, total);
            if (!total) RendimentoServico.Recalcular(_detalhe.Id);
            Mensagens.Aviso(total ? "Aplicação encerrada" : "Resgate registrado");
            DetResgate = "";
            CarregarDados();
        }

        private void EditarDadosRf()
        {
            if (_detalhe == null) return;
            var i = _detalhe;
            EditandoRfId = i.Id;
            RfNome = i.Nome;
            RfTipo = TiposRf.Contains(i.Tipo) ? i.Tipo : TiposRf.Last();
            RfInstituicao = i.Instituicao;
            RfData = i.DataAplicacao;
            RfTaxa = i.Automatico ? "" : i.Taxa;
            RfIndexador = Indexadores.FirstOrDefault(x => x.Valor == i.Indexador) ?? Indexadores[0];
            // Aplicação ainda manual: já deixa o número da taxa antiga ("110% do CDI" → 110) para facilitar a troca
            var numero = System.Text.RegularExpressions.Regex.Match(i.Taxa ?? "", @"\d+([.,]\d+)?");
            RfIndiceTaxa = i.IndiceTaxa.HasValue ? i.IndiceTaxa.Value.ToString("0.##", Dinheiro.PtBr) : (numero.Success ? numero.Value : "100");
            RfVencimento = i.Vencimento;
            RfLiquidez = i.LiquidezDiaria;
            RfObs = i.Obs;
            Modo = ModoNovaRf;
        }

        private void ExcluirRf()
        {
            if (_detalhe == null) return;
            if (!Mensagens.ConfirmarExclusao(
                    $"\"{_detalhe.Nome}\" e todo o seu histórico serão apagados. As aplicações e resgates deixam de mexer no saldo das contas.\n\n" +
                    "Se você só resgatou o dinheiro, use \"Resgatar\" com resgate total em vez de excluir.",
                    "Excluir aplicação"))
                return;
            RendaFixaRepo.Excluir(_detalhe.Id);
            Mensagens.Aviso("Aplicação excluída");
            NovaAplicacao();
            CarregarDados();
        }

        // ================================================================ ações e FIIs

        private void NovaOperacao()
        {
            _operacaoSelecionada = null;
            OnPropertyChanged(nameof(OperacaoSelecionada));
            EditandoAcaoId = 0;
            EditandoProventoId = 0;
            _proventoEditando = null;
            AcOp = OperacoesAcao[0];
            AcTicker = "";
            AcData = DateTime.Today;
            AcQtd = "";
            AcPreco = "";
            AcTaxa = "0,00";
            AcValorProvento = "";
            AcObs = "";
        }

        private void EditarOperacao(LinhaOperacaoAcao l)
        {
            if (l.Transacao != null)
            {
                var t = l.Transacao;
                EditandoProventoId = 0;
                _proventoEditando = null;
                EditandoAcaoId = t.Id;
                AcOp = OperacoesAcao.First(o => o.Valor == t.Tipo);
                AcTicker = t.Ticker;
                AcData = t.Data;
                AcQtd = CriptoViewModel.FormatarQuantidade(t.Quantidade);
                AcPreco = Dinheiro.Numero(t.Preco, 2);
                AcTaxa = Dinheiro.Numero(t.Taxa, 2);
                AcConta = ContasMovimento.FirstOrDefault(c => c.Id == (t.ContaId ?? 0)) ?? ContasMovimento.FirstOrDefault();
                AcObs = t.Obs;
            }
            else
            {
                var p = l.Provento;
                EditandoAcaoId = 0;
                EditandoProventoId = p.Id;
                _proventoEditando = p;
                AcOp = OperacoesAcao.First(o => o.Valor == "P");
                AcTicker = p.Ticker;
                AcData = p.Data;
                AcValorProvento = Dinheiro.Numero(p.Valor, 2);
                AcConta = ContasMovimento.FirstOrDefault(c => c.Id == (p.ContaId ?? 0)) ?? ContasMovimento.FirstOrDefault();
                AcObs = p.Obs;
            }
        }

        private void CalcularTotalAcao()
        {
            decimal total;
            if (AcEhProvento) total = Dinheiro.LerOuZero(AcValorProvento);
            else
            {
                decimal bruto = Dinheiro.LerOuZero(AcQtd) * Dinheiro.LerOuZero(AcPreco);
                decimal taxa = Dinheiro.LerOuZero(AcTaxa);
                total = AcOp?.Valor == "V" ? bruto - taxa : bruto + taxa;
            }
            AcTotal = Dinheiro.Formatar(total);
            OnPropertyChanged(nameof(AcTotal));
        }

        private void SalvarAcao()
        {
            if (AcEhProvento)
            {
                if (!Dinheiro.TentarLer(AcValorProvento, out decimal v) || v <= 0)
                {
                    Mensagens.Atencao("Informe o valor recebido, por exemplo 24,80.");
                    return;
                }
                if (AcConta == null || AcConta.Id <= 0)
                {
                    Mensagens.Atencao("Escolha a conta onde o provento caiu. Ele entra como receita nessa conta.");
                    return;
                }
                // Editar provento = apagar o antigo (e sua receita) e registrar de novo
                if (_proventoEditando != null) AcoesRepo.ExcluirProvento(_proventoEditando);
                AcoesRepo.RegistrarProvento(new AcaoProvento
                {
                    Ticker = AcTicker,
                    Data = AcData ?? DateTime.Today,
                    Valor = v,
                    ContaId = AcConta.Id,
                    Obs = string.IsNullOrWhiteSpace(AcObs) ? null : AcObs.Trim()
                });
                Mensagens.Aviso("Provento registrado (e lançado como receita)");
            }
            else
            {
                if (!Dinheiro.TentarLer(AcQtd, out decimal qtd) || qtd <= 0) { Mensagens.Atencao("Informe a quantidade, por exemplo 100."); return; }
                if (!Dinheiro.TentarLer(AcPreco, out decimal preco) || preco <= 0) { Mensagens.Atencao("Informe o preço por cota/ação, por exemplo 10,42."); return; }

                if (AcOp.Valor == "V")
                {
                    var outras = AcoesRepo.Transacoes().Where(x => x.Id != EditandoAcaoId);
                    decimal disponivel = CarteiraServico.PosicoesAcoes(outras)
                        .FirstOrDefault(p => string.Equals(p.Ticker, (AcTicker ?? "").Trim(), StringComparison.OrdinalIgnoreCase))?.Quantidade ?? 0m;
                    if (qtd > disponivel &&
                        !Mensagens.Confirmar($"Você tem {CriptoViewModel.FormatarQuantidade(disponivel)} {AcTicker} registrados e está vendendo {CriptoViewModel.FormatarQuantidade(qtd)}.",
                            "Venda maior que a posição", "Salvar assim mesmo"))
                        return;
                }

                AcoesRepo.SalvarTransacao(new AcaoTransacao
                {
                    Id = EditandoAcaoId,
                    Ticker = AcTicker,
                    Tipo = AcOp.Valor,
                    Data = AcData ?? DateTime.Today,
                    Quantidade = qtd,
                    Preco = preco,
                    Taxa = Dinheiro.LerOuZero(AcTaxa),
                    ContaId = AcConta?.Id > 0 ? AcConta.Id : null,
                    Obs = string.IsNullOrWhiteSpace(AcObs) ? null : AcObs.Trim()
                });
                Mensagens.Aviso(EditandoAcaoId == 0 ? "Operação registrada" : "Alterações salvas");
            }

            bool novoTicker = !string.IsNullOrWhiteSpace(AcTicker);
            NovaOperacao();
            CarregarDados();
            if (novoTicker) AtualizarCotacoesCommand.Execute(null);
        }

        private void ExcluirAcao()
        {
            if (EditandoProventoId > 0 && _proventoEditando != null)
            {
                if (!Mensagens.ConfirmarExclusao("O provento e a receita lançada para ele serão apagados.", "Excluir provento")) return;
                AcoesRepo.ExcluirProvento(_proventoEditando);
            }
            else if (EditandoAcaoId > 0)
            {
                if (!Mensagens.ConfirmarExclusao("Esta operação será apagada e deixa de mexer no saldo da conta.", "Excluir operação")) return;
                AcoesRepo.ExcluirTransacao(EditandoAcaoId);
            }
            else return;
            Mensagens.Aviso("Excluído");
            NovaOperacao();
            CarregarDados();
        }
    }

    // ==================================================================== linhas das tabelas

    public class LinhaRendaFixa
    {
        public LinhaRendaFixa(Investimento i, DateTime hoje)
        {
            Modelo = i;
            Nome = i.Nome;
            string quando = !i.AtualizadoEm.HasValue ? "nunca"
                : i.AtualizadoEm.Value.Date == hoje ? "hoje"
                : $"há {(hoje - i.AtualizadoEm.Value.Date).Days} {((hoje - i.AtualizadoEm.Value.Date).Days == 1 ? "dia" : "dias")}";
            Detalhe = (string.IsNullOrEmpty(i.Instituicao) ? i.Tipo : i.Instituicao) +
                      (i.Automatico ? " · automático, até " + (i.AtualizadoEm?.ToString("dd/MM") ?? "—") : " · atualizado " + quando);
            Taxa = string.IsNullOrEmpty(i.Taxa) ? "—" : i.Taxa;
            Aplicado = Dinheiro.Formatar(i.Investido);
            Valor = Dinheiro.Formatar(i.ValorAtual);
            Rendimento = Dinheiro.ComSinal(i.Rendimento);
            Percentual = i.Investido > 0 ? (i.Rendimento >= 0 ? "+" : "−") + Dinheiro.Numero(Math.Abs(i.Rendimento / i.Investido * 100m), 1) + "%" : "";
            TomRendimento = i.Rendimento > 0 ? "pos" : (i.Rendimento < 0 ? "neg" : "suave");

            if (i.LiquidezDiaria) { Vencimento = "liquidez diária"; TomVencimento = "pos"; }
            else if (!i.Vencimento.HasValue) { Vencimento = "sem vencimento"; TomVencimento = null; }
            else
            {
                int dias = (i.Vencimento.Value.Date - hoje).Days;
                if (dias < 0) { Vencimento = "venceu em " + i.Vencimento.Value.ToString("dd/MM/yyyy"); TomVencimento = "neg"; }
                else if (dias <= 30) { Vencimento = dias == 0 ? "vence hoje" : $"vence em {dias} {(dias == 1 ? "dia" : "dias")}"; TomVencimento = "aviso"; }
                else { Vencimento = i.Vencimento.Value.ToString("dd/MM/yyyy"); TomVencimento = null; }
            }
        }

        public Investimento Modelo { get; }
        public string Nome { get; }
        public string Detalhe { get; }
        public string Taxa { get; }
        public string Aplicado { get; }
        public string Valor { get; }
        public string Rendimento { get; }
        public string Percentual { get; }
        public string TomRendimento { get; }
        public string Vencimento { get; }
        public string TomVencimento { get; }
    }

    public class LinhaAcao
    {
        public LinhaAcao(CarteiraServico.PosicaoAcao p, decimal proventosAno)
        {
            Ticker = p.Ticker;
            Sigla = p.Ticker.Length >= 2 ? p.Ticker.Substring(0, 2) : p.Ticker;
            string nome = string.IsNullOrEmpty(p.Nome) || p.Nome == p.Ticker ? "" : " · " + p.Nome;
            Tipo = (p.EhFii ? "FII" : "Ação") + nome;
            Quantidade = CriptoViewModel.FormatarQuantidade(p.Quantidade);
            PrecoMedio = Dinheiro.Formatar(p.PrecoMedio);
            Cotacao = p.Cotacao.HasValue ? Dinheiro.Formatar(p.Cotacao.Value) : "sem cotação";
            Valor = Dinheiro.Formatar(p.ValorAtual);
            Resultado = Dinheiro.ComSinal(p.Resultado);
            Percentual = p.Custo > 0 ? (p.Resultado >= 0 ? "+" : "−") + Dinheiro.Numero(Math.Abs(p.Resultado / p.Custo * 100m), 1) + "%" : "";
            Tom = p.Resultado > 0 ? "pos" : (p.Resultado < 0 ? "neg" : null);
            Proventos = proventosAno > 0 ? Dinheiro.Formatar(proventosAno) : "—";
        }

        public string Ticker { get; }
        public string Sigla { get; }
        public string Tipo { get; }
        public string Quantidade { get; }
        public string PrecoMedio { get; }
        public string Cotacao { get; }
        public string Valor { get; }
        public string Resultado { get; }
        public string Percentual { get; }
        public string Tom { get; }
        public string Proventos { get; }
    }

    public class LinhaOperacaoAcao
    {
        public LinhaOperacaoAcao(AcaoTransacao t)
        {
            Transacao = t;
            DataOrdem = t.Data;
            IdOrdem = t.Id;
            Data = t.Data.ToString("dd/MM/yyyy");
            Operacao = t.Tipo == "C" ? "Compra" : "Venda";
            Tom = t.Tipo == "C" ? "destaque" : "aviso";
            Ticker = t.Ticker;
            Quantidade = CriptoViewModel.FormatarQuantidade(t.Quantidade);
            Preco = Dinheiro.Formatar(t.Preco);
            Total = Dinheiro.Formatar(t.Total);
        }

        public LinhaOperacaoAcao(AcaoProvento p)
        {
            Provento = p;
            DataOrdem = p.Data;
            IdOrdem = p.Id;
            Data = p.Data.ToString("dd/MM/yyyy");
            Operacao = "Provento";
            Tom = "pos";
            Ticker = p.Ticker;
            Quantidade = "—";
            Preco = "—";
            Total = Dinheiro.Formatar(p.Valor);
        }

        public AcaoTransacao Transacao { get; }
        public AcaoProvento Provento { get; }
        public DateTime DataOrdem { get; }
        public int IdOrdem { get; }
        public string Data { get; }
        public string Operacao { get; }
        public string Tom { get; }
        public string Ticker { get; }
        public string Quantidade { get; }
        public string Preco { get; }
        public string Total { get; }
    }

    public class LinhaDistribuicao
    {
        public string Nome { get; set; }
        public string Valor { get; set; }
        public string Percentual { get; set; }
        public double Largura { get; set; }
        public string Cor { get; set; }
    }
}
