using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ControleFinanceiro.Views
{
    /// <summary>
    /// Caixa de mensagem com o visual do programa (segue o tema claro/escuro).
    /// Use pela classe Infra.Mensagens, não diretamente.
    /// </summary>
    public partial class DialogoWindow : Window
    {
        public enum Tipo { Info, Atencao, Erro, Pergunta, Perigo }

        /// <summary>Índice do botão clicado (0 = primeiro da esquerda). -1 = fechou com Esc.</summary>
        public int Escolha { get; private set; } = -1;

        private int _indiceCancelar = -1;

        /// <param name="botoes">Textos dos botões, da esquerda para a direita. O último é o principal.</param>
        /// <param name="indiceCancelar">Botão escolhido quando o usuário aperta Esc.</param>
        public DialogoWindow(string titulo, string texto, Tipo tipo, string[] botoes, int indiceCancelar)
        {
            InitializeComponent();
            Titulo.Text = titulo;
            Texto.Text = texto;
            _indiceCancelar = indiceCancelar;

            AplicarTipo(tipo);
            CriarBotoes(botoes, tipo);

            PreviewKeyDown += AoTeclar;
        }

        private void AplicarTipo(Tipo tipo)
        {
            string icone, cor, fundo;
            switch (tipo)
            {
                case Tipo.Erro:
                    icone = "IcFechar"; cor = "Negativo"; fundo = "NegativoFundo"; break;
                case Tipo.Perigo:
                    icone = "IcLixeira"; cor = "Negativo"; fundo = "NegativoFundo"; break;
                case Tipo.Atencao:
                    icone = "IcAlerta"; cor = "Aviso"; fundo = "AvisoFundo"; break;
                case Tipo.Pergunta:
                    icone = "IcAlerta"; cor = "Destaque"; fundo = "DestaqueFundo"; break;
                default:
                    icone = "IcCheck"; cor = "Destaque"; fundo = "DestaqueFundo"; break;
            }
            Icone.Dados = (Geometry)FindResource(icone);
            Icone.SetResourceReference(ForegroundProperty, cor);
            FundoIcone.SetResourceReference(Border.BackgroundProperty, fundo);
        }

        private void CriarBotoes(string[] textos, Tipo tipo)
        {
            for (int i = 0; i < textos.Length; i++)
            {
                bool principal = i == textos.Length - 1;
                string estilo = !principal ? "BotaoSecundario" : (tipo == Tipo.Perigo ? "BotaoPerigoCheio" : "BotaoPrimario");
                int indice = i;
                var botao = new Button
                {
                    Content = textos[i],
                    Style = (Style)FindResource(estilo),
                    Margin = new Thickness(i == 0 ? 0 : 10, 0, 0, 0),
                    MinWidth = 96
                };
                botao.Click += (_, __) => Fechar(indice);
                Botoes.Children.Add(botao);
                if (principal) Loaded += (_, __) => botao.Focus();
            }
        }

        private void AoTeclar(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Fechar(_indiceCancelar);
                e.Handled = true;
            }
        }

        private void Fechar(int indice)
        {
            Escolha = indice;
            DialogResult = indice >= 0;
        }

        private void AoArrastar(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }
    }
}
