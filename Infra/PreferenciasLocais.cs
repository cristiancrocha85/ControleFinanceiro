using System.IO;

namespace ControleFinanceiro.Infra
{
    /// <summary>
    /// Preferências DESTE computador, guardadas fora do banco (o banco pode ser sincronizado
    /// com outros computadores; estas não). Arquivo: %LocalAppData%\ControleFinanceiro\preferencias_oficial.txt
    /// </summary>
    public static class PreferenciasLocais
    {
        private static string Arquivo => Path.Combine(Ambiente.PastaDados, $"preferencias_{Ambiente.Nome.ToLowerInvariant()}.txt");

        private static Dictionary<string, string> Todas()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(Arquivo))
                    foreach (string linha in File.ReadAllLines(Arquivo))
                    {
                        int i = linha.IndexOf('=');
                        if (i > 0) d[linha.Substring(0, i).Trim()] = linha.Substring(i + 1).Trim();
                    }
            }
            catch { /* arquivo corrompido: começa do zero */ }
            return d;
        }

        public static string Ler(string chave, string padrao = "") =>
            Todas().TryGetValue(chave, out string v) ? v : padrao;

        public static void Gravar(string chave, string valor)
        {
            var d = Todas();
            d[chave] = valor ?? "";
            File.WriteAllLines(Arquivo, d.Select(kv => kv.Key + "=" + kv.Value));
        }
    }
}
