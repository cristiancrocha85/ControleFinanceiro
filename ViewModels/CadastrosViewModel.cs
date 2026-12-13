using System.Collections.ObjectModel;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;
using ControleFinanceiro.Repositorios;

namespace ControleFinanceiro.ViewModels
{
    public class CadastrosViewModel : PaginaBase
    {
        public static readonly string[] Paleta =
            { "#6E9BFF", "#3DCB8E", "#F5B33F", "#FF7A66", "#B78CFF", "#4FC6D8", "#E86FB0", "#8A93A3" };

        public CadastrosViewModel(MainViewModel principal) : base(principal)
        {
            TiposConta = new List<string> { "Conta corrente", "Poupança", "Dinheiro", "Investimento", "Cartão de crédito" };
            TiposCategoria = new List<Opcao> { new Opcao("D", "Despesas"), new Opcao("R", "Receitas") };
            _tipoCategoria = TiposCategoria[0];
            Cores = Paleta.ToList();

            NovaContaCommand = new RelayCommand(NovaConta);
            SalvarContaCommand = new RelayCommand(SalvarConta);
            ExcluirContaCommand = new RelayCommand(ExcluirConta, () => ContaId > 0);
            NovaCategoriaCommand = new RelayCommand(NovaCategoria);
            SalvarCategoriaCommand = new RelayCommand(SalvarCategoria);
            ExcluirCategoriaCommand = new RelayCommand(ExcluirCategoria, () => CategoriaId > 0);
            EscolherCorCommand = new RelayCommand(p => { if (p is string cor) CorCategoria = cor; });

            NovaConta();
            NovaCategoria();
        }

        public override string Titulo => "Cadastros";
        public override string Subtitulo => "Contas bancárias, categorias e subcategorias";
        public override bool UsaMes => false;

        // ================================================================ contas bancárias
        public ObservableCollection<LinhaContaBancaria> Contas { get; } = new ObservableCollection<LinhaContaBancaria>();
        public List<string> TiposConta { get; }

        private LinhaContaBancaria _contaSelecionada;
        public LinhaContaBancaria ContaSelecionada
        {
            get => _contaSelecionada;
            set
            {
                if (!Set(ref _contaSelecionada, value) || value == null) return;
                var c = value.Modelo;
                ContaId = c.Id;
                ContaNome = c.Nome;
                ContaTipo = c.Tipo;
                ContaSaldoInicial = Dinheiro.Numero(c.SaldoInicial, 2);
                ContaAtiva = c.Ativa;
            }
        }

        private int _contaId;
        public int ContaId
        {
            get => _contaId;
            private set { Set(ref _contaId, value); OnPropertyChanged(nameof(TituloFormConta)); OnPropertyChanged(nameof(EditandoConta)); }
        }
        public bool EditandoConta => ContaId > 0;
        public string TituloFormConta => ContaId > 0 ? "Editar conta" : "Nova conta";

        private string _contaNome;
        public string ContaNome { get => _contaNome; set => Set(ref _contaNome, value); }

        private string _contaTipo;
        public string ContaTipo { get => _contaTipo; set => Set(ref _contaTipo, value); }

        private string _contaSaldoInicial;
        public string ContaSaldoInicial { get => _contaSaldoInicial; set => Set(ref _contaSaldoInicial, value); }

        private bool _contaAtiva = true;
        public bool ContaAtiva { get => _contaAtiva; set => Set(ref _contaAtiva, value); }

        // ================================================================ categorias
        public List<Opcao> TiposCategoria { get; }

        private Opcao _tipoCategoria;
        public Opcao TipoCategoria
        {
            get => _tipoCategoria;
            set
            {
                if (!Set(ref _tipoCategoria, value)) return;
                NovaCategoria();
                CarregarCategorias();
            }
        }

        public ObservableCollection<ItemCategoria> Categorias { get; } = new ObservableCollection<ItemCategoria>();
        public List<string> Cores { get; }

        private int _categoriaId;
        public int CategoriaId
        {
            get => _categoriaId;
            private set { Set(ref _categoriaId, value); OnPropertyChanged(nameof(TituloFormCategoria)); OnPropertyChanged(nameof(EditandoCategoria)); }
        }
        public bool EditandoCategoria => CategoriaId > 0;
        public string TituloFormCategoria => CategoriaId > 0 ? "Editar categoria" : "Nova categoria";

        private string _categoriaNome;
        public string CategoriaNome { get => _categoriaNome; set => Set(ref _categoriaNome, value); }

        private string _corCategoria = Paleta[0];
        public string CorCategoria { get => _corCategoria; set => Set(ref _corCategoria, value); }

        private decimal? _limiteCategoriaEditando;

        public RelayCommand NovaContaCommand { get; }
        public RelayCommand SalvarContaCommand { get; }
        public RelayCommand ExcluirContaCommand { get; }
        public RelayCommand NovaCategoriaCommand { get; }
        public RelayCommand SalvarCategoriaCommand { get; }
        public RelayCommand ExcluirCategoriaCommand { get; }
        public RelayCommand EscolherCorCommand { get; }

        // ================================================================ carga

        public override void Carregar()
        {
            CarregarContas();
            CarregarCategorias();
        }

        private void CarregarContas()
        {
            var saldos = ContaBancariaRepo.Saldos();
            Contas.Clear();
            foreach (var c in ContaBancariaRepo.Listar(incluirArquivadas: true))
                Contas.Add(new LinhaContaBancaria(c, saldos.TryGetValue(c.Id, out var s) ? s : c.SaldoInicial));
            OnPropertyChanged(nameof(SemContas));
        }

        public bool SemContas => Contas.Count == 0;

        private void CarregarCategorias()
        {
            Categorias.Clear();
            foreach (var c in CategoriaRepo.Listar(TipoCategoria.Valor))
                Categorias.Add(new ItemCategoria(c, this));
        }

        // ================================================================ ações: contas

        private void NovaConta()
        {
            _contaSelecionada = null;
            OnPropertyChanged(nameof(ContaSelecionada));
            ContaId = 0;
            ContaNome = "";
            ContaTipo = TiposConta[0];
            ContaSaldoInicial = "0,00";
            ContaAtiva = true;
        }

        private void SalvarConta()
        {
            decimal saldo = 0m;
            if (!string.IsNullOrWhiteSpace(ContaSaldoInicial) && !Dinheiro.TentarLer(ContaSaldoInicial, out saldo))
            {
                Mensagens.Atencao("Saldo inicial inválido. Use, por exemplo, 1.500,00 (ou -200,00 se estiver negativo).");
                return;
            }
            ContaBancariaRepo.Salvar(new ContaBancaria
            {
                Id = ContaId,
                Nome = ContaNome,
                Tipo = ContaTipo,
                SaldoInicial = saldo,
                Ativa = ContaAtiva
            });
            Mensagens.Aviso(ContaId == 0 ? "Conta criada" : "Conta atualizada");
            NovaConta();
            CarregarContas();
        }

        private void ExcluirConta()
        {
            if (ContaId == 0) return;
            if (ContaBancariaRepo.EmUso(ContaId))
            {
                if (Mensagens.Confirmar("Esta conta já tem movimentações e não pode ser excluída.\n\nVocê pode arquivá-la: ela some das listas, mas o histórico continua.", "Conta com movimentações", "Arquivar"))
                {
                    ContaAtiva = false;
                    SalvarConta();
                }
                return;
            }
            if (!Mensagens.ConfirmarExclusao($"A conta \"{ContaNome}\" será apagada.", "Excluir conta")) return;
            ContaBancariaRepo.Excluir(ContaId);
            Mensagens.Aviso("Conta excluída");
            NovaConta();
            CarregarContas();
        }

        // ================================================================ ações: categorias

        public void EditarCategoria(Categoria c)
        {
            CategoriaId = c.Id;
            CategoriaNome = c.Nome;
            CorCategoria = c.Cor;
            _limiteCategoriaEditando = c.LimiteMensal;
        }

        private void NovaCategoria()
        {
            CategoriaId = 0;
            CategoriaNome = "";
            CorCategoria = Paleta[Categorias.Count % Paleta.Length];
            _limiteCategoriaEditando = null;
        }

        private void SalvarCategoria()
        {
            CategoriaRepo.Salvar(new Categoria
            {
                Id = CategoriaId,
                Nome = CategoriaNome,
                Tipo = TipoCategoria.Valor,
                Cor = CorCategoria,
                LimiteMensal = _limiteCategoriaEditando
            });
            Mensagens.Aviso(CategoriaId == 0 ? "Categoria criada" : "Categoria atualizada");
            NovaCategoria();
            CarregarCategorias();
        }

        private void ExcluirCategoria()
        {
            if (CategoriaId == 0) return;
            if (CategoriaRepo.CategoriaEmUso(CategoriaId))
            {
                Mensagens.Atencao("Esta categoria já foi usada em lançamentos ou contas e não pode ser excluída. Você pode renomeá-la.", "Categoria em uso");
                return;
            }
            if (!Mensagens.ConfirmarExclusao($"A categoria \"{CategoriaNome}\" e suas subcategorias serão apagadas.", "Excluir categoria")) return;
            CategoriaRepo.ExcluirCategoria(CategoriaId);
            Mensagens.Aviso("Categoria excluída");
            NovaCategoria();
            CarregarCategorias();
        }

        public void AdicionarSubcategoria(ItemCategoria item)
        {
            if (string.IsNullOrWhiteSpace(item.NovaSub)) return;
            CategoriaRepo.SalvarSubcategoria(new Subcategoria { CategoriaId = item.Modelo.Id, Nome = item.NovaSub });
            Mensagens.Aviso("Subcategoria adicionada");
            CarregarCategorias();
        }

        public void ExcluirSubcategoria(Subcategoria s)
        {
            if (CategoriaRepo.SubcategoriaEmUso(s.Id))
            {
                Mensagens.Atencao($"\"{s.Nome}\" já foi usada em lançamentos ou contas e não pode ser excluída.", "Subcategoria em uso");
                return;
            }
            if (!Mensagens.ConfirmarExclusao($"A subcategoria \"{s.Nome}\" será apagada.", "Excluir subcategoria")) return;
            CategoriaRepo.ExcluirSubcategoria(s.Id);
            CarregarCategorias();
        }
    }

    public class LinhaContaBancaria
    {
        public LinhaContaBancaria(ContaBancaria c, decimal saldoAtual)
        {
            Modelo = c;
            Sigla = c.Sigla;
            Nome = c.Nome;
            Detalhe = $"{c.Tipo} · saldo atual {Dinheiro.Formatar(saldoAtual)}";
            Status = c.Ativa ? "Ativa" : "Arquivada";
            Tom = c.Ativa ? "pos" : null;
            TomNome = c.Ativa ? null : "suave";
        }

        public ContaBancaria Modelo { get; }
        public string Sigla { get; }
        public string Nome { get; }
        public string Detalhe { get; }
        public string Status { get; }
        public string Tom { get; }
        public string TomNome { get; }
    }

    /// <summary>Uma categoria com suas subcategorias e o campo para adicionar uma nova.</summary>
    public class ItemCategoria : ObservableObject
    {
        public ItemCategoria(Categoria c, CadastrosViewModel pai)
        {
            Modelo = c;
            Subcategorias = c.Subcategorias;
            EditarCommand = new RelayCommand(() => pai.EditarCategoria(c));
            AdicionarSubCommand = new RelayCommand(() => pai.AdicionarSubcategoria(this));
            ExcluirSubCommand = new RelayCommand(p => { if (p is Subcategoria s) pai.ExcluirSubcategoria(s); });
        }

        public Categoria Modelo { get; }
        public string Nome => Modelo.Nome;
        public string Cor => Modelo.Cor;
        public string Quantidade => Modelo.Subcategorias.Count == 1 ? "1 subcategoria" : $"{Modelo.Subcategorias.Count} subcategorias";
        public List<Subcategoria> Subcategorias { get; }

        private string _novaSub;
        public string NovaSub { get => _novaSub; set => Set(ref _novaSub, value); }

        public RelayCommand EditarCommand { get; }
        public RelayCommand AdicionarSubCommand { get; }
        public RelayCommand ExcluirSubCommand { get; }
    }
}
