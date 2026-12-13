using System.Collections.ObjectModel;
using System.IO;
using Microsoft.Win32;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;
using ControleFinanceiro.Repositorios;
using ControleFinanceiro.Servicos;

namespace ControleFinanceiro.ViewModels
{
    /// <summary>Importar extrato em 3 passos: escolher arquivo → revisar e categorizar → concluído.</summary>
    public class ImportarViewModel : PaginaBase
    {
        private List<Categoria> _categorias = new List<Categoria>();

        public ImportarViewModel(MainViewModel principal) : base(principal)
        {
            Filtros = new List<Opcao> { new Opcao("todos", "Todos"), new Opcao("sem", "Sem categoria"), new Opcao("dup", "Já existiam") };
            _filtro = Filtros[0];
            EscolherArquivoCommand = new RelayCommand(EscolherArquivo);
            ImportarCommand = new RelayCommand(Importar);
            CancelarCommand = new RelayCommand(Recomecar);
            VerLancamentosCommand = new RelayCommand(() => Principal.IrPara("lancamentos"));
            MarcarTodosCommand = new RelayCommand(() => { foreach (var l in _todas.Where(x => !x.Duplicado)) l.Marcado = true; AtualizarResumo(); });
            DesmarcarTodosCommand = new RelayCommand(() => { foreach (var l in _todas) l.Marcado = false; AtualizarResumo(); });
        }

        public override string Titulo => "Importar extrato";
        public override string Subtitulo => "Lançamentos › Importar · arquivo OFX ou CSV exportado do banco";
        public override bool UsaMes => false;

        // ================================================================ passos
        private int _passo = 1;
        public int Passo
        {
            get => _passo;
            private set
            {
                Set(ref _passo, value);
                OnPropertyChanged(nameof(Passo1));
                OnPropertyChanged(nameof(Passo2));
                OnPropertyChanged(nameof(Passo3));
                OnPropertyChanged(nameof(Passos));
            }
        }
        public bool Passo1 => Passo == 1;
        public bool Passo2 => Passo == 2;
        public bool Passo3 => Passo == 3;

        public List<PassoImportacao> Passos => new List<PassoImportacao>
        {
            new PassoImportacao("1", "Escolher arquivo", Passo, 1),
            new PassoImportacao("2", "Revisar e categorizar", Passo, 2),
            new PassoImportacao("3", "Concluído", Passo, 3)
        };

        // ================================================================ passo 1
        public List<ContaBancaria> Contas { get; private set; } = new List<ContaBancaria>();
        private ContaBancaria _conta;
        public ContaBancaria Conta { get => _conta; set => Set(ref _conta, value); }
        public bool SemContas => Contas.Count == 0;

        // ================================================================ passo 2
        private readonly List<LinhaImportacao> _todas = new List<LinhaImportacao>();
        public ObservableCollection<LinhaImportacao> Linhas { get; } = new ObservableCollection<LinhaImportacao>();

        public List<Opcao> Filtros { get; }
        private Opcao _filtro;
        public Opcao Filtro { get => _filtro; set { if (Set(ref _filtro, value)) AplicarFiltro(); } }

        public string Arquivo { get; private set; }
        public string ArquivoDetalhe { get; private set; }
        public string Encontrados { get; private set; }
        public string EncontradosDetalhe { get; private set; }
        public string JaExistiam { get; private set; }
        public string SemCategoria { get; private set; }
        public string TextoBotao { get; private set; } = "Importar";

        private bool _lembrar = true;
        public bool Lembrar { get => _lembrar; set => Set(ref _lembrar, value); }

        public List<OpcaoCategoria> CategoriasDespesa { get; private set; } = new List<OpcaoCategoria>();
        public List<OpcaoCategoria> CategoriasReceita { get; private set; } = new List<OpcaoCategoria>();
        public string[] Formas => FormaPagamento.Opcoes;

        // ================================================================ passo 3
        public string Resultado { get; private set; }

        public RelayCommand EscolherArquivoCommand { get; }
        public RelayCommand ImportarCommand { get; }
        public RelayCommand CancelarCommand { get; }
        public RelayCommand VerLancamentosCommand { get; }
        public RelayCommand MarcarTodosCommand { get; }
        public RelayCommand DesmarcarTodosCommand { get; }

        // ================================================================ carga

        public override void Carregar()
        {
            if (Passo == 3) Recomecar();
            Contas = ContaBancariaRepo.Listar();
            if (Conta == null || Contas.All(c => c.Id != Conta.Id)) Conta = Contas.FirstOrDefault();
            else Conta = Contas.First(c => c.Id == Conta.Id);
            OnPropertyChanged(nameof(Contas));
            OnPropertyChanged(nameof(SemContas));

            _categorias = CategoriaRepo.Listar();
            CategoriasDespesa = MontarOpcoes("D");
            CategoriasReceita = MontarOpcoes("R");
            OnPropertyChanged(nameof(CategoriasDespesa));
            OnPropertyChanged(nameof(CategoriasReceita));
        }

        private List<OpcaoCategoria> MontarOpcoes(string tipo)
        {
            var lista = new List<OpcaoCategoria>();
            foreach (var c in _categorias.Where(x => x.Tipo == tipo))
            {
                lista.Add(new OpcaoCategoria(c.Id, null, c.Nome));
                foreach (var s in c.Subcategorias) lista.Add(new OpcaoCategoria(c.Id, s.Id, $"{c.Nome} › {s.Nome}"));
            }
            return lista;
        }

        private void Recomecar()
        {
            _todas.Clear();
            Linhas.Clear();
            Arquivo = null;
            Passo = 1;
        }

        // ================================================================ passo 1 → 2

        private void EscolherArquivo()
        {
            if (Conta == null)
            {
                Mensagens.Atencao("Escolha (ou cadastre em Cadastros) a conta a que o extrato pertence.");
                return;
            }
            var dlg = new OpenFileDialog
            {
                Title = "Escolha o extrato exportado do banco",
                Filter = "Extratos (*.ofx;*.csv;*.txt)|*.ofx;*.csv;*.txt|Todos os arquivos (*.*)|*.*",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\Downloads"
            };
            if (dlg.ShowDialog() != true) return;

            var itens = ExtratoServico.Ler(dlg.FileName);
            var regras = ExtratoServico.Regras();
            var duplicados = ExtratoServico.Duplicados(Conta.Id, itens);

            _todas.Clear();
            for (int i = 0; i < itens.Count; i++)
            {
                var it = itens[i];
                string tipo = it.Valor < 0 ? TipoLancamento.Despesa : TipoLancamento.Receita;
                var opcoes = tipo == TipoLancamento.Despesa ? CategoriasDespesa : CategoriasReceita;
                var sug = ExtratoServico.Sugerir(it.Descricao, tipo, regras, _categorias);
                OpcaoCategoria escolhida = sug == null ? null
                    : opcoes.FirstOrDefault(o => o.CategoriaId == sug.CategoriaId && o.SubcategoriaId == sug.SubcategoriaId)
                      ?? opcoes.FirstOrDefault(o => o.CategoriaId == sug.CategoriaId && o.SubcategoriaId == null);
                var linha = new LinhaImportacao(it, tipo, opcoes, escolhida, duplicados.Contains(i),
                    ExtratoServico.AdivinharForma(it.Descricao, it.Valor));
                linha.Mudou += AtualizarResumo;
                _todas.Add(linha);
            }

            Arquivo = Path.GetFileName(dlg.FileName);
            ArquivoDetalhe = $"{Conta.Nome} · {itens.Min(x => x.Data):dd/MM/yyyy} a {itens.Max(x => x.Data):dd/MM/yyyy}";
            decimal entradas = itens.Where(x => x.Valor > 0).Sum(x => x.Valor);
            decimal saidas = itens.Where(x => x.Valor < 0).Sum(x => x.Valor);
            Encontrados = itens.Count == 1 ? "1 lançamento" : $"{itens.Count} lançamentos";
            EncontradosDetalhe = $"{Dinheiro.ComSinal(entradas)} · {Dinheiro.ComSinal(saidas)}";
            OnPropertyChanged(nameof(Arquivo));
            OnPropertyChanged(nameof(ArquivoDetalhe));
            OnPropertyChanged(nameof(Encontrados));
            OnPropertyChanged(nameof(EncontradosDetalhe));

            _filtro = Filtros[0];
            OnPropertyChanged(nameof(Filtro));
            AplicarFiltro();
            AtualizarResumo();
            Passo = 2;
        }

        private void AplicarFiltro()
        {
            Linhas.Clear();
            foreach (var l in _todas.Where(l => Filtro?.Valor switch
                     {
                         "sem" => l.Categoria == null && !l.Duplicado,
                         "dup" => l.Duplicado,
                         _ => true
                     }))
                Linhas.Add(l);
        }

        private void AtualizarResumo()
        {
            int dup = _todas.Count(l => l.Duplicado);
            int sem = _todas.Count(l => l.Marcado && l.Categoria == null);
            int marcados = _todas.Count(l => l.Marcado);
            JaExistiam = dup == 1 ? "1 lançamento" : $"{dup} lançamentos";
            SemCategoria = sem == 1 ? "1 lançamento" : $"{sem} lançamentos";
            TextoBotao = marcados == 1 ? "Importar 1 lançamento" : $"Importar {marcados} lançamentos";
            foreach (var n in new[] { nameof(JaExistiam), nameof(SemCategoria), nameof(TextoBotao) }) OnPropertyChanged(n);
        }

        // ================================================================ passo 2 → 3

        private void Importar()
        {
            var marcados = _todas.Where(l => l.Marcado).ToList();
            if (marcados.Count == 0)
            {
                Mensagens.Atencao("Nenhum lançamento marcado para importar.");
                return;
            }
            int sem = marcados.Count(l => l.Categoria == null);
            if (sem > 0)
            {
                Mensagens.Atencao($"{(sem == 1 ? "1 lançamento marcado está" : $"{sem} lançamentos marcados estão")} sem categoria. " +
                                  "Escolha a categoria ou desmarque antes de importar. Use o filtro \"Sem categoria\" para achá-los.",
                    "Falta categoria");
                return;
            }

            int ok = 0;
            Db.EmTransacao((con, tr) =>
            {
                foreach (var l in marcados)
                {
                    var lanc = new Lancamento
                    {
                        Data = l.Item.Data,
                        Tipo = l.Tipo,
                        Descricao = l.Descricao.Length > 200 ? l.Descricao.Substring(0, 200) : l.Descricao,
                        CategoriaId = l.Categoria.CategoriaId,
                        SubcategoriaId = l.Categoria.SubcategoriaId,
                        ContaId = Conta.Id,
                        Valor = Math.Abs(l.Item.Valor),
                        Efetivado = true,
                        FormaPagamento = l.Forma,
                        IdExterno = l.Item.IdExterno,
                        Obs = "Importado de " + Arquivo
                    };
                    LancamentoRepo.InserirNa(con, tr, lanc);
                    ok++;
                }
            });

            if (Lembrar)
                foreach (var l in marcados.Where(l => l.Alterada || !l.Sugerida))
                    ExtratoServico.Aprender(l.Item.Descricao, l.Categoria.CategoriaId, l.Categoria.SubcategoriaId);

            int ignorados = _todas.Count - ok;
            Resultado = $"{(ok == 1 ? "1 lançamento importado" : $"{ok} lançamentos importados")} na conta {Conta.Nome}." +
                        (ignorados > 0 ? $" {ignorados} {(ignorados == 1 ? "ficou" : "ficaram")} de fora (já existiam ou foram desmarcados)." : "");
            OnPropertyChanged(nameof(Resultado));
            Mensagens.Aviso("Extrato importado");
            Passo = 3;
        }
    }

    // ==================================================================== auxiliares

    public class PassoImportacao
    {
        public PassoImportacao(string numero, string nome, int atual, int este)
        {
            Nome = nome;
            Numero = este < atual ? "✓" : numero;
            Estado = este < atual ? "feito" : este == atual ? "atual" : "futuro";
        }

        public string Numero { get; }
        public string Nome { get; }
        /// <summary>feito, atual ou futuro (define as cores na tela).</summary>
        public string Estado { get; }
    }

    public class OpcaoCategoria
    {
        public OpcaoCategoria(int categoriaId, int? subcategoriaId, string texto)
        {
            CategoriaId = categoriaId;
            SubcategoriaId = subcategoriaId;
            Texto = texto;
        }

        public int CategoriaId { get; }
        public int? SubcategoriaId { get; }
        public string Texto { get; }
        public override string ToString() => Texto;
    }

    /// <summary>Uma linha do extrato na revisão: pode ser marcada/desmarcada e ter a categoria trocada.</summary>
    public class LinhaImportacao : ObservableObject
    {
        public LinhaImportacao(ItemExtrato item, string tipo, List<OpcaoCategoria> opcoes, OpcaoCategoria sugerida, bool duplicado, string forma)
        {
            Item = item;
            Tipo = tipo;
            Opcoes = opcoes;
            _categoria = sugerida;
            Sugerida = sugerida != null;
            Duplicado = duplicado;
            _marcado = !duplicado;
            _forma = forma;
            Descricao = item.Descricao;
            Data = item.Data.ToString("dd/MM/yyyy");
            Valor = Dinheiro.ComSinal(item.Valor);
            TomValor = item.Valor > 0 ? "pos" : null;
        }

        public event Action Mudou;

        public ItemExtrato Item { get; }
        public string Tipo { get; }
        public List<OpcaoCategoria> Opcoes { get; }
        public bool Sugerida { get; }
        public bool Alterada { get; private set; }
        public bool Duplicado { get; }
        public string Descricao { get; }
        public string Data { get; }
        public string Valor { get; }
        public string TomValor { get; }
        public string[] Formas => FormaPagamento.Opcoes;

        private bool _marcado;
        public bool Marcado
        {
            get => _marcado;
            set { if (Set(ref _marcado, value)) { OnPropertyChanged(nameof(Situacao)); OnPropertyChanged(nameof(TomSituacao)); Mudou?.Invoke(); } }
        }

        private OpcaoCategoria _categoria;
        public OpcaoCategoria Categoria
        {
            get => _categoria;
            set
            {
                if (!Set(ref _categoria, value)) return;
                Alterada = true;
                OnPropertyChanged(nameof(TomCategoria));
                OnPropertyChanged(nameof(Situacao));
                OnPropertyChanged(nameof(TomSituacao));
                Mudou?.Invoke();
            }
        }

        private string _forma;
        public string Forma { get => _forma; set => Set(ref _forma, value); }

        /// <summary>destaque = sugerida pelo programa; neg = falta escolher.</summary>
        public string TomCategoria => Categoria == null ? "neg" : (Sugerida && !Alterada ? "destaque" : null);

        public string Situacao => Duplicado ? "Já lançado" : !Marcado ? "Não importar" : Categoria == null ? "Sem categoria" : "Novo";
        public string TomSituacao => Duplicado ? "aviso" : !Marcado ? null : Categoria == null ? "neg" : "destaque";
    }
}
