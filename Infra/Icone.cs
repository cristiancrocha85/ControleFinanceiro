using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ControleFinanceiro.Infra
{
    /// <summary>Ícone de traço desenhado numa área de 24x24, na cor do texto ao redor.</summary>
    public class Icone : Control
    {
        static Icone()
        {
            FocusableProperty.OverrideMetadata(typeof(Icone), new FrameworkPropertyMetadata(false));
            IsTabStopProperty.OverrideMetadata(typeof(Icone), new FrameworkPropertyMetadata(false));
        }

        public static readonly DependencyProperty DadosProperty =
            DependencyProperty.Register(nameof(Dados), typeof(Geometry), typeof(Icone), new PropertyMetadata(null));

        public Geometry Dados
        {
            get => (Geometry)GetValue(DadosProperty);
            set => SetValue(DadosProperty, value);
        }
    }
}
