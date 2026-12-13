using System.Globalization;
using ControleFinanceiro.Infra;

namespace ControleFinanceiro.Repositorios
{
    /// <summary>Preferências guardadas no próprio banco (tema, juros padrão, backup...).</summary>
    public static class ConfigRepo
    {
        public static string Ler(string chave, string padrao = null)
        {
            object v = Db.Escalar("SELECT valor FROM config WHERE chave = @k;", ("@k", chave));
            return v == null ? padrao : Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        public static decimal LerDecimal(string chave, decimal padrao)
        {
            string s = Ler(chave);
            return decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal v) ? v : padrao;
        }

        public static bool LerBool(string chave, bool padrao) => Ler(chave, padrao ? "1" : "0") == "1";

        public static void Gravar(string chave, string valor) =>
            Db.Executar("INSERT OR REPLACE INTO config (chave, valor) VALUES (@k, @v);", ("@k", chave), ("@v", valor));

        public static void GravarDecimal(string chave, decimal valor) => Gravar(chave, Db.Dec(valor));

        public static void GravarBool(string chave, bool valor) => Gravar(chave, valor ? "1" : "0");
    }
}
