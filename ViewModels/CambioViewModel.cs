using System.Collections.ObjectModel;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;
using ControleFinanceiro.Repositorios;
using ControleFinanceiro.Servicos;

namespace ControleFinanceiro.ViewModels
{
    public class CambioViewModel : PaginaBase
    {
        private decimal _total;
        private decimal _valorMoedaNum;

        public CambioViewModel(MainViewModel principal) : base(principal)
        {
            Moedas = new List<Opcao>
            {
                new Opcao("USD", "Dólar americano (USD)"),
                new Opcao("EUR", "Euro (EUR)"),
                new Opcao("GBP", "Libra esterlina (GBP)"),
                new Opcao("ARS", "Peso argentino (ARS)"),
                new Opcao("CAD", "Dólar canadense (CAD)"),
                new Opcao("CHF", "Franco suíço (CHF)"),
                new Opcao("JPY", "Iene japonês (JPY)")
            };
            Operacoes = new List<Opcao> { new Opcao("Compra", "Compra"), new Opcao("Venda", "Venda") };
            _moeda = Moedas[0];
            _operacao = Operacoes[0];

            AtualizarCotacaoCommand = new AsyncCommand(AtualizarCotacaoAsync);
            SalvarCommand = new RelayCommand(Salvar);
            ExcluirCommand = new RelayCommand(p => { if (p is LinhaSimulacao s) Excluir(s); });
        }

        public override string Titulo => "Câmbio";
        public override string Subtitulo => "Simule compra e venda de moeda estrangeira com IOF e taxas";
        public override bool UsaMes => false;

        public List<Opcao> Moedas { get; }
        public List<Opcao> Operacoes { get; }

        private Opcao _moeda;
        public Opcao Moeda
        {
            get => _moeda;
            set
            {
                if (!Set(ref _moeda, value)) return;
                Cotacao = "";
                AtualizarCotacaoCommand.Execute(null);
            }
        }

        private Opcao _operacao;
        public Opcao Operacao { get => _operacao; set { if (Set(ref _operacao, value)) Calcular(); } }

        private string _cotacao = "";
        public string Cotacao { get => _cotacao; set { if (Set(ref _cotacao, value)) Calcular(); } }

        private string _iof = "";
        public string Iof { get => _iof; set { if (Set(ref _iof, value)) Calcular(); } }

        private string _valorMoeda = "";
        public string ValorMoeda { get => _valorMoeda; set { if (Set(ref _valorMoeda, value)) Calcular(); } }

        private string _taxas = "0,00";
        public string Taxas { get => _taxas; set { if (Set(ref _taxas, value)) Calcular(); } }

        public string Convertido { get; private set; } = "R$ 0,00";
        public string IofValor { get; private set; } = "R$ 0,00";
        public string TaxasValor { get; private set; } = "R$ 0,00";
        public string Total { get; private set; } = "R$ 0,00";
        public string RotuloTotal { get; private set; } = "Total a pagar em reais";
        public string CustoEfetivo { get; private set; }

        private string _statusCotacao;
        public string StatusCotacao { get => _statusCotacao; private set => Set(ref _statusCotacao, value); }

        public ObservableCollection<LinhaSimulacao> Historico { get; } = new ObservableCollection<LinhaSimulacao>();
        public bool SemHistorico => Historico.Count == 0;

        public AsyncCommand AtualizarCotacaoCommand { get; }
        public RelayCommand SalvarCommand { get; }
        public RelayCommand ExcluirCommand { get; }

        public override void Carregar()
        {
            if (string.IsNullOrEmpty(Iof))
                Iof = Dinheiro.Numero(ConfigRepo.LerDecimal("iof_pct", 3.5m), 2);
            CarregarHistorico();
            if (string.IsNullOrEmpty(Cotacao))
                AtualizarCotacaoCommand.Execute(null);
        }

        private void CarregarHistorico()
        {
            Historico.Clear();
            foreach (var s in CambioRepo.Ultimas()) Historico.Add(new LinhaSimulacao(s));
            OnPropertyChanged(nameof(SemHistorico));
        }

        private async Task AtualizarCotacaoAsync()
        {
            StatusCotacao = "Buscando cotação…";
            decimal? v = await CotacaoServico.MoedaAsync(Moeda.Valor);
            if (v.HasValue)
            {
                Cotacao = Dinheiro.Numero(v.Value, 4);
                StatusCotacao = $"Cotação de compra atualizada às {DateTime.Now:HH:mm}";
            }
            else
            {
                StatusCotacao = "Sem conexão com a internet — digite a cotação manualmente.";
            }
        }

        private void Calcular()
        {
            decimal cot = Dinheiro.LerOuZero(Cotacao);
            decimal iofPct = Dinheiro.LerOuZero(Iof);
            _valorMoedaNum = Dinheiro.LerOuZero(ValorMoeda);
            decimal taxas = Dinheiro.LerOuZero(Taxas);

            decimal convertido = Math.Round(_valorMoedaNum * cot, 2, MidpointRounding.AwayFromZero);
            decimal iof = Math.Round(convertido * iofPct / 100m, 2, MidpointRounding.AwayFromZero);
            bool compra = Operacao?.Valor != "Venda";
            _total = compra ? convertido + iof + taxas : convertido - iof - taxas;

            Convertido = Dinheiro.Formatar(convertido);
            IofValor = Dinheiro.Formatar(iof);
            TaxasValor = Dinheiro.Formatar(taxas);
            Total = Dinheiro.Formatar(_total);
            RotuloTotal = compra ? "Total a pagar em reais" : "Total a receber em reais";
            CustoEfetivo = _valorMoedaNum > 0
                ? $"{(compra ? "Custo" : "Valor")} efetivo: {Dinheiro.Formatar(_total / _valorMoedaNum)} por {Moeda?.Valor}"
                : null;

            foreach (var p in new[] { nameof(Convertido), nameof(IofValor), nameof(TaxasValor), nameof(Total), nameof(RotuloTotal), nameof(CustoEfetivo) })
                OnPropertyChanged(p);
        }

        private void Salvar()
        {
            if (_valorMoedaNum <= 0 || Dinheiro.LerOuZero(Cotacao) <= 0)
            {
                Mensagens.Atencao("Informe a cotação e o valor na moeda.");
                return;
            }
            CambioRepo.Salvar(new CambioSimulacao
            {
                Data = DateTime.Today,
                Moeda = Moeda.Valor,
                Operacao = Operacao.Valor,
                Cotacao = Dinheiro.LerOuZero(Cotacao),
                Iof = Dinheiro.LerOuZero(Iof),
                ValorMoeda = _valorMoedaNum,
                Taxas = Dinheiro.LerOuZero(Taxas),
                Total = _total
            });
            Mensagens.Aviso("Simulação salva");
            CarregarHistorico();
        }

        private void Excluir(LinhaSimulacao s)
        {
            CambioRepo.Excluir(s.Id);
            CarregarHistorico();
        }
    }

    public class LinhaSimulacao
    {
        public LinhaSimulacao(CambioSimulacao s)
        {
            Id = s.Id;
            Titulo = $"{s.Operacao} {Dinheiro.Numero(s.ValorMoeda, 2)} {s.Moeda}";
            Detalhe = $"{s.Data:dd/MM/yyyy} · cotação {Dinheiro.Numero(s.Cotacao, 4)} · IOF {Dinheiro.Numero(s.Iof, 2)}%";
            Total = Dinheiro.Formatar(s.Total);
        }

        public int Id { get; }
        public string Titulo { get; }
        public string Detalhe { get; }
        public string Total { get; }
    }
}
