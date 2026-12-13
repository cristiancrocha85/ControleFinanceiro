using System.IO;
namespace ControleFinanceiro.Infra
{
    /// <summary>
    /// Define se o programa está rodando como Teste ou Oficial.
    /// A escolha é feita na compilação (configuração "Teste" ou "Oficial" no Visual Studio),
    /// então é impossível o executável oficial abrir a base de teste ou vice-versa.
    /// </summary>
    public static class Ambiente
    {
#if TESTE
        public const bool EhTeste = true;
#else
        public const bool EhTeste = false;
#endif
        public static bool EhOficial => !EhTeste;

        public static string Nome => EhTeste ? "Teste" : "Oficial";

        public static string PastaDados
        {
            get
            {
                string pasta = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ControleFinanceiro");
                Directory.CreateDirectory(pasta);
                return pasta;
            }
        }

        public static string NomeArquivoBanco => EhTeste ? "financeiro_teste.db" : "financeiro.db";

        public static string CaminhoBanco => Path.Combine(PastaDados, NomeArquivoBanco);

        /// <summary>Caminho do banco oficial (usado pelo teste para copiar os dados reais).</summary>
        public static string CaminhoBancoOficial => Path.Combine(PastaDados, "financeiro.db");

        public static string PastaBackupPadrao
        {
            get
            {
                string pasta = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "ControleFinanceiro", "Backups", EhTeste ? "Teste" : "Oficial");
                return pasta;
            }
        }

        public static string TituloJanela => EhTeste ? "Controle Financeiro — TESTE" : "Controle Financeiro";
    }
}
