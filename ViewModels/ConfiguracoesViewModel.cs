using System.IO;
using System.Diagnostics;
using Microsoft.Win32;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Repositorios;
using ControleFinanceiro.Servicos;

namespace ControleFinanceiro.ViewModels
{
    public class ConfiguracoesViewModel : PaginaBase
    {
        public ConfiguracoesViewModel(MainViewModel principal) : base(principal)
        {
            Temas = new List<OpcaoTema>
            {
                new OpcaoTema(Tema.Escuro, "Escuro", "#0E1116", "#161A21", "#1C2129", "#E8EBF0"),
                new OpcaoTema(Tema.Claro, "Claro", "#F3F4F7", "#FFFFFF", "#FFFFFF", "#151922"),
                new OpcaoTema(Tema.Sistema, "Automático", "#8A93A3", "#5B6474", "#C9CED8", "#E8EBF0")
            };
            EscolherTemaCommand = new RelayCommand(p => { if (p is OpcaoTema t) { Tema.Aplicar(t.Valor); MarcarTema(); } });

            SalvarPadroesCommand = new RelayCommand(SalvarPadroes);
            FazerBackupCommand = new RelayCommand(FazerBackup);
            RestaurarCommand = new RelayCommand(Restaurar);
            EscolherPastaCommand = new RelayCommand(EscolherPasta);
            UsarOneDriveCommand = new RelayCommand(UsarOneDrive);
            AbrirPastaCommand = new RelayCommand(() => AbrirNoExplorer(BackupServico.Pasta));
            AbrirPastaDadosCommand = new RelayCommand(() => AbrirNoExplorer(Ambiente.PastaDados));
            ExportarMesCommand = new RelayCommand(() => Exportar(false));
            ExportarAnoCommand = new RelayCommand(() => Exportar(true));
            CopiarOficialCommand = new RelayCommand(CopiarOficial);
            ZerarTesteCommand = new RelayCommand(ZerarTeste);
            AtivarPinCommand = new RelayCommand(AtivarPin);
            RemoverPinCommand = new RelayCommand(RemoverPin);
            SalvarChaveBrapiCommand = new RelayCommand(() =>
            {
                ConfigRepo.Gravar("brapi_token", (ChaveBrapi ?? "").Trim());
                Mensagens.Aviso(string.IsNullOrWhiteSpace(ChaveBrapi) ? "Chave removida" : "Chave salva");
            });
            SincronizarAppCommand = new AsyncCommand(SincronizarAppAsync);
            EscolherPastaAppCommand = new RelayCommand(EscolherPastaApp);
            PastaAutomaticaAppCommand = new RelayCommand(() => { AppCelularServico.DefinirPasta(""); MonitorCelular.Iniciar(); AtualizarApp(); Mensagens.Aviso("Pasta automática"); });
            AtualizarSkinCommand = new RelayCommand(() =>
            {
                try { SkinServico.AtualizarAgora(); Mensagens.Aviso("Skin atualizada"); }
                catch (Exception ex) { Mensagens.Atencao(ex.Message, "Skin da área de trabalho"); }
            });
            CoresSkin = SkinServico.Cores.Select(c => new Opcao(c.Valor, c.Texto)).ToList();
            TemasSkin = new List<Opcao> { new Opcao("escuro", "Escuro"), new Opcao("claro", "Claro") };
            VerificarAtualizacaoCommand = new AsyncCommand(() => Principal.VerificarAtualizacaoAsync(silencioso: false));
            AbrirReleasesCommand = new RelayCommand(AtualizacaoServico.AbrirPaginaReleases);
            AbrirPastaAppCommand = new RelayCommand(() =>
            {
                string p = AppCelularServico.Pasta;
                if (p == null) return;
                Directory.CreateDirectory(p);
                AbrirNoExplorer(p);
            });
            AbrirPastaSyncCommand = new RelayCommand(() => { if (SincronizacaoServico.PastaNuvem != null) AbrirNoExplorer(SincronizacaoServico.PastaNuvem); });
            RemoverComputadorCommand = new RelayCommand(p => RemoverComputador(p as string));
            AbrirBrapiCommand = new RelayCommand(() =>
                Process.Start(new ProcessStartInfo("https://brapi.dev/dashboard") { UseShellExecute = true }));
        }

        public override string Titulo => "Configurações";
        public override string Subtitulo => "Aparência, ambiente, backup e segurança";
        public override bool UsaMes => false;

        // ---- aparência
        public List<OpcaoTema> Temas { get; }

        // ---- ambiente
        public bool EhTeste => Ambiente.EhTeste;
        public string NomeAmbiente => Ambiente.Nome;
        public string TituloAmbiente => Ambiente.EhTeste ? "Ambiente" : "Banco de dados";
        public string CaminhoBanco => Ambiente.CaminhoBanco;

        // ---- padrões de cálculo
        private string _multaPct;
        public string MultaPct { get => _multaPct; set => Set(ref _multaPct, value); }
        private string _jurosDiaPct;
        public string JurosDiaPct { get => _jurosDiaPct; set => Set(ref _jurosDiaPct, value); }
        private string _iofPct;
        public string IofPct { get => _iofPct; set => Set(ref _iofPct, value); }

        // ---- backup
        public string PastaBackup { get; private set; }
        public string UltimoBackup { get; private set; }

        private bool _backupAoFechar;
        private bool _avisosAoAbrir;
        public bool AvisosAoAbrir
        {
            get => _avisosAoAbrir;
            set { if (Set(ref _avisosAoAbrir, value)) ConfigRepo.GravarBool(Servicos.AvisoServico.ChaveLigado, value); }
        }

        public bool BackupAoFechar
        {
            get => _backupAoFechar;
            set { if (Set(ref _backupAoFechar, value)) ConfigRepo.GravarBool("backup_ao_fechar", value); }
        }

        private string _manter;
        public string Manter
        {
            get => _manter;
            set
            {
                if (!Set(ref _manter, value)) return;
                if (int.TryParse(value, out int n) && n >= 1 && n <= 100) ConfigRepo.Gravar("backup_manter", n.ToString());
            }
        }

        // ---- segurança
        public bool PinAtivo { get; private set; }

        // ---- cotações da bolsa
        private string _chaveBrapi;
        public string ChaveBrapi { get => _chaveBrapi; set => Set(ref _chaveBrapi, value); }
        public RelayCommand SalvarChaveBrapiCommand { get; }
        public RelayCommand AbrirBrapiCommand { get; }

        // ---------------- sincronização entre computadores (OneDrive / Dropbox)
        public bool SyncDisponivel => !Ambiente.EhTeste;
        public bool SyncNoTeste => Ambiente.EhTeste;
        public bool SyncLigada
        {
            get => SincronizacaoServico.Ligada;
            set
            {
                if (value == SincronizacaoServico.Ligada) return;
                if (value)
                {
                    bool trocou = SincronizacaoServico.Ligar(true);
                    if (trocou) { SincronizacaoServico.Reiniciar(); return; }
                }
                else
                {
                    if (!Mensagens.Confirmar("Desligar a sincronização neste computador?\n\nA cópia na nuvem não é apagada, e os outros computadores continuam sincronizando entre si.",
                            "Sincronização", "Desligar", "Cancelar"))
                    {
                        OnPropertyChanged(nameof(SyncLigada));
                        return;
                    }
                    SincronizacaoServico.Desligar();
                }
                AtualizarSync();
            AtualizarApp();
                Principal.AtualizarInfoBackup();
            }
        }
        public string SyncServico { get; private set; }
        public string SyncPasta { get; private set; }
        public bool SyncAtiva { get; private set; }
        public List<ComputadorSync> Computadores { get; private set; } = new List<ComputadorSync>();
        public RelayCommand AbrirPastaSyncCommand { get; }
        public RelayCommand RemoverComputadorCommand { get; }

        private void AtualizarSync()
        {
            SyncAtiva = SincronizacaoServico.Ligada;
            SyncServico = SyncAtiva
                ? (SincronizacaoServico.Ativa ? "Sincronizando pelo " + SincronizacaoServico.Servico
                                              : SincronizacaoServico.Servico + ": pasta não encontrada neste computador")
                : "Desligada: os dados ficam só neste computador.";
            SyncPasta = SyncAtiva ? SincronizacaoServico.PastaNuvem : null;
            string este = SincronizacaoServico.EsteComputador;
            Computadores = SyncAtiva
                ? SincronizacaoServico.Computadores().Select(c => new ComputadorSync(c, string.Equals(c, este, StringComparison.OrdinalIgnoreCase))).ToList()
                : new List<ComputadorSync>();
            foreach (var n in new[] { nameof(SyncLigada), nameof(SyncServico), nameof(SyncPasta), nameof(SyncAtiva), nameof(Computadores) })
                OnPropertyChanged(n);
        }

        private void RemoverComputador(string nome)
        {
            if (string.IsNullOrEmpty(nome)) return;
            if (!Mensagens.Confirmar($"Tirar \"{nome}\" da lista de computadores que sincronizam?\n\nUse quando trocar ou formatar um computador. " +
                                     "Se ele abrir o programa de novo com a sincronização ligada, volta para a lista.",
                    "Remover computador", "Remover", "Cancelar"))
                return;
            SincronizacaoServico.RemoverComputador(nome);
            AtualizarSync();
            Principal.AtualizarInfoBackup();
        }

        // ---------------- app do celular (arquivos JSON numa pasta do Dropbox/OneDrive)
        public bool AppLigado
        {
            get => AppCelularServico.Ligado;
            set
            {
                AppCelularServico.Ligar(value);
                MonitorCelular.Iniciar();
                AtualizarApp();
                if (value && AppCelularServico.Pasta == null)
                    Mensagens.Atencao("Não encontrei o Dropbox nem o OneDrive neste computador. Instale um deles ou escolha a pasta à mão.", "App do celular");
            }
        }
        public string AppPasta { get; private set; }
        public string AppServico { get; private set; }
        public string AppStatus { get; private set; }
        public bool AppPastaManual => !string.IsNullOrWhiteSpace(AppCelularServico.PastaManual);
        public AsyncCommand SincronizarAppCommand { get; }
        public RelayCommand EscolherPastaAppCommand { get; }
        public RelayCommand PastaAutomaticaAppCommand { get; }
        public RelayCommand AbrirPastaAppCommand { get; }

        private void AtualizarApp()
        {
            string pasta = AppCelularServico.Pasta;
            AppPasta = pasta ?? "Dropbox/OneDrive não encontrado neste computador";
            AppServico = pasta == null ? "Sem pasta" : $"{AppCelularServico.ServicoDaPasta} · pasta \"{Path.GetFileName(pasta)}\"";
            string em = ConfigRepo.Ler("app_celular_em", "");
            int pend = AppCelularServico.QuantosPendentes();
            AppStatus = !AppCelularServico.Ligado ? "Desligado neste computador."
                : (pend > 0 ? $"{pend} lançamento(s) esperando na pasta. " : "") +
                  (string.IsNullOrEmpty(em) ? "Ainda não sincronizou." : $"Última sincronização: {em}. Sincroniza sozinho ao abrir e ao fechar o programa.");
            foreach (var n in new[] { nameof(AppLigado), nameof(AppPasta), nameof(AppServico), nameof(AppStatus), nameof(AppPastaManual) })
                OnPropertyChanged(n);
        }

        private void EscolherPastaApp()
        {
            var dlg = new OpenFolderDialog
            {
                Title = Ambiente.EhTeste ? "Escolha a pasta celular_teste (dentro de Controle Financeiro, no Dropbox/OneDrive)"
                                         : "Escolha a pasta celular (dentro de Controle Financeiro, no Dropbox/OneDrive)"
            };
            if (dlg.ShowDialog() != true) return;
            AppCelularServico.DefinirPasta(dlg.FolderName);
            MonitorCelular.Iniciar();
            AtualizarApp();
            Mensagens.Aviso("Pasta do app do celular alterada");
        }

        private async Task SincronizarAppAsync()
        {
            if (!AppCelularServico.Ligado) { Mensagens.Atencao("Ligue o app do celular antes (caixa \"Ligado\").", "App do celular"); return; }
            AppStatus = "Sincronizando…";
            OnPropertyChanged(nameof(AppStatus));
            try
            {
                var r = await AppCelularServico.SincronizarAsync();
                AtualizarApp();
                string msg = r.Importados == 0 && r.Corrigidos == 0 ? "Nenhum lançamento novo do celular." :
                    $"{r.Importados} lançamento(s) importado(s)" + (r.Corrigidos > 0 ? $" e {r.Corrigidos} correção(ões)" : "") + ".";
                msg += "\n\nO resumo (saldos, faturas e avisos) foi enviado para o celular.";
                if (r.Avisos.Count > 0) msg += "\n\nCom erro (ficam em pendentes\\erros, com o motivo):\n" + string.Join("\n", r.Avisos);
                Mensagens.Atencao(msg, "App do celular");
            }
            catch (Exception ex)
            {
                AtualizarApp();
                Mensagens.Atencao("Não foi possível sincronizar com a pasta do celular:\n\n" + ex.Message, "App do celular");
            }
        }

        // ---------------- skin do Rainmeter na área de trabalho
        public bool SkinLigada
        {
            get => SkinServico.Ativa;
            set
            {
                try
                {
                    if (value) { SkinServico.Ligar(); Mensagens.Aviso("Skin colocada na área de trabalho"); }
                    else { SkinServico.Desligar(); Mensagens.Aviso("Skin retirada da área de trabalho"); }
                }
                catch (Exception ex)
                {
                    Mensagens.Atencao(ex.Message, "Skin da área de trabalho");
                }
                OnPropertyChanged(nameof(SkinLigada));
                OnPropertyChanged(nameof(SkinStatus));
            }
        }
        public string SkinStatus => SkinServico.ExeRainmeter is string exe
            ? $"Rainmeter encontrado em {Path.GetDirectoryName(exe)}."
            : "Rainmeter não encontrado neste computador. Instale pelo site rainmeter.net para usar a skin.";

        public int SkinEscala { get => SkinServico.Escala; set { SkinServico.Escala = value; MudouSkin(); } }
        public int SkinOpacidade { get => SkinServico.Opacidade; set { SkinServico.Opacidade = value; MudouSkin(); } }
        public bool SkinContas { get => SkinServico.MostrarContas; set { SkinServico.MostrarContas = value; MudouSkin(); } }
        public bool SkinCartoes { get => SkinServico.MostrarCartoes; set { SkinServico.MostrarCartoes = value; MudouSkin(); } }
        public bool SkinVencimentos { get => SkinServico.MostrarVencimentos; set { SkinServico.MostrarVencimentos = value; MudouSkin(); } }
        public bool SkinOcultar { get => SkinServico.OcultarValores; set { SkinServico.OcultarValores = value; MudouSkin(); } }
        public List<Opcao> CoresSkin { get; }
        public Opcao SkinCor
        {
            get => CoresSkin.FirstOrDefault(c => c.Valor == SkinServico.Cor) ?? CoresSkin[0];
            set { if (value != null) { SkinServico.Cor = value.Valor; MudouSkin(); } }
        }
        public List<Opcao> TemasSkin { get; }
        public Opcao SkinTema
        {
            get => TemasSkin.FirstOrDefault(c => c.Valor == SkinServico.TemaSkin) ?? TemasSkin[0];
            set { if (value != null) { SkinServico.TemaSkin = value.Valor; MudouSkin(); } }
        }
        public RelayCommand AtualizarSkinCommand { get; }

        private void MudouSkin()
        {
            foreach (var n in new[] { nameof(SkinEscala), nameof(SkinOpacidade), nameof(SkinContas), nameof(SkinCartoes),
                                      nameof(SkinVencimentos), nameof(SkinOcultar), nameof(SkinCor), nameof(SkinTema) })
                OnPropertyChanged(n);
            SkinServico.AgendarAtualizacao();   // a skin na área de trabalho muda na hora
        }

        // ---------------- atualização do programa (GitHub)
        public string StatusAtualizacao { get; private set; }
        public AsyncCommand VerificarAtualizacaoCommand { get; }
        public RelayCommand AbrirReleasesCommand { get; }

        public RelayCommand EscolherTemaCommand { get; }
        public RelayCommand SalvarPadroesCommand { get; }
        public RelayCommand FazerBackupCommand { get; }
        public RelayCommand RestaurarCommand { get; }
        public RelayCommand EscolherPastaCommand { get; }
        public RelayCommand UsarOneDriveCommand { get; }

        public bool NoOneDrive => BackupServico.NoOneDrive;
        public bool PodeUsarOneDrive => !BackupServico.NoOneDrive;
        public RelayCommand AbrirPastaCommand { get; }
        public RelayCommand AbrirPastaDadosCommand { get; }
        public RelayCommand ExportarMesCommand { get; }
        public RelayCommand ExportarAnoCommand { get; }
        public RelayCommand CopiarOficialCommand { get; }
        public RelayCommand ZerarTesteCommand { get; }
        public RelayCommand AtivarPinCommand { get; }
        public RelayCommand RemoverPinCommand { get; }

        public override void Carregar()
        {
            MarcarTema();
            _multaPct = Dinheiro.Numero(ConfigRepo.LerDecimal("multa_pct", 2m), 2);
            _jurosDiaPct = Dinheiro.Numero(ConfigRepo.LerDecimal("juros_dia_pct", 0.033m), 3);
            _iofPct = Dinheiro.Numero(ConfigRepo.LerDecimal("iof_pct", 3.5m), 2);
            _backupAoFechar = ConfigRepo.LerBool("backup_ao_fechar", true);
            _avisosAoAbrir = ConfigRepo.LerBool(Servicos.AvisoServico.ChaveLigado, true);
            OnPropertyChanged(nameof(AvisosAoAbrir));
            _manter = BackupServico.Manter.ToString();
            PastaBackup = BackupServico.Pasta;
            OnPropertyChanged(nameof(NoOneDrive));
            OnPropertyChanged(nameof(PodeUsarOneDrive));
            AtualizarUltimoBackup();
            PinAtivo = SegurancaServico.PinAtivo;
            _chaveBrapi = ConfigRepo.Ler("brapi_token", "");
            AtualizarSync();
            string verif = ConfigRepo.Ler("atualizacao_verificada_em", "");
            StatusAtualizacao = !AtualizacaoServico.Disponivel ? "Na versão de Teste não há atualização automática (só na Oficial instalada)."
                : $"Versão instalada: {AtualizacaoServico.VersaoAtual}. O programa procura versão nova sozinho ao abrir" +
                  (string.IsNullOrEmpty(verif) ? "." : $" (última consulta: {verif}).");
            OnPropertyChanged(string.Empty);
        }

        private void MarcarTema()
        {
            foreach (var t in Temas) t.Selecionada = t.Valor == Tema.Escolha;
        }

        private void AtualizarUltimoBackup()
        {
            DateTime? d = BackupServico.UltimoBackup;
            UltimoBackup = d.HasValue ? $"Último backup em {d.Value:dd/MM/yyyy 'às' HH:mm}" : "Nenhum backup feito ainda";
            OnPropertyChanged(nameof(UltimoBackup));
            Principal.AtualizarInfoBackup();
        }

        private void SalvarPadroes()
        {
            if (!Dinheiro.TentarLer(MultaPct, out decimal multa) || !Dinheiro.TentarLer(JurosDiaPct, out decimal juros) ||
                !Dinheiro.TentarLer(IofPct, out decimal iof) || multa < 0 || juros < 0 || iof < 0)
            {
                Mensagens.Atencao("Use números como 2,00 (multa), 0,033 (juros ao dia) e 3,50 (IOF).", "Valor inválido");
                return;
            }
            ConfigRepo.GravarDecimal("multa_pct", multa);
            ConfigRepo.GravarDecimal("juros_dia_pct", juros);
            ConfigRepo.GravarDecimal("iof_pct", iof);
            Mensagens.Aviso("Padrões salvos");
        }

        private void FazerBackup()
        {
            string arquivo = BackupServico.Fazer();
            AtualizarUltimoBackup();
            Mensagens.Aviso("Backup criado: " + Path.GetFileName(arquivo));
        }

        private void Restaurar()
        {
            var dlg = new OpenFileDialog
            {
                Title = "Escolha o backup para restaurar",
                Filter = "Backup do Controle Financeiro (*.db)|*.db",
                InitialDirectory = Directory.Exists(BackupServico.Pasta) ? BackupServico.Pasta : null
            };
            if (dlg.ShowDialog() != true) return;
            if (!Mensagens.Confirmar(
                    $"Restaurar o backup \"{Path.GetFileName(dlg.FileName)}\"?\n\nOs dados atuais{(Ambiente.EhTeste ? " do ambiente de teste" : "")} serão substituídos. " +
                    "Antes disso, um backup do estado atual é criado automaticamente.",
                    "Restaurar backup", "Restaurar", perigo: true))
                return;
            BackupServico.Restaurar(dlg.FileName);
            Tema.Iniciar();
            Carregar();
            Mensagens.Aviso("Backup restaurado");
        }

        private void EscolherPasta()
        {
            if (Ambiente.EhTeste && BackupServico.PastaTesteDropbox != null)
            {
                Mensagens.Atencao("No programa de Teste os backups ficam sempre na pasta do Dropbox:\n\n" + BackupServico.Pasta, "Backups do Teste");
                return;
            }
            var dlg = new OpenFolderDialog
            {
                Title = "Pasta onde os backups serão guardados",
                InitialDirectory = Directory.Exists(PastaBackup) ? PastaBackup : null
            };
            if (dlg.ShowDialog() != true) return;
            TrocarPasta(dlg.FolderName);
            Mensagens.Aviso("Pasta de backup alterada");
        }

        private void TrocarPasta(string pasta)
        {
            ConfigRepo.Gravar("backup_pasta", pasta);
            PastaBackup = pasta;
            OnPropertyChanged(nameof(PastaBackup));
            OnPropertyChanged(nameof(NoOneDrive));
            OnPropertyChanged(nameof(PodeUsarOneDrive));
        }

        /// <summary>Passa a guardar os backups numa pasta do OneDrive, que sobe sozinha para a nuvem.</summary>
        private void UsarOneDrive()
        {
            string destino = BackupServico.PastaBackupOneDrive;
            if (destino == null)
            {
                Mensagens.Atencao("Não encontrei o OneDrive neste computador. Abra o aplicativo OneDrive, entre com a sua conta Microsoft " +
                                  "e tente de novo. Se usa outro serviço (Google Drive, Dropbox), escolha a pasta dele em \"Trocar pasta\".",
                    "OneDrive não encontrado");
                return;
            }
            if (!Mensagens.Confirmar($"Os backups passarão a ser guardados em:\n{destino}\n\n" +
                                     "O OneDrive envia essa pasta para a nuvem sozinho. Se o computador estragar, é só instalar o programa " +
                                     "em outro e usar \"Restaurar…\" com o backup mais recente dessa pasta.\n\nVou fazer um backup agora para conferir.",
                    "Usar OneDrive", "Usar OneDrive", "Cancelar"))
                return;

            Directory.CreateDirectory(destino);
            TrocarPasta(destino);
            // Guarda como "dentro do OneDrive": em outro computador o caminho do OneDrive pode ser diferente
            ConfigRepo.Gravar("backup_pasta", "onedrive:" + Path.GetRelativePath(BackupServico.PastaOneDrive, destino));
            BackupServico.Fazer();
            Principal.AtualizarInfoBackup();
            Carregar();
            Mensagens.Aviso("Backups agora vão para o OneDrive");
        }

        private static void AbrirNoExplorer(string pasta)
        {
            Directory.CreateDirectory(pasta);
            Process.Start(new ProcessStartInfo("explorer.exe", "\"" + pasta + "\"") { UseShellExecute = true });
        }

        private void Exportar(bool anoInteiro)
        {
            DateTime de = anoInteiro ? new DateTime(InicioMes.Year, 1, 1) : InicioMes;
            DateTime ate = anoInteiro ? new DateTime(InicioMes.Year, 12, 31) : FimMes;
            string nome = anoInteiro ? $"lancamentos_{de:yyyy}.csv" : $"lancamentos_{de:yyyy-MM}.csv";
            var dlg = new SaveFileDialog
            {
                Title = "Exportar lançamentos",
                FileName = nome,
                Filter = "Planilha CSV (abre no Excel) (*.csv)|*.csv"
            };
            if (dlg.ShowDialog() != true) return;
            LancamentoRepo.ExportarCsv(dlg.FileName, de, ate);
            Mensagens.Aviso("Arquivo exportado");
        }

        private void CopiarOficial()
        {
            if (!Mensagens.Confirmar("Substituir TODOS os dados do ambiente de teste por uma cópia dos dados oficiais?\n\nA base oficial não é alterada.",
                    "Copiar dados oficiais", "Copiar", perigo: true))
                return;
            BackupServico.CopiarOficialParaTeste();
            Tema.Iniciar();
            Carregar();
            Mensagens.Aviso("Dados oficiais copiados para o teste");
        }

        private void ZerarTeste()
        {
            if (!Mensagens.Confirmar("Apagar TODOS os dados do ambiente de teste e começar do zero?\n\nA base oficial não é alterada.",
                    "Zerar base de teste", "Zerar", perigo: true))
                return;
            BackupServico.ZerarTeste();
            Tema.Iniciar();
            Carregar();
            Mensagens.Aviso("Base de teste zerada");
        }

        private void AtivarPin()
        {
            var janela = new Views.PinWindow(Views.PinWindow.ModoDefinir) { Owner = System.Windows.Application.Current.MainWindow };
            if (janela.ShowDialog() == true)
            {
                PinAtivo = true;
                OnPropertyChanged(nameof(PinAtivo));
                Mensagens.Aviso("PIN ativado");
            }
        }

        private void RemoverPin()
        {
            if (!Mensagens.Confirmar("O programa vai abrir sem pedir senha.", "Remover PIN", "Remover")) return;
            SegurancaServico.RemoverPin();
            PinAtivo = false;
            OnPropertyChanged(nameof(PinAtivo));
            Mensagens.Aviso("PIN removido");
        }
    }

    public class OpcaoTema : Opcao
    {
        public OpcaoTema(string valor, string texto, string fundo, string lateral, string cartao, string linha) : base(valor, texto)
        {
            Fundo = fundo;
            Lateral = lateral;
            Cartao = cartao;
            Linha = linha;
        }

        public string Fundo { get; }
        public string Lateral { get; }
        public string Cartao { get; }
        public string Linha { get; }
    }

    public class ComputadorSync
    {
        public ComputadorSync(string nome, bool este)
        {
            Nome = nome;
            Este = este;
        }

        public string Nome { get; }
        public bool Este { get; }
        public bool PodeRemover => !Este;
        public string Texto => Este ? Nome + " (este computador)" : Nome;
    }
}
