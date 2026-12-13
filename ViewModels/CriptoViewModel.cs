using System.Collections.ObjectModel;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;
using ControleFinanceiro.Repositorios;
using ControleFinanceiro.Servicos;

namespace ControleFinanceiro.ViewModels
{
    /// <summary>
    /// Moedas digitais: registra compras e vendas, calcula a posição pelo custo médio
    /// e mostra lucro/prejuízo usando a cotação em reais do CoinGecko.
    /// </summary>
    public class CriptoViewModel : PaginaBase
    {
        private DateTime _ultimaBusca = DateTime.MinValue;

        public CriptoViewModel(MainViewModel principal) : base(principal)
        {
            TiposOperacao = new List<Opcao> { new Opcao("C", "Compra"), new Opcao("V", "Venda") };
            _tipo = TiposOperacao[0];

            AtualizarCotacoesCommand = new AsyncCommand(() => AtualizarCotacoesAsync(true));
            SalvarCommand = new RelayCommand(Salvar);
            NovoCommand = new RelayCommand(Novo);
            ExcluirCommand = new RelayCommand(Excluir, () => EditandoId > 0);
            AdicionarMoedaCommand = new RelayCommand(AdicionarMoeda);
            AlternarNovaMoedaCommand = new RelayCommand(() => MostrarNovaMoeda = !MostrarNovaMoeda);
            Novo();
        }

        public override string Titulo => "Moedas digitais";
        public override string Subtitulo => "Sua carteira de criptomoedas, com preço médio e lucro ou prejuízo";
        public override bool UsaMes => false;

        // ================================================================ resumo
        public string ValorAtual { get; private set; }
        public string TotalInvestido { get; private set; }
        public string Resultado { get; private set; }
        public string ResultadoPct { get; private set; }
        public string ResultadoTom { get; private set; }
        public string LucroRealizado { get; private set; }
        public string LucroRealizadoTom { get; private set; }

        private string _statusCotacao;
        public string StatusCotacao { get => _statusCotacao; private set => Set(ref _statusCotacao, value); }

        // ================================================================ listas
        public List<LinhaPosicao> Posicoes { get; private set; } = new List<LinhaPosicao>();
        public bool SemPosicoes => Posicoes.Count == 0;
        public ObservableCollection<LinhaTransacaoCripto> Transacoes { get; } = new ObservableCollection<LinhaTransacaoCripto>();
        public bool SemTransacoes => Transacoes.Count == 0;
        public List<CriptoAtivo> Ativos { get; private set; } = new List<CriptoAtivo>();

        private LinhaTransacaoCripto _selecionada;
        public LinhaTransacaoCripto Selecionada
        {
            get => _selecionada;
            set
            {
                if (!Set(ref _selecionada, value) || value == null) return;
                Editar(value.Modelo);
            }
        }

        // ================================================================ formulário
        public List<Opcao> TiposOperacao { get; }

        private int _editandoId;
        public int EditandoId
        {
            get => _editandoId;
            private set { Set(ref _editandoId, value); OnPropertyChanged(nameof(TituloForm)); OnPropertyChanged(nameof(Editando)); }
        }
        public bool Editando => EditandoId > 0;
        public string TituloForm => EditandoId > 0 ? "Editar operação" : "Registrar compra ou venda";

        private CriptoAtivo _ativo;
        public CriptoAtivo Ativo
        {
            get => _ativo;
            set
            {
                if (!Set(ref _ativo, value)) return;
                if (EditandoId == 0 && value?.Cotacao != null && string.IsNullOrEmpty(Preco))
                    Preco = Dinheiro.Numero(value.Cotacao.Value, value.Cotacao.Value < 1 ? 6 : 2);
                OnPropertyChanged(nameof(RotuloQuantidade));
            }
        }
        public string RotuloQuantidade => $"Quantidade ({Ativo?.Simbolo ?? "moedas"})";

        private Opcao _tipo;
        public Opcao Tipo { get => _tipo; set { if (Set(ref _tipo, value)) CalcularTotal(); } }

        private DateTime? _data = DateTime.Today;
        public DateTime? Data { get => _data; set => Set(ref _data, value); }

        private string _quantidade;
        public string Quantidade { get => _quantidade; set { if (Set(ref _quantidade, value)) CalcularTotal(); } }

        private string _preco;
        public string Preco { get => _preco; set { if (Set(ref _preco, value)) CalcularTotal(); } }

        private string _taxa;
        public string Taxa { get => _taxa; set { if (Set(ref _taxa, value)) CalcularTotal(); } }

        private string _obs;
        public string Obs { get => _obs; set => Set(ref _obs, value); }

        public string TotalOperacao { get; private set; } = "R$ 0,00";

        // ---- nova moeda
        private bool _mostrarNovaMoeda;
        public bool MostrarNovaMoeda { get => _mostrarNovaMoeda; set => Set(ref _mostrarNovaMoeda, value); }

        private string _novoSimbolo;
        public string NovoSimbolo { get => _novoSimbolo; set => Set(ref _novoSimbolo, value); }

        private string _novoNome;
        public string NovoNome { get => _novoNome; set => Set(ref _novoNome, value); }

        private string _novoId;
        public string NovoId { get => _novoId; set => Set(ref _novoId, value); }

        public AsyncCommand AtualizarCotacoesCommand { get; }
        public RelayCommand SalvarCommand { get; }
        public RelayCommand NovoCommand { get; }
        public RelayCommand ExcluirCommand { get; }
        public RelayCommand AdicionarMoedaCommand { get; }
        public RelayCommand AlternarNovaMoedaCommand { get; }

        // ================================================================ carga

        public override void Carregar()
        {
            CarregarDados();
            // Busca cotações novas ao abrir a tela (no máximo a cada 5 minutos)
            if (DateTime.Now - _ultimaBusca > TimeSpan.FromMinutes(5))
                AtualizarCotacoesCommand.Execute(null);
        }

        private void CarregarDados()
        {
            int? ativoSel = Ativo?.Id;
            Ativos = CriptoRepo.Ativos();
            OnPropertyChanged(nameof(Ativos));
            _ativo = Ativos.FirstOrDefault(a => a.Id == ativoSel) ?? Ativos.FirstOrDefault();
            OnPropertyChanged(nameof(Ativo));
            OnPropertyChanged(nameof(RotuloQuantidade));

            var transacoes = CriptoRepo.Transacoes();
            Transacoes.Clear();
            foreach (var t in transacoes) Transacoes.Add(new LinhaTransacaoCripto(t));

            var posicoes = Calculos.Posicoes(Ativos, transacoes);
            decimal valorTotal = 0m, custoTotal = 0m, realizado = 0m;
            var linhas = new List<LinhaPosicao>();
            foreach (var p in posicoes.Values)
            {
                realizado += p.LucroRealizado;
                if (p.Quantidade <= 0) continue;
                decimal? cot = p.Ativo.Cotacao;
                decimal valor = cot.HasValue ? p.Quantidade * cot.Value : p.Custo;
                decimal resultado = valor - p.Custo;
                valorTotal += valor;
                custoTotal += p.Custo;
                linhas.Add(new LinhaPosicao
                {
                    Simbolo = p.Ativo.Simbolo,
                    Nome = p.Ativo.Nome,
                    Quantidade = FormatarQuantidade(p.Quantidade),
                    PrecoMedio = FormatarPreco(p.PrecoMedio),
                    Cotacao = cot.HasValue ? FormatarPreco(cot.Value) : "sem cotação",
                    Valor = Dinheiro.Formatar(valor),
                    ValorNum = valor,
                    Resultado = Dinheiro.ComSinal(resultado),
                    ResultadoPct = p.Custo > 0 ? (resultado >= 0 ? "+" : "−") + Dinheiro.Percentual(Math.Abs(resultado / p.Custo)) : "",
                    Tom = resultado > 0 ? "pos" : (resultado < 0 ? "neg" : null)
                });
            }
            Posicoes = linhas.OrderByDescending(l => l.ValorNum).ToList();

            decimal resultadoTotal = valorTotal - custoTotal;
            ValorAtual = Dinheiro.Formatar(valorTotal);
            TotalInvestido = Dinheiro.Formatar(custoTotal);
            Resultado = Dinheiro.ComSinal(resultadoTotal);
            ResultadoPct = custoTotal > 0 ? (resultadoTotal >= 0 ? "+" : "−") + Dinheiro.Percentual(Math.Abs(resultadoTotal / custoTotal)) + " sobre o investido" : "";
            ResultadoTom = resultadoTotal > 0 ? "pos" : (resultadoTotal < 0 ? "neg" : null);
            LucroRealizado = Dinheiro.ComSinal(realizado);
            LucroRealizadoTom = realizado > 0 ? "pos" : (realizado < 0 ? "neg" : null);

            var ultima = Ativos.Where(a => a.CotacaoEm.HasValue).Select(a => a.CotacaoEm.Value).DefaultIfEmpty().Max();
            if (string.IsNullOrEmpty(StatusCotacao) || !StatusCotacao.StartsWith("Buscando"))
                StatusCotacao = ultima == default ? "Cotações ainda não carregadas" : $"Cotações de {ultima:dd/MM/yyyy HH:mm}";

            foreach (var n in new[] { nameof(Posicoes), nameof(SemPosicoes), nameof(SemTransacoes), nameof(ValorAtual), nameof(TotalInvestido),
                                      nameof(Resultado), nameof(ResultadoPct), nameof(ResultadoTom), nameof(LucroRealizado), nameof(LucroRealizadoTom) })
                OnPropertyChanged(n);
        }

        private async Task AtualizarCotacoesAsync(bool avisar)
        {
            _ultimaBusca = DateTime.Now;
            StatusCotacao = "Buscando cotações…";
            var ativos = CriptoRepo.Ativos();
            var precos = await CotacaoServico.CriptoAsync(ativos.Select(a => a.CoingeckoId));
            DateTime agora = DateTime.Now;
            foreach (var a in ativos)
                if (precos.TryGetValue(a.CoingeckoId, out decimal preco))
                    CriptoRepo.GravarCotacao(a.Id, preco, agora);

            if (precos.Count > 0)
            {
                StatusCotacao = $"Cotações de {agora:dd/MM/yyyy HH:mm} (CoinGecko)";
            }
            else
            {
                StatusCotacao = "Não foi possível atualizar agora (sem internet ou limite de consultas). Mostrando a última cotação salva.";
                _ultimaBusca = DateTime.MinValue;
            }
            CarregarDados();
            if (avisar && precos.Count > 0) Mensagens.Aviso("Cotações atualizadas");
        }

        private void CalcularTotal()
        {
            decimal q = Dinheiro.LerOuZero(Quantidade), p = Dinheiro.LerOuZero(Preco), t = Dinheiro.LerOuZero(Taxa);
            bool venda = Tipo?.Valor == "V";
            TotalOperacao = Dinheiro.Formatar(venda ? q * p - t : q * p + t);
            OnPropertyChanged(nameof(TotalOperacao));
        }

        public static string FormatarQuantidade(decimal q) => q.ToString(q >= 1000 ? "#,##0.##" : "#,##0.########", Dinheiro.PtBr);

        public static string FormatarPreco(decimal p) =>
            p >= 1 ? Dinheiro.Formatar(p) : "R$ " + p.ToString("0.000000", Dinheiro.PtBr);

        // ================================================================ ações

        private void Novo()
        {
            _selecionada = null;
            OnPropertyChanged(nameof(Selecionada));
            EditandoId = 0;
            Tipo = TiposOperacao[0];
            Data = DateTime.Today;
            Quantidade = "";
            Preco = Ativo?.Cotacao != null ? Dinheiro.Numero(Ativo.Cotacao.Value, Ativo.Cotacao.Value < 1 ? 6 : 2) : "";
            Taxa = "0,00";
            Obs = "";
        }

        private void Editar(CriptoTransacao t)
        {
            EditandoId = t.Id;
            Ativo = Ativos.FirstOrDefault(a => a.Id == t.AtivoId);
            Tipo = TiposOperacao.First(o => o.Valor == t.Tipo);
            Data = t.Data;
            Quantidade = FormatarQuantidade(t.Quantidade);
            Preco = Dinheiro.Numero(t.PrecoUnitario, t.PrecoUnitario < 1 ? 6 : 2);
            Taxa = Dinheiro.Numero(t.Taxa, 2);
            Obs = t.Obs;
        }

        private void Salvar()
        {
            if (Ativo == null) { Mensagens.Atencao("Escolha a moeda."); return; }
            if (!Dinheiro.TentarLer(Quantidade, out decimal qtd) || qtd <= 0) { Mensagens.Atencao("Informe a quantidade, por exemplo 0,0025."); return; }
            if (!Dinheiro.TentarLer(Preco, out decimal preco) || preco <= 0) { Mensagens.Atencao("Informe o preço por unidade em reais."); return; }
            decimal taxa = Dinheiro.LerOuZero(Taxa);

            if (Tipo.Valor == "V")
            {
                var posicoes = Calculos.Posicoes(Ativos, CriptoRepo.Transacoes().Where(x => x.Id != EditandoId));
                decimal disponivel = posicoes.TryGetValue(Ativo.Id, out var pos) ? pos.Quantidade : 0m;
                if (qtd > disponivel &&
                    !Mensagens.Confirmar($"Você tem {FormatarQuantidade(disponivel)} {Ativo.Simbolo} registrados e está vendendo {FormatarQuantidade(qtd)}. Salvar mesmo assim?", "Venda maior que o saldo", "Salvar assim mesmo"))
                    return;
            }

            CriptoRepo.SalvarTransacao(new CriptoTransacao
            {
                Id = EditandoId,
                AtivoId = Ativo.Id,
                Tipo = Tipo.Valor,
                Data = Data ?? DateTime.Today,
                Quantidade = qtd,
                PrecoUnitario = preco,
                Taxa = taxa,
                Obs = string.IsNullOrWhiteSpace(Obs) ? null : Obs.Trim()
            });
            Mensagens.Aviso(EditandoId == 0 ? "Operação registrada" : "Alterações salvas");
            Novo();
            CarregarDados();
        }

        private void Excluir()
        {
            if (EditandoId == 0 || !Mensagens.ConfirmarExclusao("Esta operação será apagada do histórico.", "Excluir operação")) return;
            CriptoRepo.ExcluirTransacao(EditandoId);
            Mensagens.Aviso("Operação excluída");
            Novo();
            CarregarDados();
        }

        private void AdicionarMoeda()
        {
            CriptoRepo.AdicionarAtivo(new CriptoAtivo { Simbolo = NovoSimbolo, Nome = NovoNome, CoingeckoId = NovoId });
            Mensagens.Aviso("Moeda adicionada");
            NovoSimbolo = NovoNome = NovoId = "";
            MostrarNovaMoeda = false;
            CarregarDados();
            AtualizarCotacoesCommand.Execute(null);
        }
    }

    public class LinhaPosicao
    {
        public string Simbolo { get; set; }
        public string Nome { get; set; }
        public string Quantidade { get; set; }
        public string PrecoMedio { get; set; }
        public string Cotacao { get; set; }
        public string Valor { get; set; }
        public decimal ValorNum { get; set; }
        public string Resultado { get; set; }
        public string ResultadoPct { get; set; }
        public string Tom { get; set; }
    }

    public class LinhaTransacaoCripto
    {
        public LinhaTransacaoCripto(CriptoTransacao t)
        {
            Modelo = t;
            Data = t.Data.ToString("dd/MM/yyyy");
            Operacao = t.Tipo == "C" ? "Compra" : "Venda";
            TomOperacao = t.Tipo == "C" ? "destaque" : "aviso";
            Moeda = t.AtivoSimbolo;
            Quantidade = CriptoViewModel.FormatarQuantidade(t.Quantidade);
            Preco = CriptoViewModel.FormatarPreco(t.PrecoUnitario);
            decimal total = t.Tipo == "C" ? t.Quantidade * t.PrecoUnitario + t.Taxa : t.Quantidade * t.PrecoUnitario - t.Taxa;
            Total = Dinheiro.Formatar(total);
        }

        public CriptoTransacao Modelo { get; }
        public string Data { get; }
        public string Operacao { get; }
        public string TomOperacao { get; }
        public string Moeda { get; }
        public string Quantidade { get; }
        public string Preco { get; }
        public string Total { get; }
    }
}
