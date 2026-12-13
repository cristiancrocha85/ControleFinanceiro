using System.Windows;
using ControleFinanceiro.Views;

namespace ControleFinanceiro.Infra
{
    /// <summary>
    /// Avisos e confirmações com o visual do programa (janela DialogoWindow),
    /// e o aviso rápido que aparece no canto da janela ("Salvo!").
    /// </summary>
    public static class Mensagens
    {
        /// <summary>Preenchido pela janela principal para mostrar avisos rápidos.</summary>
        public static Action<string> AoAvisar;

        public enum Resposta { Primeira, Segunda, Cancelar }

        public static void Aviso(string texto) => AoAvisar?.Invoke(texto);

        public static void Erro(Exception ex) =>
            Mostrar("Algo deu errado", ex.Message, DialogoWindow.Tipo.Erro, new[] { "Fechar" }, 0);

        public static void Atencao(string texto, string titulo = "Atenção") =>
            Mostrar(titulo, texto, DialogoWindow.Tipo.Atencao, new[] { "Entendi" }, 0);

        /// <summary>Pergunta sim/não. Com perigo = true o botão de confirmar fica vermelho.</summary>
        public static bool Confirmar(string texto, string titulo = "Confirmar", string confirmar = "Confirmar",
                                     string cancelar = "Cancelar", bool perigo = false)
        {
            var tipo = perigo ? DialogoWindow.Tipo.Perigo : DialogoWindow.Tipo.Pergunta;
            return Mostrar(titulo, texto, tipo, new[] { cancelar, confirmar }, 0) == 1;
        }

        /// <summary>Atalho para confirmar uma exclusão (botão vermelho "Excluir").</summary>
        public static bool ConfirmarExclusao(string texto, string titulo = "Excluir") =>
            Confirmar(texto, titulo, "Excluir", "Cancelar", perigo: true);

        /// <summary>Pergunta com duas opções além de "Cancelar".</summary>
        public static Resposta Perguntar(string texto, string titulo, string primeira, string segunda, bool perigo = false)
        {
            var tipo = perigo ? DialogoWindow.Tipo.Perigo : DialogoWindow.Tipo.Pergunta;
            int escolha = Mostrar(titulo, texto, tipo, new[] { "Cancelar", segunda, primeira }, 0);
            return escolha == 2 ? Resposta.Primeira : escolha == 1 ? Resposta.Segunda : Resposta.Cancelar;
        }

        private static int Mostrar(string titulo, string texto, DialogoWindow.Tipo tipo, string[] botoes, int indiceCancelar)
        {
            var dono = Application.Current?.MainWindow;
            var janela = new DialogoWindow(titulo, texto, tipo, botoes, indiceCancelar);
            if (dono != null && dono.IsVisible && !ReferenceEquals(dono, janela))
                janela.Owner = dono;
            else
                janela.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            janela.ShowDialog();
            return janela.Escolha < 0 ? indiceCancelar : janela.Escolha;
        }
    }
}
