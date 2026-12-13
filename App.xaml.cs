using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Repositorios;
using ControleFinanceiro.Servicos;
using ControleFinanceiro.Views;

namespace ControleFinanceiro
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Datas, números e moeda sempre no padrão brasileiro
            var ptBr = new CultureInfo("pt-BR");
            CultureInfo.DefaultThreadCurrentCulture = ptBr;
            CultureInfo.DefaultThreadCurrentUICulture = ptBr;
            Thread.CurrentThread.CurrentCulture = ptBr;
            Thread.CurrentThread.CurrentUICulture = ptBr;
            FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
                new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(ptBr.IetfLanguageTag)));

            DispatcherUnhandledException += AoErroNaoTratado;

            // Sincronização pelo OneDrive/Dropbox (Servicos/SincronizacaoServico.cs): pergunta na primeira vez
            // e traz as alterações de outro computador ANTES de abrir o banco.
            try
            {
                if (File.Exists(Ambiente.CaminhoBanco)) Tema.Iniciar(); // só para os avisos já saírem com o tema escolhido
            }
            catch { }
            try
            {
                SincronizacaoServico.OferecerNaPrimeiraVez();
                SincronizacaoServico.AoAbrir();
            }
            catch (Exception ex)
            {
                Mensagens.Atencao("Não foi possível sincronizar com a nuvem. O programa vai usar os dados deste computador.\n\n" + ex.Message,
                    "Sincronização");
            }

            try
            {
                Db.Inicializar();
                Tema.Iniciar();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Não foi possível abrir o banco de dados:\n\n" + ex.Message, "Controle Financeiro",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
                return;
            }

            if (SegurancaServico.PinAtivo)
            {
                var pin = new PinWindow(PinWindow.ModoConferir);
                if (pin.ShowDialog() != true)
                {
                    Shutdown(0);
                    return;
                }
            }

            var janela = new ControleFinanceiro.Views.MainWindow();
            MainWindow = janela;
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            janela.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try
            {
                // App do celular: importa o que chegou e atualiza o resumo.json com os saldos finais do dia
                MonitorCelular.Parar();
                try { if (AppCelularServico.Ligado) AppCelularServico.Sincronizar(); } catch { }

                // Backup automático e, com a sincronização ligada, envio da cópia para o OneDrive/Dropbox
                SincronizacaoServico.AoFechar(() =>
                {
                    if (File.Exists(Ambiente.CaminhoBanco) && ConfigRepo.LerBool("backup_ao_fechar", true))
                        BackupServico.Fazer();
                });
            }
            catch
            {
                // Falha no backup ou no envio não deve impedir o programa de fechar.
            }
            base.OnExit(e);
        }

        private void AoErroNaoTratado(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            Mensagens.Erro(e.Exception);
            e.Handled = true;
        }
    }
}
