using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace ControleFinanceiro.Servicos
{
    /// <summary>
    /// Cotações pela internet. Sem conexão, os métodos devolvem null/vazio e o programa segue funcionando
    /// (o usuário pode digitar a cotação à mão; para cripto fica a última cotação salva).
    ///  • Moedas comuns (USD, EUR, GBP...): AwesomeAPI — a mesma que a versão antiga usava.
    ///  • Moedas digitais: CoinGecko (API pública, preço em reais).
    /// </summary>
    public static class CotacaoServico
    {
        private static readonly HttpClient Http = CriarCliente();

        private static HttpClient CriarCliente()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("ControleFinanceiro/2.0");
            c.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            return c;
        }

        /// <summary>Cotação de compra (bid) de uma moeda em reais. Ex.: "USD".</summary>
        public static async Task<decimal?> MoedaAsync(string codigo)
        {
            try
            {
                string url = $"https://economia.awesomeapi.com.br/json/last/{codigo.ToUpperInvariant()}-BRL";
                using var resp = await Http.GetAsync(url);
                if (!resp.IsSuccessStatusCode) return null;
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                string chave = codigo.ToUpperInvariant() + "BRL";
                if (!doc.RootElement.TryGetProperty(chave, out var item)) return null;
                string bid = item.GetProperty("bid").GetString();
                return decimal.TryParse(bid, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal v) ? v : null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Preço em reais de várias moedas digitais de uma vez (id do CoinGecko → preço).</summary>
        public static async Task<Dictionary<string, decimal>> CriptoAsync(IEnumerable<string> idsCoinGecko)
        {
            var resultado = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            var ids = idsCoinGecko.Where(i => !string.IsNullOrWhiteSpace(i)).Distinct().ToList();
            if (ids.Count == 0) return resultado;
            try
            {
                string url = "https://api.coingecko.com/api/v3/simple/price?vs_currencies=brl&ids=" +
                             Uri.EscapeDataString(string.Join(",", ids));
                using var resp = await Http.GetAsync(url);
                if (!resp.IsSuccessStatusCode) return resultado;
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                foreach (var moeda in doc.RootElement.EnumerateObject())
                {
                    if (moeda.Value.TryGetProperty("brl", out var brl) && brl.TryGetDecimal(out decimal preco))
                        resultado[moeda.Name] = preco;
                }
            }
            catch
            {
                // sem internet ou limite de consultas: devolve o que tiver
            }
            return resultado;
        }

        /// <summary>
        /// Cotação de ações e FIIs da B3 pela brapi.dev (ticker → preço e nome).
        /// Sem chave, a brapi só responde PETR4, VALE3, MGLU3 e ITUB4; com a chave gratuita
        /// (Configurações → Cotações da bolsa) responde qualquer ativo.
        /// Consulta um ativo por vez, para funcionar também no plano gratuito.
        /// </summary>
        public static async Task<Dictionary<string, (decimal Preco, string Nome)>> AcoesAsync(IEnumerable<string> tickers, string chave)
        {
            var resultado = new Dictionary<string, (decimal, string)>(StringComparer.OrdinalIgnoreCase);
            foreach (string tk in tickers.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim().ToUpperInvariant()).Distinct())
            {
                try
                {
                    using var req = new HttpRequestMessage(HttpMethod.Get, "https://brapi.dev/api/quote/" + Uri.EscapeDataString(tk));
                    if (!string.IsNullOrWhiteSpace(chave))
                        req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", chave.Trim());
                    using var resp = await Http.SendAsync(req);
                    if (!resp.IsSuccessStatusCode) continue;
                    using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                    if (!doc.RootElement.TryGetProperty("results", out var lista) || lista.ValueKind != JsonValueKind.Array) continue;
                    foreach (var item in lista.EnumerateArray())
                    {
                        if (!item.TryGetProperty("regularMarketPrice", out var preco) || preco.ValueKind != JsonValueKind.Number) continue;
                        string nome = item.TryGetProperty("longName", out var ln) && ln.ValueKind == JsonValueKind.String ? ln.GetString()
                                    : item.TryGetProperty("shortName", out var sn) && sn.ValueKind == JsonValueKind.String ? sn.GetString()
                                    : tk;
                        resultado[tk] = (preco.GetDecimal(), nome);
                    }
                }
                catch
                {
                    // sem internet, chave inválida ou limite: segue para o próximo
                }
            }
            return resultado;
        }
    }
}
