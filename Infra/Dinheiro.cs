using System.Globalization;

namespace ControleFinanceiro.Infra
{
    /// <summary>Conversão e formatação de valores. Todo dinheiro no programa é decimal (nunca double).</summary>
    public static class Dinheiro
    {
        public static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

        public static long ParaCentavos(decimal reais) => (long)Math.Round(reais * 100m, MidpointRounding.AwayFromZero);
        public static decimal DeCentavos(long centavos) => centavos / 100m;

        public static string Formatar(decimal v) => v.ToString("C2", PtBr);

        /// <summary>Formata com sinal: "+ R$ 10,00" / "− R$ 10,00".</summary>
        public static string ComSinal(decimal v)
        {
            if (v > 0) return "+ " + Formatar(v);
            if (v < 0) return "− " + Formatar(-v);
            return Formatar(0);
        }

        public static string Numero(decimal v, int casas) => v.ToString("N" + casas, PtBr);

        public static string Percentual(decimal fracao) => (fracao * 100m).ToString("N0", PtBr) + "%";

        /// <summary>
        /// Lê um valor digitado pelo usuário: aceita "1.234,56", "1234,56", "R$ 1.234,56", "1234".
        /// </summary>
        public static bool TentarLer(string texto, out decimal valor)
        {
            valor = 0m;
            if (string.IsNullOrWhiteSpace(texto)) return false;
            string limpo = texto.Replace("R$", "").Replace("US$", "").Replace("€", "").Replace("%", "").Trim();
            return decimal.TryParse(limpo, NumberStyles.Number, PtBr, out valor);
        }

        /// <summary>Como TentarLer, mas devolve 0 quando o texto é inválido.</summary>
        public static decimal LerOuZero(string texto) => TentarLer(texto, out decimal v) ? v : 0m;

        public static string NomeMes(int mes) => PtBr.DateTimeFormat.GetMonthName(mes) is string n && n.Length > 0
            ? char.ToUpper(n[0], PtBr) + n.Substring(1)
            : mes.ToString(CultureInfo.InvariantCulture);

        public static string NomeMesCurto(int mes)
        {
            string n = PtBr.DateTimeFormat.GetAbbreviatedMonthName(mes).Replace(".", "");
            return n.Length > 0 ? char.ToUpper(n[0], PtBr) + n.Substring(1) : n;
        }

        public static string MesAno(DateTime d) => NomeMes(d.Month) + " " + d.Year.ToString(CultureInfo.InvariantCulture);
    }
}
