using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using ControleFinanceiro.Repositorios;

namespace ControleFinanceiro.Infra
{
    /// <summary>
    /// Troca entre tema escuro, claro ou "Automático" (segue o Windows), com o programa aberto.
    /// A escolha fica salva na tabela config.
    /// </summary>
    public static class Tema
    {
        public const string Escuro = "escuro";
        public const string Claro = "claro";
        public const string Sistema = "sistema";

        private static bool _inscrito;

        public static string Escolha { get; private set; } = Escuro;
        public static bool EscuroAtivo { get; private set; } = true;

        public static event Action Mudou;

        public static void Iniciar()
        {
            Aplicar(ConfigRepo.Ler("tema", Escuro), salvar: false);
            if (!_inscrito)
            {
                SystemEvents.UserPreferenceChanged += (_, __) =>
                {
                    if (Escolha == Sistema)
                        Application.Current?.Dispatcher.Invoke(() => Aplicar(Sistema, salvar: false));
                };
                _inscrito = true;
            }
        }

        public static void Aplicar(string escolha, bool salvar = true)
        {
            if (escolha != Claro && escolha != Sistema) escolha = Escuro;
            Escolha = escolha;
            EscuroAtivo = escolha == Sistema ? WindowsUsaTemaEscuro() : escolha == Escuro;

            var dicionarios = Application.Current.Resources.MergedDictionaries;
            var novo = new ResourceDictionary
            {
                Source = new Uri(EscuroAtivo ? "/Temas/Escuro.xaml" : "/Temas/Claro.xaml", UriKind.Relative)
            };

            int indice = -1;
            for (int i = 0; i < dicionarios.Count; i++)
            {
                string fonte = dicionarios[i].Source?.OriginalString ?? "";
                if (fonte.EndsWith("Escuro.xaml", StringComparison.OrdinalIgnoreCase) ||
                    fonte.EndsWith("Claro.xaml", StringComparison.OrdinalIgnoreCase))
                {
                    indice = i;
                    break;
                }
            }

            if (indice >= 0) dicionarios[indice] = novo;
            else dicionarios.Insert(0, novo);

            foreach (Window janela in Application.Current.Windows)
                AjustarBarraDeTitulo(janela);

            if (salvar) ConfigRepo.Gravar("tema", escolha);
            Mudou?.Invoke();
        }

        private static bool WindowsUsaTemaEscuro()
        {
            try
            {
                using var chave = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                object valor = chave?.GetValue("AppsUseLightTheme");
                return valor is int i && i == 0;
            }
            catch
            {
                return false;
            }
        }

        // ---- Barra de título escura/clara (Windows 10 20H1+ e Windows 11)

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void AjustarBarraDeTitulo(Window janela)
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(janela).Handle;
                if (hwnd == IntPtr.Zero) return;
                int escuro = EscuroAtivo ? 1 : 0;
                DwmSetWindowAttribute(hwnd, 20, ref escuro, sizeof(int));
            }
            catch
            {
                // Versões antigas do Windows não têm esse recurso — sem problema.
            }
        }
    }
}
