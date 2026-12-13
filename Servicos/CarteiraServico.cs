using ControleFinanceiro.Modelos;
using ControleFinanceiro.Repositorios;

namespace ControleFinanceiro.Servicos
{
    /// <summary>Cálculos da carteira de investimentos e do patrimônio total.</summary>
    public static class CarteiraServico
    {
        public class PosicaoAcao
        {
            public string Ticker { get; set; }
            public decimal Quantidade { get; set; }
            public decimal Custo { get; set; }
            public decimal LucroRealizado { get; set; }
            public decimal PrecoMedio => Quantidade > 0 ? Custo / Quantidade : 0m;
            public decimal? Cotacao { get; set; }
            public string Nome { get; set; }
            public decimal ValorAtual => Cotacao.HasValue ? Quantidade * Cotacao.Value : Custo;
            public decimal Resultado => ValorAtual - Custo;

            /// <summary>FIIs na B3 terminam em 11 (ex.: MXRF11). Units de ações também, mas são raras.</summary>
            public bool EhFii => Ticker != null && Ticker.EndsWith("11", StringComparison.Ordinal) &&
                                 (Nome == null || Nome.Contains("Fundo", StringComparison.OrdinalIgnoreCase) ||
                                  Nome.Contains("FII", StringComparison.OrdinalIgnoreCase) ||
                                  Nome.Contains("Imobili", StringComparison.OrdinalIgnoreCase) ||
                                  Nome == Ticker);
        }

        /// <summary>Posição de cada ativo pelo custo médio (mesma regra das moedas digitais).</summary>
        public static List<PosicaoAcao> PosicoesAcoes(IEnumerable<AcaoTransacao> transacoes)
        {
            var cotacoes = AcoesRepo.Cotacoes();
            var mapa = new Dictionary<string, PosicaoAcao>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in transacoes.OrderBy(x => x.Data).ThenBy(x => x.Id))
            {
                if (!mapa.TryGetValue(t.Ticker, out var p))
                {
                    p = new PosicaoAcao { Ticker = t.Ticker };
                    if (cotacoes.TryGetValue(t.Ticker, out var c)) { p.Cotacao = c.Preco; p.Nome = c.Nome; }
                    mapa[t.Ticker] = p;
                }
                if (t.Tipo == "C")
                {
                    p.Quantidade += t.Quantidade;
                    p.Custo += t.Total;
                }
                else
                {
                    decimal qtd = Math.Min(t.Quantidade, p.Quantidade);
                    decimal custoSaida = p.PrecoMedio * qtd;
                    decimal recebidoProporcional = t.Quantidade > 0 ? t.Total * (qtd / t.Quantidade) : 0m;
                    p.LucroRealizado += recebidoProporcional - custoSaida;
                    p.Custo -= custoSaida;
                    p.Quantidade -= qtd;
                    if (p.Quantidade <= 0m) { p.Quantidade = 0m; p.Custo = 0m; }
                }
            }
            return mapa.Values.ToList();
        }

        public class Patrimonio
        {
            public decimal Contas { get; set; }
            public decimal RendaFixa { get; set; }
            public decimal Acoes { get; set; }
            public decimal Cripto { get; set; }
            public decimal Total => Contas + RendaFixa + Acoes + Cripto;
        }

        public static Patrimonio CalcularPatrimonio()
        {
            var contas = ContaBancariaRepo.Listar();
            var saldos = ContaBancariaRepo.Saldos();
            decimal emContas = contas.Sum(c => saldos.TryGetValue(c.Id, out var s) ? s : c.SaldoInicial);

            decimal rf = RendaFixaRepo.Listar().Sum(i => i.ValorAtual);
            decimal acoes = PosicoesAcoes(AcoesRepo.Transacoes()).Where(p => p.Quantidade > 0).Sum(p => p.ValorAtual);

            var ativos = CriptoRepo.Ativos();
            decimal cripto = Calculos.Posicoes(ativos, CriptoRepo.Transacoes()).Values
                .Where(p => p.Quantidade > 0)
                .Sum(p => p.Ativo.Cotacao.HasValue ? p.Quantidade * p.Ativo.Cotacao.Value : p.Custo);

            return new Patrimonio { Contas = emContas, RendaFixa = rf, Acoes = acoes, Cripto = cripto };
        }
    }
}
