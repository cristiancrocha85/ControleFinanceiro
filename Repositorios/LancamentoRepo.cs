using System.IO;
using System.Data.SQLite;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;

namespace ControleFinanceiro.Repositorios
{
    public static class LancamentoRepo
    {
        private const string SelectBase = @"
SELECT l.*, c.nome AS categoria_nome, s.nome AS subcategoria_nome,
       cb.nome AS conta_nome, cd.nome AS conta_destino_nome
FROM lancamentos l
LEFT JOIN categorias c        ON c.id = l.categoria_id
LEFT JOIN subcategorias s     ON s.id = l.subcategoria_id
LEFT JOIN contas_bancarias cb ON cb.id = l.conta_id
LEFT JOIN contas_bancarias cd ON cd.id = l.conta_destino_id ";

        private static Lancamento Mapear(SQLiteDataReader r) => new Lancamento
        {
            Id = r.Int("id"),
            Data = r.Data("data"),
            Tipo = r.Str("tipo"),
            Descricao = r.Str("descricao"),
            CategoriaId = r.IntN("categoria_id"),
            SubcategoriaId = r.IntN("subcategoria_id"),
            ContaId = r.Int("conta_id"),
            ContaDestinoId = r.IntN("conta_destino_id"),
            Valor = r.Reais("valor"),
            Efetivado = r.Bool("efetivado"),
            Obs = r.Str("obs"),
            Grupo = r.Str("grupo"),
            ContaPagarId = r.IntN("conta_pagar_id"),
            FormaPagamento = r.Str("forma_pagamento"),
            IdExterno = r.Str("id_externo"),
            CategoriaNome = r.Str("categoria_nome"),
            SubcategoriaNome = r.Str("subcategoria_nome"),
            ContaNome = r.Str("conta_nome"),
            ContaDestinoNome = r.Str("conta_destino_nome")
        };

        public static List<Lancamento> Listar(DateTime de, DateTime ate, string tipo = null, int? contaId = null,
                                              int? categoriaId = null, string busca = null)
        {
            var where = new List<string> { "l.data BETWEEN @de AND @ate" };
            if (!string.IsNullOrEmpty(tipo)) where.Add("l.tipo = @tipo");
            if (contaId.HasValue) where.Add("(l.conta_id = @conta OR l.conta_destino_id = @conta)");
            if (categoriaId.HasValue) where.Add("l.categoria_id = @cat");
            if (!string.IsNullOrWhiteSpace(busca))
                where.Add("(l.descricao LIKE @busca OR c.nome LIKE @busca OR s.nome LIKE @busca OR l.obs LIKE @busca)");

            string sql = SelectBase + "WHERE " + string.Join(" AND ", where) + " ORDER BY l.data DESC, l.id DESC;";
            return Db.Consultar(sql, Mapear,
                ("@de", Db.Data(de)), ("@ate", Db.Data(ate)), ("@tipo", tipo),
                ("@conta", contaId), ("@cat", categoriaId),
                ("@busca", "%" + (busca ?? "").Trim() + "%"));
        }

        public static void Validar(Lancamento l)
        {
            if (string.IsNullOrWhiteSpace(l.Descricao)) throw new InvalidOperationException("Informe a descrição.");
            if (l.Valor <= 0) throw new InvalidOperationException("O valor precisa ser maior que zero.");
            if (l.ContaId <= 0) throw new InvalidOperationException("Escolha a conta.");
            if (l.Tipo == TipoLancamento.Transferencia)
            {
                if (!l.ContaDestinoId.HasValue || l.ContaDestinoId <= 0) throw new InvalidOperationException("Escolha a conta de destino.");
                if (l.ContaDestinoId == l.ContaId) throw new InvalidOperationException("A conta de origem e a de destino precisam ser diferentes.");
            }
            else if (!l.CategoriaId.HasValue)
            {
                throw new InvalidOperationException("Escolha a categoria.");
            }
        }

        private static (string, object)[] Parametros(Lancamento l) => new (string, object)[]
        {
            ("@data", Db.Data(l.Data)), ("@tipo", l.Tipo), ("@desc", l.Descricao.Trim()),
            ("@cat", l.Tipo == TipoLancamento.Transferencia ? null : Db.IdOuNulo(l.CategoriaId)),
            ("@sub", l.Tipo == TipoLancamento.Transferencia ? null : Db.IdOuNulo(l.SubcategoriaId)),
            ("@conta", l.ContaId),
            ("@destino", l.Tipo == TipoLancamento.Transferencia ? Db.IdOuNulo(l.ContaDestinoId) : null),
            ("@valor", Dinheiro.ParaCentavos(l.Valor)), ("@efet", l.Efetivado ? 1 : 0),
            ("@obs", l.Obs), ("@grupo", l.Grupo), ("@cp", Db.IdOuNulo(l.ContaPagarId)),
            ("@forma", l.Tipo == TipoLancamento.Transferencia || string.IsNullOrWhiteSpace(l.FormaPagamento) ? null : l.FormaPagamento),
            ("@ext", l.IdExterno),
            ("@id", l.Id)
        };

        private const string SqlInserir = @"
INSERT INTO lancamentos (data, tipo, descricao, categoria_id, subcategoria_id, conta_id, conta_destino_id, valor, efetivado, obs, grupo, conta_pagar_id, forma_pagamento, id_externo)
VALUES (@data, @tipo, @desc, @cat, @sub, @conta, @destino, @valor, @efet, @obs, @grupo, @cp, @forma, @ext);";

        /// <summary>Insere um lançamento dentro de uma transação já aberta (usado na importação de extrato).</summary>
        public static void InserirNa(SQLiteConnection con, SQLiteTransaction tr, Lancamento l)
        {
            Validar(l);
            l.Id = (int)Db.InserirNa(con, tr, SqlInserir, Parametros(l));
        }

        /// <summary>Insere ou atualiza um lançamento.</summary>
        public static void Salvar(Lancamento l)
        {
            Validar(l);
            if (l.Id == 0)
                l.Id = (int)Db.Inserir(SqlInserir, Parametros(l));
            else
                Db.Executar(@"
UPDATE lancamentos SET data=@data, tipo=@tipo, descricao=@desc, categoria_id=@cat, subcategoria_id=@sub,
       conta_id=@conta, conta_destino_id=@destino, valor=@valor, efetivado=@efet, obs=@obs, forma_pagamento=@forma
WHERE id=@id;", Parametros(l));
        }

        /// <summary>
        /// Novo lançamento que se repete.
        ///  • mensal: cria este e os próximos (quantidade - 1) meses, os futuros como pendentes.
        ///  • parcelado: divide o valor em "quantidade" parcelas, uma por mês, com "(1/N)" na descrição.
        /// </summary>
        public static void InserirRepetindo(Lancamento modelo, bool parcelado, int quantidade)
        {
            Validar(modelo);
            if (quantidade < 2) throw new InvalidOperationException("Informe pelo menos 2 repetições/parcelas.");

            string grupo = Guid.NewGuid().ToString("N");
            decimal valorParcela = parcelado ? Math.Round(modelo.Valor / quantidade, 2) : modelo.Valor;
            decimal resto = parcelado ? modelo.Valor - valorParcela * quantidade : 0m;

            Db.EmTransacao((con, tr) =>
            {
                for (int i = 0; i < quantidade; i++)
                {
                    var l = new Lancamento
                    {
                        Data = modelo.Data.AddMonths(i),
                        Tipo = modelo.Tipo,
                        Descricao = parcelado ? $"{modelo.Descricao.Trim()} ({i + 1}/{quantidade})" : modelo.Descricao,
                        CategoriaId = modelo.CategoriaId,
                        SubcategoriaId = modelo.SubcategoriaId,
                        ContaId = modelo.ContaId,
                        ContaDestinoId = modelo.ContaDestinoId,
                        Valor = valorParcela + (i == 0 ? resto : 0m),
                        Efetivado = i == 0 && modelo.Efetivado,
                        Obs = modelo.Obs,
                        FormaPagamento = modelo.FormaPagamento,
                        Grupo = grupo
                    };
                    Db.InserirNa(con, tr, SqlInserir, Parametros(l));
                }
            });
        }

        public static void Excluir(int id) => Db.Executar("DELETE FROM lancamentos WHERE id=@id;", ("@id", id));

        /// <summary>Exclui este e os próximos lançamentos ainda pendentes da mesma repetição.</summary>
        public static int ExcluirFuturosDoGrupo(string grupo, DateTime aPartirDe) =>
            Db.Executar("DELETE FROM lancamentos WHERE grupo=@g AND data>=@d AND efetivado=0;",
                ("@g", grupo), ("@d", Db.Data(aPartirDe)));

        // ------------------------------------------------------------------ totais

        /// <summary>Soma de receitas ou despesas no período (efetivado: true = só pagos; null = todos).</summary>
        public static decimal Somar(string tipo, DateTime de, DateTime ate, bool? efetivado = true)
        {
            string filtro = efetivado.HasValue ? " AND efetivado = " + (efetivado.Value ? "1" : "0") : "";
            long centavos = Db.EscalarLong(
                "SELECT COALESCE(SUM(valor), 0) FROM lancamentos WHERE tipo=@t AND data BETWEEN @de AND @ate" + filtro + ";",
                ("@t", tipo), ("@de", Db.Data(de)), ("@ate", Db.Data(ate)));

            // Compras no cartão contam como despesa já feita, no mês da fatura em que a parcela cai
            if (tipo == TipoLancamento.Despesa && efetivado != false)
                centavos += Db.EscalarLong(
                    "SELECT COALESCE(SUM(valor), 0) FROM cartao_parcelas WHERE (fatura || '-01') BETWEEN @de AND @ate;",
                    ("@de", Db.Data(de)), ("@ate", Db.Data(ate)));
            return Dinheiro.DeCentavos(centavos);
        }

        /// <summary>Despesas (todas, pagas ou não) por categoria no período.</summary>
        public static List<(int CategoriaId, string Nome, string Cor, decimal? Limite, decimal Total)> DespesasPorCategoria(DateTime de, DateTime ate) =>
            Db.Consultar(@"
SELECT c.id, c.nome, c.cor, c.limite_mensal,
       COALESCE((SELECT SUM(l.valor) FROM lancamentos l
                 WHERE l.categoria_id = c.id AND l.tipo = 'D' AND l.data BETWEEN @de AND @ate), 0)
     + COALESCE((SELECT SUM(p.valor) FROM cartao_parcelas p JOIN cartao_compras cc ON cc.id = p.compra_id
                 WHERE cc.categoria_id = c.id AND (p.fatura || '-01') BETWEEN @de AND @ate), 0) AS total
FROM categorias c
WHERE c.tipo = 'D'
ORDER BY total DESC, c.nome;",
                r => (r.Int("id"), r.Str("nome"), r.Str("cor"), r.ReaisN("limite_mensal"), r.Reais("total")),
                ("@de", Db.Data(de)), ("@ate", Db.Data(ate)));

        /// <summary>Receitas e despesas efetivadas de cada mês num intervalo.</summary>
        public static Dictionary<string, (decimal Receita, decimal Despesa)> TotaisPorMes(DateTime de, DateTime ate)
        {
            var dic = new Dictionary<string, (decimal, decimal)>();
            foreach (var (mes, rec, desp) in Db.Consultar(@"
SELECT substr(data, 1, 7) AS mes,
       SUM(CASE WHEN tipo = 'R' THEN valor ELSE 0 END) AS rec,
       SUM(CASE WHEN tipo = 'D' THEN valor ELSE 0 END) AS desp
FROM lancamentos
WHERE efetivado = 1 AND data BETWEEN @de AND @ate
GROUP BY substr(data, 1, 7);",
                         r => (r.Str("mes"), r.Reais("rec"), r.Reais("desp")),
                         ("@de", Db.Data(de)), ("@ate", Db.Data(ate))))
                dic[mes] = (rec, desp);

            // Parcelas de cartão entram como despesa no mês da fatura
            foreach (var (mes, valor) in Db.Consultar(@"
SELECT fatura, SUM(valor) AS v FROM cartao_parcelas
WHERE (fatura || '-01') BETWEEN @de AND @ate GROUP BY fatura;",
                         r => (r.Str("fatura"), r.Reais("v")), ("@de", Db.Data(de)), ("@ate", Db.Data(ate))))
            {
                dic.TryGetValue(mes, out var atual);
                dic[mes] = (atual.Item1, atual.Item2 + valor);
            }
            return dic;
        }

        /// <summary>Receitas e despesas pendentes por conta até a data (para a projeção).</summary>
        public static Dictionary<int, (decimal Receber, decimal Pagar)> PendentesPorConta(DateTime ate)
        {
            var dic = new Dictionary<int, (decimal, decimal)>();
            foreach (var (conta, rec, pag) in Db.Consultar(@"
SELECT conta_id,
       SUM(CASE WHEN tipo = 'R' THEN valor ELSE 0 END) AS rec,
       SUM(CASE WHEN tipo IN ('D', 'T') THEN valor ELSE 0 END) AS pag
FROM lancamentos
WHERE efetivado = 0 AND data <= @ate
GROUP BY conta_id;",
                         r => (r.Int("conta_id"), r.Reais("rec"), r.Reais("pag")),
                         ("@ate", Db.Data(ate))))
                dic[conta] = (rec, pag);

            // Transferências pendentes entram como "a receber" na conta de destino
            foreach (var (conta, valor) in Db.Consultar(@"
SELECT conta_destino_id, SUM(valor) AS v FROM lancamentos
WHERE efetivado = 0 AND tipo = 'T' AND data <= @ate GROUP BY conta_destino_id;",
                         r => (r.Int("conta_destino_id"), r.Reais("v")), ("@ate", Db.Data(ate))))
            {
                dic.TryGetValue(conta, out var atual);
                dic[conta] = (atual.Item1 + valor, atual.Item2);
            }
            return dic;
        }

        public static void ExportarCsv(string arquivo, DateTime de, DateTime ate)
        {
            var linhas = new List<string> { "Data;Tipo;Descrição;Categoria;Subcategoria;Conta;Conta destino;Forma de pagamento;Valor;Situação;Observação" };
            foreach (var l in Listar(de, ate).OrderBy(x => x.Data))
            {
                string tipo = l.Tipo == "R" ? "Receita" : l.Tipo == "D" ? "Despesa" : "Transferência";
                linhas.Add(string.Join(";", new[]
                {
                    l.Data.ToString("dd/MM/yyyy"), tipo, Csv(l.Descricao), Csv(l.CategoriaNome), Csv(l.SubcategoriaNome),
                    Csv(l.ContaNome), Csv(l.ContaDestinoNome), Csv(l.FormaPagamento),
                    (l.Tipo == "D" ? -l.Valor : l.Valor).ToString("N2", Dinheiro.PtBr),
                    l.Efetivado ? "Efetivado" : "Pendente", Csv(l.Obs)
                }));
            }
            File.WriteAllLines(arquivo, linhas, new System.Text.UTF8Encoding(true));
        }

        private static string Csv(string s) =>
            string.IsNullOrEmpty(s) ? "" : "\"" + s.Replace("\"", "\"\"").Replace("\r", " ").Replace("\n", " ") + "\"";
    }
}
