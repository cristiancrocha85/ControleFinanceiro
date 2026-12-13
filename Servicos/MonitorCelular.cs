using System.IO;
using System.Windows.Threading;
using ControleFinanceiro.Infra;

namespace ControleFinanceiro.Servicos
{
    /// <summary>
    /// Enquanto o programa está aberto, vigia a pasta pendentes do app do celular: quando o Dropbox/OneDrive
    /// baixa um lançamento novo, importa sozinho alguns segundos depois e avisa a tela.
    /// Além do "vigia" do Windows, confere a pasta a cada minuto (a nuvem às vezes não dispara o aviso)
    /// e regrava o resumo.json a cada 15 minutos, para o celular ver os saldos do que foi lançado no PC.
    /// </summary>
    public static class MonitorCelular
    {
        /// <summary>Chamado na thread da tela depois de cada importação.</summary>
        public static Action<AppCelularServico.Resultado> AoImportar;

        private static FileSystemWatcher _vigia;
        private static DispatcherTimer _espera;   // junta vários arquivos chegando juntos numa importação só
        private static DispatcherTimer _relogio;  // conferência periódica
        private static DateTime _ultimoResumo = DateTime.Now;
        private static bool _rodando;

        public static void Iniciar()
        {
            Parar();
            if (!AppCelularServico.Ligado) return;

            _espera ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _espera.Tick -= AoEsperar;
            _espera.Tick += AoEsperar;

            _relogio ??= new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            _relogio.Tick -= AoRelogio;
            _relogio.Tick += AoRelogio;
            _relogio.Start();

            // Lançou, alterou ou excluiu algo no PC: manda o resumo novo para o celular alguns segundos depois
            Db.AoAlterar -= AoAlterarBanco;
            Db.AoAlterar += AoAlterarBanco;

            try
            {
                string pasta = Path.Combine(AppCelularServico.Pasta, "pendentes");
                Directory.CreateDirectory(pasta);
                _vigia = new FileSystemWatcher(pasta, "*.json") { IncludeSubdirectories = false, NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
                _vigia.Created += AoMudar;
                _vigia.Renamed += AoMudar;
                _vigia.Changed += AoMudar;
                _vigia.EnableRaisingEvents = true;
            }
            catch
            {
                _vigia = null; // sem acesso à pasta: fica só a conferência a cada minuto
            }
        }

        public static void Parar()
        {
            Db.AoAlterar -= AoAlterarBanco;
            _relogio?.Stop();
            _espera?.Stop();
            if (_vigia != null)
            {
                _vigia.EnableRaisingEvents = false;
                _vigia.Dispose();
                _vigia = null;
            }
        }

        private static void AoAlterarBanco()
        {
            if (AppCelularServico.Sincronizando) return;
            AoMudar(null, null);
        }

        // Vem de outra thread: reinicia a espera na thread da tela
        private static void AoMudar(object sender, FileSystemEventArgs e) =>
            System.Windows.Application.Current?.Dispatcher.InvokeAsync(() =>
            {
                _espera?.Stop();
                _espera?.Start();
            });

        private static async void AoEsperar(object sender, EventArgs e)
        {
            _espera.Stop();
            await SincronizarAsync();
        }

        private static async void AoRelogio(object sender, EventArgs e)
        {
            if (AppCelularServico.QuantosPendentes() > 0 || DateTime.Now - _ultimoResumo > TimeSpan.FromMinutes(15))
                await SincronizarAsync();
        }

        private static async Task SincronizarAsync()
        {
            if (_rodando || !AppCelularServico.Ligado) return;
            _rodando = true;
            try
            {
                var r = await AppCelularServico.SincronizarAsync();
                _ultimoResumo = DateTime.Now;
                if (r.Importados + r.Corrigidos + r.Erros > 0) AoImportar?.Invoke(r);
            }
            catch
            {
                // nuvem indisponível: tenta de novo no próximo minuto
            }
            finally
            {
                _rodando = false;
            }
        }
    }
}
