using ControleFinanceiro.Infra;

namespace ControleFinanceiro.Repositorios
{
    /// <summary>Somas para o relatório anual (só lançamentos efetivados; parcelas de cartão contam no mês da fatura).</summary>
    public static class RelatorioRepo
    {
        /// <summary>Total por categoria e por mês (índice 0 = janeiro). Chave 0 = sem categoria.</summary>
        public static Dictionary<int, decimal[]> PorCategoriaMes(string tipo, DateTime de, DateTime ate)
        {
            var dic = new Dictionary<int, decimal[]>();
            void Somar(int cat, int mes, decimal v)
            {
                if (!dic.TryGetValue(cat, out var meses)) dic[cat] = meses = new decimal[12];
                meses[mes - 1] += v;
            }

            foreach (var (cat, mes, v) in Db.Consultar(@"
SELECT COALESCE(categoria_id, 0) AS cat, CAST(substr(data, 6, 2) AS INTEGER) AS mes, SUM(valor) AS v
FROM lancamentos
WHERE tipo = @t AND efetivado = 1 AND data BETWEEN @de AND @ate
GROUP BY cat, mes;",
                         r => (r.Int("cat"), r.Int("mes"), r.Reais("v")),
                         ("@t", tipo), ("@de", Db.Data(de)), ("@ate", Db.Data(ate))))
                Somar(cat, mes, v);

            if (tipo == "D")
                foreach (var (cat, mes, v) in Db.Consultar(@"
SELECT COALESCE(cc.categoria_id, 0) AS cat, CAST(substr(p.fatura, 6, 2) AS INTEGER) AS mes, SUM(p.valor) AS v
FROM cartao_parcelas p JOIN cartao_compras cc ON cc.id = p.compra_id
WHERE (p.fatura || '-01') BETWEEN @de AND @ate
GROUP BY cat, mes;",
                             r => (r.Int("cat"), r.Int("mes"), r.Reais("v")),
                             ("@de", Db.Data(de)), ("@ate", Db.Data(ate))))
                    Somar(cat, mes, v);

            return dic;
        }

        /// <summary>Anos que têm algum lançamento ou parcela, do mais recente para o mais antigo (sempre inclui o ano atual).</summary>
        public static List<int> Anos()
        {
            var anos = new HashSet<int> { DateTime.Today.Year };
            foreach (var a in Db.Consultar(@"
SELECT DISTINCT CAST(substr(data, 1, 4) AS INTEGER) AS ano FROM lancamentos
UNION SELECT DISTINCT CAST(substr(fatura, 1, 4) AS INTEGER) FROM cartao_parcelas;", r => r.Int("ano")))
                if (a > 1990 && a <= DateTime.Today.Year) anos.Add(a);
            return anos.OrderByDescending(a => a).ToList();
        }
    }
}
