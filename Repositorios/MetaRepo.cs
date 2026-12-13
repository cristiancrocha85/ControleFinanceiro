using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;

namespace ControleFinanceiro.Repositorios
{
    public static class MetaRepo
    {
        public static readonly string[] Cores = { "#3DCB8E", "#6E9BFF", "#B78CFF", "#F5B33F", "#FF7A7A", "#3CC6D9", "#FF9F5A", "#E36FC7" };

        /// <summary>Metas ativas com o quanto já foi guardado. "mes" define o que conta como "guardado este mês".</summary>
        public static List<Meta> Listar(DateTime mes)
        {
            var de = new DateTime(mes.Year, mes.Month, 1);
            var ate = de.AddMonths(1).AddDays(-1);
            return Db.Consultar(@"
SELECT m.id, m.nome, m.alvo, m.prazo, m.cor, m.investimento_id, m.criada_em,
       i.nome AS inv_nome, i.instituicao AS inv_inst, i.valor_atual AS inv_valor,
       (SELECT COALESCE(SUM(valor), 0) FROM metas_mov WHERE meta_id = m.id) AS manual,
       (SELECT COALESCE(SUM(valor), 0) FROM metas_mov WHERE meta_id = m.id AND data BETWEEN @de AND @ate) AS manual_mes,
       (SELECT COALESCE(SUM(CASE tipo WHEN 'A' THEN valor ELSE -valor END), 0) FROM investimentos_mov
         WHERE investimento_id = m.investimento_id AND data BETWEEN @de AND @ate) AS inv_mes
FROM metas m
LEFT JOIN investimentos i ON i.id = m.investimento_id
WHERE m.arquivada = 0
ORDER BY m.prazo IS NULL, m.prazo, m.nome;",
                r =>
                {
                    bool ligada = r.IntN("investimento_id").HasValue && r.Str("inv_nome") != null;
                    string inst = r.Str("inv_inst");
                    return new Meta
                    {
                        Id = r.Int("id"),
                        Nome = r.Str("nome"),
                        Alvo = r.Reais("alvo"),
                        Prazo = r.DataN("prazo"),
                        Cor = r.Str("cor"),
                        InvestimentoId = ligada ? r.IntN("investimento_id") : null,
                        CriadaEm = r.Data("criada_em"),
                        InvestimentoNome = ligada ? (string.IsNullOrWhiteSpace(inst) ? r.Str("inv_nome") : $"{r.Str("inv_nome")} · {inst}") : null,
                        Guardado = ligada ? r.Reais("inv_valor") : r.Reais("manual"),
                        GuardadoNoMes = ligada ? r.Reais("inv_mes") : r.Reais("manual_mes")
                    };
                },
                ("@de", Db.Data(de)), ("@ate", Db.Data(ate)));
        }

        public static void Salvar(Meta m)
        {
            if (string.IsNullOrWhiteSpace(m.Nome)) throw new InvalidOperationException("Dê um nome para a meta.");
            if (m.Alvo <= 0) throw new InvalidOperationException("Informe quanto você quer juntar.");
            var p = new (string, object)[]
            {
                ("@id", m.Id), ("@n", m.Nome.Trim()), ("@a", Dinheiro.ParaCentavos(m.Alvo)),
                ("@p", m.Prazo.HasValue ? Db.Data(m.Prazo.Value) : null), ("@c", m.Cor),
                ("@i", Db.IdOuNulo(m.InvestimentoId)), ("@cr", Db.Data(m.CriadaEm))
            };
            if (m.Id > 0)
                Db.Executar("UPDATE metas SET nome=@n, alvo=@a, prazo=@p, cor=@c, investimento_id=@i WHERE id=@id;", p);
            else
                m.Id = (int)Db.Inserir("INSERT INTO metas (nome, alvo, prazo, cor, investimento_id, criada_em) VALUES (@n, @a, @p, @c, @i, @cr);", p);
        }

        public static void Excluir(int id) => Db.Executar("DELETE FROM metas WHERE id=@id;", ("@id", id));

        /// <summary>Guarda (valor positivo) ou retira (negativo) dinheiro de uma meta registrada à mão.</summary>
        public static void Movimentar(int metaId, decimal valor, DateTime data) =>
            Db.Executar("INSERT INTO metas_mov (meta_id, data, valor) VALUES (@m, @d, @v);",
                ("@m", metaId), ("@d", Db.Data(data)), ("@v", Dinheiro.ParaCentavos(valor)));

        public static string ProximaCor()
        {
            var usadas = Db.Consultar("SELECT cor FROM metas WHERE arquivada = 0;", r => r.Str("cor"));
            return Cores.FirstOrDefault(c => !usadas.Contains(c)) ?? Cores[usadas.Count % Cores.Length];
        }
    }
}
