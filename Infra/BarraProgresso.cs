using System.Windows;
using System.Windows.Media;

namespace ControleFinanceiro.Infra
{
    /// <summary>
    /// Barra de progresso simples e arredondada (trilho + preenchimento), desenhada direto na tela.
    /// Substitui o ProgressBar do WPF, que dependia do modelo (template) para pintar o preenchimento.
    /// Uso: &lt;infra:BarraProgresso Percentual="{Binding Pct}" Preenchimento="{DynamicResource Negativo}"/&gt;
    /// </summary>
    public class BarraProgresso : FrameworkElement
    {
        public static readonly DependencyProperty PercentualProperty =
            DependencyProperty.Register(nameof(Percentual), typeof(double), typeof(BarraProgresso),
                new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty PreenchimentoProperty =
            DependencyProperty.Register(nameof(Preenchimento), typeof(Brush), typeof(BarraProgresso),
                new FrameworkPropertyMetadata(Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty TrilhoProperty =
            DependencyProperty.Register(nameof(Trilho), typeof(Brush), typeof(BarraProgresso),
                new FrameworkPropertyMetadata(Brushes.LightGray, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>De 0 a 100.</summary>
        public double Percentual
        {
            get => (double)GetValue(PercentualProperty);
            set => SetValue(PercentualProperty, value);
        }

        public Brush Preenchimento
        {
            get => (Brush)GetValue(PreenchimentoProperty);
            set => SetValue(PreenchimentoProperty, value);
        }

        public Brush Trilho
        {
            get => (Brush)GetValue(TrilhoProperty);
            set => SetValue(TrilhoProperty, value);
        }

        protected override Size MeasureOverride(Size availableSize) =>
            new Size(0, double.IsNaN(Height) ? 8 : Height);

        protected override void OnRender(DrawingContext dc)
        {
            double largura = ActualWidth, altura = ActualHeight;
            if (largura <= 0 || altura <= 0) return;
            double raio = altura / 2;

            dc.DrawRoundedRectangle(Trilho, null, new Rect(0, 0, largura, altura), raio, raio);

            double pct = double.IsNaN(Percentual) ? 0 : Math.Max(0, Math.Min(100, Percentual));
            if (pct <= 0) return;
            double preenchido = Math.Max(altura, largura * pct / 100.0); // nunca menor que um "pontinho" redondo
            dc.DrawRoundedRectangle(Preenchimento, null, new Rect(0, 0, preenchido, altura), raio, raio);
        }
    }
}
