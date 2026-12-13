using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Servicos;

namespace ControleFinanceiro.Views
{
    /// <summary>Avisos do dia, mostrados ao abrir o programa (contas vencendo, faturas, aplicações, metas).</summary>
    public partial class AvisosWindow : Window
    {
        /// <summary>Tela escolhida pelo usuário ao clicar num aviso (null = só fechou).</summary>
        public string PaginaEscolhida { get; private set; }

        public AvisosWindow(List<AvisoDia> avisos)
        {
            InitializeComponent();
            int hora = DateTime.Now.Hour;
            string saudacao = hora < 12 ? "Bom dia!" : hora < 18 ? "Boa tarde!" : "Boa noite!";
            Saudacao.Text = avisos.Count == 1 ? $"{saudacao} Um aviso para hoje" : $"{saudacao} Alguns avisos para hoje";
            string data = DateTime.Today.ToString("dddd, d 'de' MMMM", Dinheiro.PtBr);
            Hoje.Text = char.ToUpper(data[0], Dinheiro.PtBr) + data.Substring(1);
            Lista.ItemsSource = avisos;
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Fechar(); };
        }

        /// <summary>Mostra a janela se houver algo a avisar hoje. Devolve a tela que o usuário quer abrir.</summary>
        public static string MostrarSeHouver(Window dono)
        {
            if (!AvisoServico.Ligado || AvisoServico.OcultoHoje) return null;
            var avisos = AvisoServico.Gerar();
            if (avisos.Count == 0) return null;
            var janela = new AvisosWindow(avisos) { Owner = dono };
            janela.ShowDialog();
            return janela.PaginaEscolhida;
        }

        private void Fechar()
        {
            if (NaoMostrar.IsChecked == true) AvisoServico.OcultarHoje();
            Close();
        }

        private void AoFechar(object sender, RoutedEventArgs e) => Fechar();

        private void AoAbrirPagina(object sender, RoutedEventArgs e)
        {
            PaginaEscolhida = (sender as Button)?.Tag as string;
            Fechar();
        }

        private void AoArrastar(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }
    }
}
