using ControleFinanceiro.Modelos;

namespace ControleFinanceiro.Servicos
{
    public static class Calculos
    {
        /// <summary>
        /// Multa e juros de uma conta atrasada.
        /// Multa: percentual único sobre o valor. Juros: percentual por dia de atraso (juros simples).
        /// </summary>
        public static (int Dias, decimal Multa, decimal Juros) Encargos(decimal valor, DateTime vencimento, DateTime pagamento,
                                                                       decimal multaPct, decimal jurosDiaPct)
        {
            int dias = Math.Max(0, (pagamento.Date - vencimento.Date).Days);
            if (dias == 0) return (0, 0m, 0m);
            decimal multa = Math.Round(valor * multaPct / 100m, 2, MidpointRounding.AwayFromZero);
            decimal juros = Math.Round(valor * jurosDiaPct / 100m * dias, 2, MidpointRounding.AwayFromZero);
            return (dias, multa, juros);
        }

        public class PosicaoCripto
        {
            public CriptoAtivo Ativo { get; set; }
            public decimal Quantidade { get; set; }
            public decimal Custo { get; set; }
            public decimal LucroRealizado { get; set; }
            public decimal PrecoMedio => Quantidade > 0 ? Custo / Quantidade : 0m;
        }

        /// <summary>
        /// Posição de cada moeda digital pelo custo médio:
        /// compras somam quantidade e custo (com taxa); vendas tiram quantidade ao preço médio e
        /// a diferença vira lucro (ou prejuízo) realizado.
        /// </summary>
        public static Dictionary<int, PosicaoCripto> Posicoes(IEnumerable<CriptoAtivo> ativos, IEnumerable<CriptoTransacao> transacoes)
        {
            var mapa = ativos.ToDictionary(a => a.Id, a => new PosicaoCripto { Ativo = a });
            foreach (var t in transacoes.OrderBy(x => x.Data).ThenBy(x => x.Id))
            {
                if (!mapa.TryGetValue(t.AtivoId, out var p)) continue;
                if (t.Tipo == "C")
                {
                    p.Quantidade += t.Quantidade;
                    p.Custo += t.Quantidade * t.PrecoUnitario + t.Taxa;
                }
                else
                {
                    decimal qtd = Math.Min(t.Quantidade, p.Quantidade);
                    decimal custoSaida = p.PrecoMedio * qtd;
                    p.LucroRealizado += qtd * t.PrecoUnitario - t.Taxa - custoSaida;
                    p.Custo -= custoSaida;
                    p.Quantidade -= qtd;
                    if (p.Quantidade <= 0m)
                    {
                        p.Quantidade = 0m;
                        p.Custo = 0m;
                    }
                }
            }
            return mapa;
        }
    }
}
