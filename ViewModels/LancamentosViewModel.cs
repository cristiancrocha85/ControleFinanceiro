using System.Collections.ObjectModel;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;
using ControleFinanceiro.Repositorios;

namespace ControleFinanceiro.ViewModels
{
    public class LancamentosViewModel : PaginaBase
    {
        private List<Categoria> _todasCategorias = new List<Categoria>();
        private bool _carregando;

        public LancamentosViewModel(MainViewModel principal) : base(principal)
        {
            FiltrosTipo = new List<Opcao>
            {
                new Opcao("", "Todos"), new Opcao("R", "Receitas"), new Opcao("D", "Despesas"), new Opcao("T", "Transferências")
            };
            _filtroTipo = FiltrosTipo[0];

            TiposForm = new List<Opcao>
            {
                new Opcao("D", "Despesa"), new Opcao("R", "Receita"), new Opcao("T", "Transferência")
            };
            Repeticoes = new List<Opcao>
            {
                new Opcao("nao", "Não repetir"), new Opcao("mensal", "Repetir todo mês"), new Opcao("parcelado", "Parcelar")
            };

            SalvarCommand = new RelayCommand(Salvar);
            NovoCommand = new RelayCommand(Novo);
            ImportarCommand = new RelayCommand(() => Principal.IrPara("importar"));
            ImportarCelularCommand = new AsyncCommand(ImportarCelularAsync);
            ExcluirCommand = new RelayCommand(Excluir, () => EditandoId > 0);
            LimparFiltrosCommand = new RelayCommand(() =>
            {
                _busca = "";
                _filtroConta = null;
                _filtroCategoria = null;
                _filtroTipo = FiltrosTipo[0];
                OnPropertyChanged(nameof(Busca));
                OnPropertyChanged(nameof(FiltroConta));
                OnPropertyChanged(nameof(FiltroCategoria));
                OnPropertyChanged(nameof(FiltroTipo));
                CarregarLista();
            });

            Novo();
        }

        public override string Titulo => "Lançamentos";
        public override string Subtitulo => "Receitas, despesas e transferências entre contas";

        // ================================================================ filtros
        public List<Opcao> FiltrosTipo { get; }
        public List<ContaBancaria> ContasFiltro { get; private set; }
        public List<Categoria> CategoriasFiltro { get; private set; }

        private Opcao _filtroTipo;
        public Opcao FiltroTipo
        {
            get => _filtroTipo;
            set { if (Set(ref _filtroTipo, value) && !_carregando) CarregarLista(); }
        }

        private ContaBancaria _filtroConta;
        public ContaBancaria FiltroConta
        {
            get => _filtroConta;
            set { if (Set(ref _filtroConta, value) && !_carregando) CarregarLista(); }
        }

        private Categoria _filtroCategoria;
        public Categoria FiltroCategoria
        {
            get => _filtroCategoria;
            set { if (Set(ref _filtroCategoria, value) && !_carregando) CarregarLista(); }
        }

        private string _busca = "";
        public string Busca
        {
            get => _busca;
            set { if (Set(ref _busca, value) && !_carregando) CarregarLista(); }
        }

        // ================================================================ lista
        public ObservableCollection<LinhaLancamento> Itens { get; } = new ObservableCollection<LinhaLancamento>();
        public bool ListaVazia => Itens.Count == 0;
        public string TotalEntradas { get; private set; }
        public string TotalSaidas { get; private set; }
        public string Resultado { get; private set; }
        public string ResultadoTom { get; private set; }

        private LinhaLancamento _selecionado;
        public LinhaLancamento Selecionado
        {
            get => _selecionado;
            set
            {
                if (!Set(ref _selecionado, value) || value == null) return;
                Editar(value.Modelo);
            }
        }

        // ================================================================ formulário
        public List<Opcao> TiposForm { get; }
        public List<Opcao> Repeticoes { get; }
        public List<ContaBancaria> Contas { get; private set; } = new List<ContaBancaria>();

        private int _editandoId;
        public int EditandoId
        {
            get => _editandoId;
            private set
            {
                Set(ref _editandoId, value);
                OnPropertyChanged(nameof(TituloForm));
                OnPropertyChanged(nameof(Editando));
            }
        }
        public bool Editando => EditandoId > 0;
        public string TituloForm => EditandoId > 0 ? "Editar lançamento" : "Novo lançamento";
        private string _grupoEditando;

        private Opcao _tipoForm;
        public Opcao TipoForm
        {
            get => _tipoForm;
            set
            {
                if (value == null || !Set(ref _tipoForm, value)) return;
                OnPropertyChanged(nameof(EhTransferencia));
                OnPropertyChanged(nameof(NaoEhTransferencia));
                AtualizarCategoriasForm();
            }
        }
        public bool EhTransferencia => TipoForm?.Valor == TipoLancamento.Transferencia;
        public bool NaoEhTransferencia => !EhTransferencia;

        private string _valor;
        public string Valor { get => _valor; set => Set(ref _valor, value); }

        private string _descricao;
        public string Descricao { get => _descricao; set => Set(ref _descricao, value); }

        private DateTime? _data = DateTime.Today;
        public DateTime? Data { get => _data; set => Set(ref _data, value); }

        private ContaBancaria _conta;
        public ContaBancaria Conta { get => _conta; set => Set(ref _conta, value); }

        private ContaBancaria _contaDestino;
        public ContaBancaria ContaDestino { get => _contaDestino; set => Set(ref _contaDestino, value); }

        private List<Categoria> _categoriasForm = new List<Categoria>();
        public List<Categoria> CategoriasForm { get => _categoriasForm; private set => Set(ref _categoriasForm, value); }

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

        private Opcao _repeticao;
        public Opcao Repeticao
        {
            get => _repeticao;
            set
            {
                if (!Set(ref _repeticao, value)) return;
                OnPropertyChanged(nameof(MostrarQuantidade));
                OnPropertyChanged(nameof(RotuloQuantidade));
                if (value?.Valor == "mensal" && (string.IsNullOrEmpty(Quantidade) || Quantidade == "2")) Quantidade = "12";
                if (value?.Valor == "parcelado" && (string.IsNullOrEmpty(Quantidade) || Quantidade == "12")) Quantidade = "2";
            }
        }
        public bool MostrarQuantidade => Repeticao != null && Repeticao.Valor != "nao";
        public string RotuloQuantidade => Repeticao?.Valor == "parcelado" ? "Número de parcelas (valor total será dividido)" : "Quantos meses (incluindo este)";

        private string _quantidade = "12";
        public string Quantidade { get => _quantidade; set => Set(ref _quantidade, value); }

        public string[] Formas => FormaPagamento.Opcoes;

        private string _forma = FormaPagamento.Padrao;
        public string Forma { get => _forma; set => Set(ref _forma, value); }

        private bool _efetivado = true;
        public bool Efetivado { get => _efetivado; set => Set(ref _efetivado, value); }

        private string _obs;
        public string Obs { get => _obs; set => Set(ref _obs, value); }

        public RelayCommand SalvarCommand { get; }
        public RelayCommand NovoCommand { get; }
        public RelayCommand ImportarCommand { get; }
        public AsyncCommand ImportarCelularCommand { get; }
        public bool CelularConfigurado => Servicos.AppCelularServico.Ligado;

        private async Task ImportarCelularAsync()
        {
            int total = 0;
            var avisos = new List<string>();
            if (Servicos.AppCelularServico.Ligado)
            {
                try
                {
                    var r = await Servicos.AppCelularServico.SincronizarAsync();
                    total += r.Importados + r.Corrigidos;
                    avisos.AddRange(r.Avisos);
                }
                catch (Exception ex)
                {
                    avisos.Add("App do celular: " + ex.Message);
                }
            }
            Mensagens.Aviso(total == 0 ? "Nada novo do celular" : total == 1 ? "1 lançamento do celular importado" : $"{total} lançamentos do celular importados");
            if (avisos.Count > 0) Mensagens.Atencao(string.Join("\n", avisos), "Lançamentos pelo celular");
            Carregar();
        }
        public RelayCommand ExcluirCommand { get; }
        public RelayCommand LimparFiltrosCommand { get; }

        // ================================================================ carga

        /// <summary>Usado pelo relatório: abre a lista só com uma categoria (os outros filtros são limpos).</summary>
        public void PrepararFiltro(int? categoriaId)
        {
            _busca = "";
            _filtroConta = null;
            _filtroTipo = FiltrosTipo[0];
            _filtroCategoria = new Categoria { Id = categoriaId ?? 0 };
            OnPropertyChanged(nameof(Busca));
            OnPropertyChanged(nameof(FiltroTipo));
        }

        public override void Carregar()
        {
            OnPropertyChanged(nameof(CelularConfigurado));
            _carregando = true;
            try
            {
                int? contaSel = FiltroConta?.Id;
                int? catSel = FiltroCategoria?.Id;

                Contas = ContaBancariaRepo.Listar();
                _todasCategorias = CategoriaRepo.Listar();

                var todasContas = new List<ContaBancaria> { new ContaBancaria { Id = 0, Nome = "Todas as contas" } };
                todasContas.AddRange(ContaBancariaRepo.Listar(incluirArquivadas: true));
                ContasFiltro = todasContas;

                var todasCats = new List<Categoria> { new Categoria { Id = 0, Nome = "Todas as categorias" } };
                todasCats.AddRange(_todasCategorias);
                CategoriasFiltro = todasCats;

                _filtroConta = ContasFiltro.FirstOrDefault(c => c.Id == (contaSel ?? 0)) ?? ContasFiltro[0];
                _filtroCategoria = CategoriasFiltro.FirstOrDefault(c => c.Id == (catSel ?? 0)) ?? CategoriasFiltro[0];

                OnPropertyChanged(nameof(Contas));
                OnPropertyChanged(nameof(ContasFiltro));
                OnPropertyChanged(nameof(CategoriasFiltro));
                OnPropertyChanged(nameof(FiltroConta));
                OnPropertyChanged(nameof(FiltroCategoria));

                // mantém o formulário coerente com as listas recarregadas
                if (Conta == null || Contas.All(c => c.Id != Conta.Id)) Conta = Contas.FirstOrDefault();
                else Conta = Contas.First(c => c.Id == Conta.Id);
                AtualizarCategoriasForm();
            }
            finally
            {
                _carregando = false;
            }
            CarregarLista();
        }

        private void CarregarLista()
        {
            string tipo = string.IsNullOrEmpty(FiltroTipo?.Valor) ? null : FiltroTipo.Valor;
            int? conta = FiltroConta != null && FiltroConta.Id > 0 ? FiltroConta.Id : null;
            int? cat = FiltroCategoria != null && FiltroCategoria.Id > 0 ? FiltroCategoria.Id : null;

            var lista = LancamentoRepo.Listar(InicioMes, FimMes, tipo, conta, cat, Busca);
            Itens.Clear();
            foreach (var l in lista) Itens.Add(new LinhaLancamento(l));

            decimal entradas = lista.Where(l => l.Tipo == TipoLancamento.Receita).Sum(l => l.Valor);
            decimal saidas = lista.Where(l => l.Tipo == TipoLancamento.Despesa).Sum(l => l.Valor);
            TotalEntradas = Dinheiro.ComSinal(entradas);
            TotalSaidas = Dinheiro.ComSinal(-saidas);
            Resultado = Dinheiro.ComSinal(entradas - saidas);
            ResultadoTom = entradas - saidas < 0 ? "neg" : null;

            OnPropertyChanged(nameof(TotalEntradas));
            OnPropertyChanged(nameof(TotalSaidas));
            OnPropertyChanged(nameof(Resultado));
            OnPropertyChanged(nameof(ResultadoTom));
            OnPropertyChanged(nameof(ListaVazia));
        }

        private void AtualizarCategoriasForm()
        {
            int? atual = Categoria?.Id;
            int? subAtual = Subcategoria?.Id;
            string tipo = TipoForm?.Valor == TipoLancamento.Receita ? "R" : "D";
            CategoriasForm = _todasCategorias.Where(c => c.Tipo == tipo).ToList();
            Categoria = CategoriasForm.FirstOrDefault(c => c.Id == atual);
            if (Categoria != null && subAtual.HasValue)
                Subcategoria = Subcategorias.FirstOrDefault(s => s.Id == subAtual.Value);
        }

        // ================================================================ ações

        public void Novo()
        {
            Selecionado = null;
            OnPropertyChanged(nameof(Selecionado));
            EditandoId = 0;
            _grupoEditando = null;
            TipoForm = TiposForm[0];
            Valor = "";
            Descricao = "";
            Data = DateTime.Today >= InicioMes && DateTime.Today <= FimMes ? DateTime.Today : InicioMes;
            Categoria = null;
            ContaDestino = null;
            Repeticao = Repeticoes[0];
            Quantidade = "12";
            Efetivado = true;
            Forma = FormaPagamento.Padrao;
            Obs = "";
            if (Conta == null) Conta = Contas.FirstOrDefault();
        }

        private void Editar(Lancamento l)
        {
            EditandoId = l.Id;
            _grupoEditando = l.Grupo;
            TipoForm = TiposForm.First(t => t.Valor == l.Tipo);
            AtualizarCategoriasForm();
            Valor = Dinheiro.Numero(l.Valor, 2);
            Descricao = l.Descricao;
            Data = l.Data;
            Conta = Contas.FirstOrDefault(c => c.Id == l.ContaId);
            ContaDestino = Contas.FirstOrDefault(c => c.Id == l.ContaDestinoId);
            Categoria = CategoriasForm.FirstOrDefault(c => c.Id == l.CategoriaId);
            Subcategoria = Subcategorias.FirstOrDefault(s => s.Id == l.SubcategoriaId);
            Repeticao = Repeticoes[0];
            Efetivado = l.Efetivado;
            Forma = l.FormaPagamento;
            Obs = l.Obs;
        }

        private void Salvar()
        {
            if (Contas.Count == 0)
            {
                Mensagens.Atencao("Cadastre uma conta bancária (ou carteira) em Cadastros antes de lançar.", "Nenhuma conta cadastrada");
                return;
            }
            if (!Dinheiro.TentarLer(Valor, out decimal valor) || valor <= 0)
            {
                Mensagens.Atencao("Informe um valor válido, por exemplo 312,45.");
                return;
            }

            var l = new Lancamento
            {
                Id = EditandoId,
                Tipo = TipoForm.Valor,
                Valor = valor,
                Descricao = Descricao,
                Data = Data ?? DateTime.Today,
                ContaId = Conta?.Id ?? 0,
                ContaDestinoId = ContaDestino?.Id,
                CategoriaId = Categoria?.Id,
                SubcategoriaId = Subcategoria?.Id,
                Efetivado = Efetivado,
                FormaPagamento = Forma,
                Obs = string.IsNullOrWhiteSpace(Obs) ? null : Obs.Trim(),
                Grupo = _grupoEditando
            };

            if (EditandoId == 0 && Repeticao.Valor != "nao")
            {
                if (!int.TryParse(Quantidade, out int qtd) || qtd < 2 || qtd > 120)
                {
                    Mensagens.Atencao("Informe uma quantidade entre 2 e 120.");
                    return;
                }
                LancamentoRepo.InserirRepetindo(l, Repeticao.Valor == "parcelado", qtd);
                Mensagens.Aviso($"{qtd} lançamentos criados");
            }
            else
            {
                LancamentoRepo.Salvar(l);
                Mensagens.Aviso(EditandoId == 0 ? "Lançamento salvo" : "Alterações salvas");
            }

            Novo();
            CarregarLista();
        }

        private void Excluir()
        {
            if (EditandoId == 0) return;
            var atual = Itens.FirstOrDefault(i => i.Modelo.Id == EditandoId)?.Modelo;

            if (atual?.ContaPagarId != null)
            {
                Mensagens.Atencao("Este lançamento foi gerado pelo pagamento de uma conta. Para removê-lo, desfaça o pagamento em Contas a pagar.", "Lançamento de pagamento");
                return;
            }

            if (!string.IsNullOrEmpty(_grupoEditando) && atual != null)
            {
                var r = Mensagens.Perguntar(
                    "Este lançamento faz parte de uma repetição (ou parcelamento). O que você quer excluir?",
                    "Excluir lançamento", "Este e os próximos", "Só este", perigo: true);
                if (r == Mensagens.Resposta.Cancelar) return;
                if (r == Mensagens.Resposta.Primeira)
                {
                    LancamentoRepo.Excluir(EditandoId);
                    int n = LancamentoRepo.ExcluirFuturosDoGrupo(_grupoEditando, atual.Data);
                    Mensagens.Aviso($"{n + 1} lançamentos excluídos");
                    Novo();
                    CarregarLista();
                    return;
                }
            }
            else if (!Mensagens.ConfirmarExclusao("Este lançamento será apagado.", "Excluir lançamento")) return;

            LancamentoRepo.Excluir(EditandoId);
            Mensagens.Aviso("Lançamento excluído");
            Novo();
            CarregarLista();
        }
    }

    /// <summary>Uma linha da tabela de lançamentos, já formatada para a tela.</summary>
    public class LinhaLancamento
    {
        public LinhaLancamento(Lancamento l)
        {
            Modelo = l;
            Data = l.Data.ToString("dd/MM");
            Descricao = l.Descricao;
            Recorrente = !string.IsNullOrEmpty(l.Grupo);
            if (l.Tipo == TipoLancamento.Transferencia)
            {
                Categoria = "Transferência";
                Conta = $"{l.ContaNome} → {l.ContaDestinoNome}";
                Valor = Dinheiro.Formatar(l.Valor);
                TomValor = null;
            }
            else
            {
                Categoria = PainelViewModel.JuntarCategoria(l.CategoriaNome, l.SubcategoriaNome);
                Conta = l.ContaNome;
                Valor = Dinheiro.ComSinal(l.Tipo == TipoLancamento.Receita ? l.Valor : -l.Valor);
                TomValor = l.Tipo == TipoLancamento.Receita ? "pos" : "neg";
            }
            Forma = string.IsNullOrEmpty(l.FormaPagamento) ? "—" : l.FormaPagamento;
            Situacao = l.Efetivado ? "Efetivado" : "Pendente";
            TomSituacao = l.Efetivado ? "pos" : "aviso";
        }

        public Lancamento Modelo { get; }
        public string Data { get; }
        public string Descricao { get; }
        public bool Recorrente { get; }
        public string Categoria { get; }
        public string Conta { get; }
        public string Forma { get; }
        public string Valor { get; }
        public string TomValor { get; }
        public string Situacao { get; }
        public string TomSituacao { get; }
    }
}
