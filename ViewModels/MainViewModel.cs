using System.Windows.Threading;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Servicos;

namespace ControleFinanceiro.ViewModels
{
    /// <summary>Base das telas. Cada tela recarrega quando é aberta ou quando o mês muda.</summary>
    public abstract class PaginaBase : ObservableObject
    {
        protected PaginaBase(MainViewModel principal) => Principal = principal;

        public MainViewModel Principal { get; }
        public abstract string Titulo { get; }
        public abstract string Subtitulo { get; }

        /// <summary>Se a tela depende do mês escolhido no topo (mostra o seletor de mês).</summary>
        public virtual bool UsaMes => true;

        public DateTime InicioMes => Principal.MesReferencia;
        public DateTime FimMes => Principal.MesReferencia.AddMonths(1).AddDays(-1);

        public abstract void Carregar();
    }

    public class MainViewModel : ObservableObject
    {
        private readonly Dictionary<string, PaginaBase> _paginas = new Dictionary<string, PaginaBase>();
        private readonly DispatcherTimer _timerAviso;
        private PaginaBase _paginaAtual;
        private string _chave;
        private DateTime _mes;
        private string _aviso;

        public MainViewModel()
        {
            _mes = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);

            _paginas["painel"] = new PainelViewModel(this);
            _paginas["lancamentos"] = new LancamentosViewModel(this);
            _paginas["contas"] = new ContasViewModel(this);
            _paginas["cartoes"] = new CartoesViewModel(this);
            _paginas["importar"] = new ImportarViewModel(this);
            _paginas["metas"] = new MetasViewModel(this);
            _paginas["relatorios"] = new RelatoriosViewModel(this);
            _paginas["planejamento"] = new PlanejamentoViewModel(this);
            _paginas["investimentos"] = new InvestimentosViewModel(this);
            _paginas["cadastros"] = new CadastrosViewModel(this);
            _paginas["cambio"] = new CambioViewModel(this);
            _paginas["cripto"] = new CriptoViewModel(this);
            _paginas["config"] = new ConfiguracoesViewModel(this);

            MesAnteriorCommand = new RelayCommand(() => MesReferencia = MesReferencia.AddMonths(-1));
            MesProximoCommand = new RelayCommand(() => MesReferencia = MesReferencia.AddMonths(1));
            MesAtualCommand = new RelayCommand(() => MesReferencia = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1));
            AlternarTemaCommand = new RelayCommand(() => Tema.Aplicar(Tema.EscuroAtivo ? Tema.Claro : Tema.Escuro));
            NovoLancamentoCommand = new RelayCommand(() =>
            {
                Chave = "lancamentos";
                ((LancamentosViewModel)_paginas["lancamentos"]).Novo();
            });
            NavegarCommand = new RelayCommand(p => Chave = p as string);

            _timerAviso = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _timerAviso.Tick += (_, __) => { _timerAviso.Stop(); Aviso = null; };
            Mensagens.AoAvisar = texto =>
            {
                Aviso = texto;
                _timerAviso.Stop();
                _timerAviso.Start();
            };

            Tema.Mudou += () => OnPropertyChanged(nameof(TemaEscuro));

            Chave = "painel";
        }

        // ------------------------------------------------------------ ambiente

        public bool EhTeste => Ambiente.EhTeste;
        public bool EhOficial => Ambiente.EhOficial;
        public string ArquivoBanco => Ambiente.NomeArquivoBanco;
        public string TituloJanela => Ambiente.TituloJanela;

        /// <summary>"Cópia na nuvem: OneDrive" ou "Sincronizado pelo OneDrive com NOTEBOOK" (nulo = desligada).</summary>
        public string SincronizacaoTexto
        {
            get { try { return Servicos.SincronizacaoServico.TextoRodape(); } catch { return null; } }
        }

        /// <summary>Ex.: "Versão 2.0.1" (vem do campo Version do .csproj).</summary>
        public string VersaoTexto
        {
            get
            {
                var v = typeof(MainViewModel).Assembly.GetName().Version;
                return v == null ? "" : $"Versão {v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";
            }
        }

        public string UltimoBackupTexto
        {
            get
            {
                DateTime? d = BackupServico.UltimoBackup;
                if (!d.HasValue) return "Nenhum backup ainda";
                if (d.Value.Date == DateTime.Today) return "Último backup: hoje, " + d.Value.ToString("HH:mm");
                if (d.Value.Date == DateTime.Today.AddDays(-1)) return "Último backup: ontem, " + d.Value.ToString("HH:mm");
                return "Último backup: " + d.Value.ToString("dd/MM/yyyy HH:mm");
            }
        }

        public void AtualizarInfoBackup()
        {
            OnPropertyChanged(nameof(UltimoBackupTexto));
            OnPropertyChanged(nameof(SincronizacaoTexto));
        }

        public bool TemaEscuro => Tema.EscuroAtivo;

        // ------------------------------------------------------------ navegação

        /// <summary>Tela atual ("painel", "lancamentos"...). Ligada aos botões do menu.</summary>
        public string Chave
        {
            get => _chave;
            set
            {
                if (value == null || !_paginas.ContainsKey(value)) return;
                if (!Set(ref _chave, value)) return;
                PaginaAtual = _paginas[value];
            }
        }

        public PaginaBase PaginaAtual
        {
            get => _paginaAtual;
            private set
            {
                _paginaAtual = value;
                Recarregar();
                OnPropertyChanged();
            }
        }

        public T Pagina<T>(string chave) where T : PaginaBase => (T)_paginas[chave];

        /// <summary>Abre Lançamentos num mês, filtrando uma categoria (usado pelo relatório anual).</summary>
        public void AbrirLancamentos(DateTime mes, int? categoriaId)
        {
            Pagina<LancamentosViewModel>("lancamentos").PrepararFiltro(categoriaId);
            Chave = "lancamentos";
            MesReferencia = mes;
        }

        public void IrPara(string chave) => Chave = chave;

        /// <summary>Recarrega a tela atual (depois de salvar algo, restaurar backup etc.).</summary>
        /// <summary>
        /// Recarrega a tela atual depois de chegar algo do celular, só nas telas sem formulário que perderia
        /// o que o usuário está digitando. Nas outras, os dados novos aparecem ao trocar de tela.
        /// </summary>
        public void RecarregarSeSeguro()
        {
            if (Chave is "painel" or "lancamentos" or "planejamento" or "relatorios") Recarregar();
            else AtualizarInfoBackup();
        }

        // ------------------------------------------------------------ atualização do programa (GitHub)
        private string _atualizacaoTexto;
        /// <summary>Linha discreta embaixo da versão: "Baixando atualização… 40%".</summary>
        public string AtualizacaoTexto { get => _atualizacaoTexto; private set => Set(ref _atualizacaoTexto, value); }
        private bool _atualizando;

        /// <summary>Consulta o GitHub; se houver versão nova, pergunta e instala. silencioso: sem avisos quando não há nada.</summary>
        public async Task VerificarAtualizacaoAsync(bool silencioso)
        {
            if (_atualizando) return;
            if (!Servicos.AtualizacaoServico.Disponivel)
            {
                if (!silencioso) Mensagens.Atencao("A versão de Teste não se atualiza sozinha. A atualização automática é só na versão Oficial (instalada).", "Atualização");
                return;
            }
            Servicos.AtualizacaoServico.Novidade n;
            try
            {
                n = await Servicos.AtualizacaoServico.VerificarAsync();
            }
            catch (Exception ex)
            {
                if (!silencioso) Mensagens.Atencao("Não foi possível consultar o GitHub agora (sem internet?).\n\n" + ex.Message, "Atualização");
                return;
            }
            if (n == null)
            {
                if (!silencioso) Mensagens.Atencao($"Você já está na versão mais nova ({Servicos.AtualizacaoServico.VersaoAtual}).", "Atualização");
                return;
            }

            string notas = string.IsNullOrWhiteSpace(n.Notas) ? "" : "\n\nNovidades:\n" + (n.Notas.Length > 700 ? n.Notas.Substring(0, 700) + "…" : n.Notas);
            if (!Mensagens.Confirmar($"Saiu a versão {n.Versao} do Controle Financeiro (você está na {Servicos.AtualizacaoServico.VersaoAtual}).{notas}\n\n" +
                                     "Ao atualizar, o programa faz o backup, fecha, instala a versão nova e abre de novo sozinho. Seus dados não são alterados.",
                                     "Atualização disponível", "Atualizar agora", "Depois"))
                return;

            _atualizando = true;
            try
            {
                AtualizacaoTexto = "Baixando atualização…";
                var progresso = new Progress<int>(p => AtualizacaoTexto = $"Baixando atualização… {p}%");
                string instalador = await Servicos.AtualizacaoServico.BaixarAsync(n, progresso);
                AtualizacaoTexto = "Instalando…";
                Servicos.AtualizacaoServico.InstalarEFechar(instalador);
            }
            catch (Exception ex)
            {
                AtualizacaoTexto = null;
                Mensagens.Atencao("Não foi possível baixar a atualização:\n\n" + ex.Message +
                                  "\n\nVocê pode baixar o instalador direto na página de versões do GitHub.", "Atualização");
            }
            finally
            {
                _atualizando = false;
            }
        }

        public void Recarregar()
        {
            try
            {
                _paginaAtual?.Carregar();
            }
            catch (Exception ex)
            {
                Mensagens.Erro(ex);
            }
            AtualizarInfoBackup();
        }

        // ------------------------------------------------------------ mês

        public DateTime MesReferencia
        {
            get => _mes;
            set
            {
                if (!Set(ref _mes, new DateTime(value.Year, value.Month, 1))) return;
                OnPropertyChanged(nameof(MesTexto));
                Recarregar();
            }
        }

        public string MesTexto => Dinheiro.MesAno(MesReferencia);

        // ------------------------------------------------------------ aviso rápido

        public string Aviso
        {
            get => _aviso;
            set => Set(ref _aviso, value);
        }

        // ------------------------------------------------------------ comandos

        public RelayCommand MesAnteriorCommand { get; }
        public RelayCommand MesProximoCommand { get; }
        public RelayCommand MesAtualCommand { get; }
        public RelayCommand AlternarTemaCommand { get; }
        public RelayCommand NovoLancamentoCommand { get; }
        public RelayCommand NavegarCommand { get; }
    }
}
