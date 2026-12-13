using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ControleFinanceiro.Infra
{
    /// <summary>
    /// Campo de dinheiro "de caixa eletrônico": o usuário digita só números e as casas decimais
    /// se preenchem sozinhas. Digitar 1, 2, 5, 0 mostra 0,01 → 0,12 → 1,25 → 12,50.
    /// Backspace apaga o último número, Delete limpa, "-" troca o sinal (se permitido).
    /// Uso no XAML: infra:CampoDinheiro.Ativo="True" (já vem no estilo CampoValor).
    /// </summary>
    public static class CampoDinheiro
    {
        private const int MaxDigitos = 13; // até 99.999.999.999,99

        public static readonly DependencyProperty AtivoProperty = DependencyProperty.RegisterAttached(
            "Ativo", typeof(bool), typeof(CampoDinheiro), new PropertyMetadata(false, AoMudarAtivo));

        public static bool GetAtivo(DependencyObject o) => (bool)o.GetValue(AtivoProperty);
        public static void SetAtivo(DependencyObject o, bool v) => o.SetValue(AtivoProperty, v);

        /// <summary>Permite valores negativos (ex.: saldo inicial de conta no vermelho).</summary>
        public static readonly DependencyProperty PermiteNegativoProperty = DependencyProperty.RegisterAttached(
            "PermiteNegativo", typeof(bool), typeof(CampoDinheiro), new PropertyMetadata(false));

        public static bool GetPermiteNegativo(DependencyObject o) => (bool)o.GetValue(PermiteNegativoProperty);
        public static void SetPermiteNegativo(DependencyObject o, bool v) => o.SetValue(PermiteNegativoProperty, v);

        private static void AoMudarAtivo(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not TextBox tb) return;
            if ((bool)e.NewValue)
            {
                tb.PreviewTextInput += AoDigitar;
                tb.PreviewKeyDown += AoTecla;
                tb.LostKeyboardFocus += AoSair;
                tb.GotKeyboardFocus += AoEntrar;
                DataObject.AddPastingHandler(tb, AoColar);
                InputMethod.SetIsInputMethodEnabled(tb, false);
            }
            else
            {
                tb.PreviewTextInput -= AoDigitar;
                tb.PreviewKeyDown -= AoTecla;
                tb.LostKeyboardFocus -= AoSair;
                tb.GotKeyboardFocus -= AoEntrar;
                DataObject.RemovePastingHandler(tb, AoColar);
            }
        }

        // ------------------------------------------------------------ valor atual em centavos

        private static long Centavos(TextBox tb, out bool negativo)
        {
            negativo = false;
            // Se tudo estiver selecionado, digitar substitui o valor
            if (tb.SelectionLength > 0 && tb.SelectionLength >= tb.Text.Length) return 0;
            if (!Dinheiro.TentarLer(tb.Text, out decimal v)) return 0;
            negativo = v < 0;
            return (long)Math.Round(Math.Abs(v) * 100m, MidpointRounding.AwayFromZero);
        }

        private static void Mostrar(TextBox tb, long centavos, bool negativo)
        {
            string texto = centavos == 0 && !negativo ? "" : ((negativo ? -1m : 1m) * centavos / 100m).ToString("N2", Dinheiro.PtBr);
            if (centavos == 0 && negativo) texto = "-";
            tb.Text = texto;
            tb.CaretIndex = texto.Length;
            tb.SelectionLength = 0;
        }

        // ------------------------------------------------------------ eventos

        private static void AoDigitar(object sender, TextCompositionEventArgs e)
        {
            var tb = (TextBox)sender;
            e.Handled = true;
            if (tb.IsReadOnly || string.IsNullOrEmpty(e.Text)) return;

            long c = Centavos(tb, out bool neg);
            foreach (char ch in e.Text)
            {
                if (ch >= '0' && ch <= '9')
                {
                    if (c.ToString().Length >= MaxDigitos) break;
                    c = c * 10 + (ch - '0');
                }
                else if (ch == '-' && GetPermiteNegativo(tb))
                    neg = !neg;
                // vírgula, ponto, letras etc. são ignorados: as casas decimais são automáticas
            }
            Mostrar(tb, c, neg);
        }

        private static void AoTecla(object sender, KeyEventArgs e)
        {
            var tb = (TextBox)sender;
            if (tb.IsReadOnly) return;
            switch (e.Key)
            {
                case Key.Back:
                {
                    e.Handled = true;
                    long c = Centavos(tb, out bool neg);
                    if (c == 0) neg = false;
                    Mostrar(tb, c / 10, neg && c / 10 > 0);
                    break;
                }
                case Key.Delete:
                    e.Handled = true;
                    Mostrar(tb, 0, false);
                    break;
                case Key.Space:
                    e.Handled = true;
                    break;
                case Key.Subtract:
                case Key.OemMinus:
                    if (!GetPermiteNegativo(tb)) e.Handled = true;
                    break;
            }
        }

        private static void AoColar(object sender, DataObjectPastingEventArgs e)
        {
            var tb = (TextBox)sender;
            e.CancelCommand();
            if (e.DataObject.GetData(DataFormats.UnicodeText) is not string colado) return;
            colado = colado.Replace("R$", "").Trim();
            if (!Dinheiro.TentarLer(colado, out decimal v)) return;
            if (v < 0 && !GetPermiteNegativo(tb)) v = -v;
            Mostrar(tb, (long)Math.Round(Math.Abs(v) * 100m, MidpointRounding.AwayFromZero), v < 0);
        }

        private static void AoEntrar(object sender, KeyboardFocusChangedEventArgs e)
        {
            var tb = (TextBox)sender;
            // Cursor sempre no fim, que é onde os números entram
            tb.Dispatcher.BeginInvoke(new Action(() => { tb.CaretIndex = tb.Text.Length; }));
        }

        private static void AoSair(object sender, KeyboardFocusChangedEventArgs e)
        {
            var tb = (TextBox)sender;
            // Valores vindos de outro lugar (ex.: "1299") ganham o formato com 2 casas
            if (tb.Text == "-") { tb.Text = ""; return; }
            if (!string.IsNullOrWhiteSpace(tb.Text) && Dinheiro.TentarLer(tb.Text, out decimal v))
            {
                string f = v.ToString("N2", Dinheiro.PtBr);
                if (f != tb.Text) tb.Text = f;
            }
        }
    }
}
