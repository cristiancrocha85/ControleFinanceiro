using System.Data.SQLite;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;

namespace ControleFinanceiro.Repositorios
{
    public static class ContaBancariaRepo
    {
        private static ContaBancaria Mapear(SQLiteDataReader r) => new ContaBancaria
        {
            Id = r.Int("id"),
            Nome = r.Str("nome"),
            Tipo = r.Str("tipo"),
            SaldoInicial = r.Reais("saldo_inicial"),
            Ativa = r.Bool("ativa")
        };

        public static List<ContaBancaria> Listar(bool incluirArquivadas = false) =>
            Db.Consultar(
                "SELECT * FROM contas_bancarias " + (incluirArquivadas ? "" : "WHERE ativa = 1 ") + "ORDER BY ativa DESC, nome;",
                Mapear);

        public static void Salvar(ContaBancaria c)
        {
            if (string.IsNullOrWhiteSpace(c.Nome)) throw new InvalidOperationException("Informe o nome da conta.");

            var p = new (string, object)[]
            {
                ("@nome", c.Nome.Trim()), ("@tipo", c.Tipo), ("@saldo", Dinheiro.ParaCentavos(c.SaldoInicial)),
                ("@ativa", c.Ativa ? 1 : 0), ("@id", c.Id)
            };
            if (c.Id == 0)
                c.Id = (int)Db.Inserir("INSERT INTO contas_bancarias (nome, tipo, saldo_inicial, ativa) VALUES (@nome, @tipo, @saldo, @ativa);", p);
            else
                Db.Executar("UPDATE contas_bancarias SET nome=@nome, tipo=@tipo, saldo_inicial=@saldo, ativa=@ativa WHERE id=@id;", p);
        }

        /// <summary>Exclui se não tiver movimentação; se tiver, só deixa arquivar.</summary>
        public static bool EmUso(int id) =>
            Db.EscalarLong(
                "SELECT (SELECT COUNT(*) FROM lancamentos WHERE conta_id=@id OR conta_destino_id=@id) + " +
                "(SELECT COUNT(*) FROM contas_pagar WHERE conta_id=@id) + " +
                "(SELECT COUNT(*) FROM investimentos_mov WHERE conta_id=@id) + " +
                "(SELECT COUNT(*) FROM acoes_transacoes WHERE conta_id=@id) + " +
                "(SELECT COUNT(*) FROM cartao_faturas WHERE conta_id=@id);", ("@id", id)) > 0;

        public static void Excluir(int id) => Db.Executar("DELETE FROM contas_bancarias WHERE id=@id;", ("@id", id));

        /// <summary>
        /// Saldo de cada conta. Sem "ate": só o que já foi efetivado (saldo de hoje).
        /// Com "ate": inclui também os lançamentos pendentes até essa data (projeção).
        /// </summary>
        public static Dictionary<int, decimal> Saldos(DateTime? ate = null)
        {
            string filtro = ate.HasValue ? "(l.efetivado = 1 OR l.data <= @ate)" : "l.efetivado = 1";
            string sql = $@"
SELECT c.id,
       c.saldo_inicial
       + COALESCE((SELECT SUM(CASE WHEN l.tipo = 'R' THEN l.valor ELSE -l.valor END)
                   FROM lancamentos l WHERE l.conta_id = c.id AND {filtro}), 0)
       + COALESCE((SELECT SUM(l.valor)
                   FROM lancamentos l WHERE l.conta_destino_id = c.id AND l.tipo = 'T' AND {filtro}), 0)
       -- aplicações (saem da conta) e resgates (voltam para a conta) de renda fixa
       + COALESCE((SELECT SUM(CASE WHEN m.tipo = 'R' THEN m.valor ELSE -m.valor END)
                   FROM investimentos_mov m WHERE m.conta_id = c.id), 0)
       -- compras (saem) e vendas (entram) de ações e FIIs
       + COALESCE((SELECT SUM(CASE WHEN a.tipo = 'V' THEN a.total ELSE -a.total END)
                   FROM acoes_transacoes a WHERE a.conta_id = c.id), 0)
       -- pagamento de faturas de cartão (sai da conta)
       - COALESCE((SELECT SUM(f.valor_pago) FROM cartao_faturas f
                   WHERE f.conta_id = c.id AND f.pago_em IS NOT NULL), 0) AS saldo
FROM contas_bancarias c;";
            var dic = new Dictionary<int, decimal>();
            foreach (var (id, saldo) in Db.Consultar(sql, r => (r.Int("id"), r.Reais("saldo")),
                         ("@ate", ate.HasValue ? Db.Data(ate.Value) : null)))
                dic[id] = saldo;
            return dic;
        }
    }

    public static class CategoriaRepo
    {
        /// <summary>Compara como no dicionário: sem diferenciar maiúsculas nem acentos ("Água" junto do "A").</summary>
        public static readonly StringComparer Alfabetica = StringComparer.Create(
            System.Globalization.CultureInfo.GetCultureInfo("pt-BR"),
            System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace);

        public static List<Categoria> Listar(string tipo = null)
        {
            var categorias = Db.Consultar(
                "SELECT * FROM categorias " + (tipo == null ? "" : "WHERE tipo = @t ") + "ORDER BY nome;",
                r => new Categoria
                {
                    Id = r.Int("id"),
                    Nome = r.Str("nome"),
                    Tipo = r.Str("tipo"),
                    Cor = r.Str("cor"),
                    LimiteMensal = r.ReaisN("limite_mensal")
                },
                ("@t", tipo));

            var subs = Db.Consultar("SELECT * FROM subcategorias ORDER BY nome;", r => new Subcategoria
            {
                Id = r.Int("id"),
                CategoriaId = r.Int("categoria_id"),
                Nome = r.Str("nome")
            });

            // Ordem alfabética de verdade (o SQLite põe "Água" depois de "Z" e diferencia maiúsculas)
            foreach (var c in categorias)
                c.Subcategorias = subs.Where(s => s.CategoriaId == c.Id).OrderBy(s => s.Nome, Alfabetica).ToList();
            return categorias.OrderBy(c => c.Nome, Alfabetica).ToList();
        }

        public static void Salvar(Categoria c)
        {
            if (string.IsNullOrWhiteSpace(c.Nome)) throw new InvalidOperationException("Informe o nome da categoria.");
            var p = new (string, object)[]
            {
                ("@n", c.Nome.Trim()), ("@t", c.Tipo), ("@c", c.Cor),
                ("@l", c.LimiteMensal.HasValue ? (object)Dinheiro.ParaCentavos(c.LimiteMensal.Value) : null), ("@id", c.Id)
            };
            if (c.Id == 0)
                c.Id = (int)Db.Inserir("INSERT INTO categorias (nome, tipo, cor, limite_mensal) VALUES (@n, @t, @c, @l);", p);
            else
                Db.Executar("UPDATE categorias SET nome=@n, tipo=@t, cor=@c, limite_mensal=@l WHERE id=@id;", p);
        }

        public static void DefinirLimite(int categoriaId, decimal? limite) =>
            Db.Executar("UPDATE categorias SET limite_mensal=@l WHERE id=@id;",
                ("@l", limite.HasValue ? (object)Dinheiro.ParaCentavos(limite.Value) : null), ("@id", categoriaId));

        public static bool CategoriaEmUso(int id) =>
            Db.EscalarLong("SELECT (SELECT COUNT(*) FROM lancamentos WHERE categoria_id=@id) + (SELECT COUNT(*) FROM contas_pagar WHERE categoria_id=@id) + (SELECT COUNT(*) FROM cartao_compras WHERE categoria_id=@id);",
                ("@id", id)) > 0;

        public static bool SubcategoriaEmUso(int id) =>
            Db.EscalarLong("SELECT (SELECT COUNT(*) FROM lancamentos WHERE subcategoria_id=@id) + (SELECT COUNT(*) FROM contas_pagar WHERE subcategoria_id=@id) + (SELECT COUNT(*) FROM cartao_compras WHERE subcategoria_id=@id);",
                ("@id", id)) > 0;

        public static void ExcluirCategoria(int id) => Db.Executar("DELETE FROM categorias WHERE id=@id;", ("@id", id));

        public static void SalvarSubcategoria(Subcategoria s)
        {
            if (string.IsNullOrWhiteSpace(s.Nome)) throw new InvalidOperationException("Informe o nome da subcategoria.");
            if (s.Id == 0)
                s.Id = (int)Db.Inserir("INSERT INTO subcategorias (categoria_id, nome) VALUES (@c, @n);",
                    ("@c", s.CategoriaId), ("@n", s.Nome.Trim()));
            else
                Db.Executar("UPDATE subcategorias SET nome=@n WHERE id=@id;", ("@n", s.Nome.Trim()), ("@id", s.Id));
        }

        public static void ExcluirSubcategoria(int id) => Db.Executar("DELETE FROM subcategorias WHERE id=@id;", ("@id", id));
    }
}
