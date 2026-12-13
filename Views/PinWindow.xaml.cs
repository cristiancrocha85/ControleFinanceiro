using System.Windows;
using System.Windows.Input;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Servicos;

namespace ControleFinanceiro.Views
{
    /// <summary>Janela do PIN: pede o PIN ao abrir o programa, ou define um novo PIN.</summary>
    public partial class PinWindow : Window
    {
        public const string ModoConferir = "conferir";
        public const string ModoDefinir = "definir";

        private readonly string _modo;
        private int _tentativas;

        public PinWindow(string modo)
        {
            InitializeComponent();
            _modo = modo;
            Title = Ambiente.TituloJanela;

            if (modo == ModoDefinir)
            {
                Titulo.Text = "Criar PIN de acesso";
                Explicacao.Text = "Use pelo menos 4 números. O PIN será pedido sempre que o programa abrir.";
                PainelConfirmar.Visibility = Visibility.Visible;
                BotaoOk.Content = "Salvar PIN";
            }

            SourceInitialized += (_, __) => Tema.AjustarBarraDeTitulo(this);
            Loaded += (_, __) => Pin1.Focus();
        }

        private void AoTeclar(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) Confirmar(sender, e);
        }

        private void Confirmar(object sender, RoutedEventArgs e)
        {
            Erro.Visibility = Visibility.Collapsed;

            if (_modo == ModoDefinir)
            {
                if (Pin1.Password != Pin2.Password)
                {
                    MostrarErro("Os dois PINs não são iguais.");
                    return;
                }
                try
                {
                    SegurancaServico.DefinirPin(Pin1.Password);
                    DialogResult = true;
                }
                catch (Exception ex)
                {
                    MostrarErro(ex.Message);
                }
                return;
            }

            if (SegurancaServico.Conferir(Pin1.Password))
            {
                DialogResult = true;
                return;
            }

            _tentativas++;
            Pin1.Clear();
            MostrarErro(_tentativas >= 3
                ? "PIN incorreto. Se você esqueceu o PIN, veja no LEIA-ME como redefinir."
                : "PIN incorreto.");
        }

        private void MostrarErro(string texto)
        {
            Erro.Text = texto;
            Erro.Visibility = Visibility.Visible;
        }

        private void Cancelar(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
