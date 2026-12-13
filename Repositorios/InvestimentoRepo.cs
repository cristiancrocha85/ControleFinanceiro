using System.Data.SQLite;
using System.Globalization;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;

namespace ControleFinanceiro.Repositorios
{
    /// <summary>Renda fixa: aplicações, aportes, resgates e atualização do valor atual.</summary>
    public static class RendaFixaRepo
    {
        public static readonly string[] Tipos = { "Tesouro Direto", "CDB", "LCI / LCA", "Poupança / Caixinha", "Outro" };

        private static Investimento Mapear(SQLiteDataReader r) => new Investimento
        {
            Id = r.Int("id"),
            Nome = r.Str("nome"),
            Tipo = r.Str("tipo"),
            Instituicao = r.Str("instituicao"),
            DataAplicacao = r.Data("data_aplicacao"),
            Taxa = r.Str("taxa"),
            Vencimento = r.DataN("vencimento"),
            LiquidezDiaria = r.Bool("liquidez_diaria"),
            ValorAtual = r.Reais("valor_atual"),
            AtualizadoEm = r.DataN("atualizado_em"),
            Ativo = r.Bool("ativo"),
            Obs = r.Str("obs"),
            Indexador = r.Str("indexador") ?? "manual",
            IndiceTaxa = string.IsNullOrEmpty(r.Str("indice_taxa")) ? null : r.Dec("indice_taxa"),
            TotalAplicado = r.Reais("aplicado"),
            TotalResgatado = r.Reais("resgatado")
        };

        private const string SelectBase = @"
SELECT i.*,
       COALESCE((SELECT SUM(valor) FROM investimentos_mov WHERE investimento_id = i.id AND tipo = 'A'), 0) AS aplicado,
       COALESCE((SELECT SUM(valor) FROM investimentos_mov WHERE investimento_id = i.id AND tipo = 'R'), 0) AS resgatado
FROM investimentos i ";

        public static List<Investimento> Listar(bool incluirEncerrados = false) =>
            Db.Consultar(SelectBase + (incluirEncerrados ? "" : "WHERE i.ativo = 1 ") + "ORDER BY i.ativo DESC, i.valor_atual DESC;", Mapear);

        public static Investimento Obter(int id) =>
            Db.Consultar(SelectBase + "WHERE i.id = @id;", Mapear, ("@id", id)).FirstOrDefault();

        /// <summary>Nova aplicação: cria o investimento e registra a saída do dinheiro da conta escolhida.</summary>
        public static void Aplicar(Investimento i, decimal valor, int? contaId)
        {
            if (string.IsNullOrWhiteSpace(i.Nome)) throw new InvalidOperationException("Informe o nome da aplicação.");
            if (valor <= 0) throw new InvalidOperationException("O valor aplicado precisa ser maior que zero.");

            Db.EmTransacao((con, tr) =>
            {
                long id = Db.InserirNa(con, tr, @"
INSERT INTO investimentos (nome, tipo, instituicao, data_aplicacao, taxa, vencimento, liquidez_diaria, valor_atual, atualizado_em, ativo, obs, indexador, indice_taxa)
VALUES (@n, @t, @inst, @d, @tx, @v, @liq, @va, @d, 1, @o, @ix, @it);",
                    ("@n", i.Nome.Trim()), ("@t", i.Tipo), ("@inst", i.Instituicao), ("@d", Db.Data(i.DataAplicacao)),
                    ("@tx", i.Taxa), ("@v", Db.DataOuNulo(i.Vencimento)), ("@liq", i.LiquidezDiaria ? 1 : 0),
                    ("@va", Dinheiro.ParaCentavos(valor)), ("@o", i.Obs), ("@ix", i.Indexador ?? "manual"), ("@it", TaxaTexto(i.IndiceTaxa)));
                i.Id = (int)id;
                Movimentar(con, tr, i.Id, i.DataAplicacao, "A", valor, contaId);
                GravarSaldo(con, tr, i.Id, i.DataAplicacao, valor);
            });
        }

        /// <summary>Altera só os dados descritivos (nome, taxa, vencimento...).</summary>
        public static void SalvarDados(Investimento i)
        {
            if (string.IsNullOrWhiteSpace(i.Nome)) throw new InvalidOperationException("Informe o nome da aplicação.");
            Db.Executar(@"
UPDATE investimentos SET nome=@n, tipo=@t, instituicao=@inst, data_aplicacao=@d, taxa=@tx, vencimento=@v, liquidez_diaria=@liq, obs=@o,
       indexador=@ix, indice_taxa=@it
WHERE id=@id;",
                ("@n", i.Nome.Trim()), ("@t", i.Tipo), ("@inst", i.Instituicao), ("@d", Db.Data(i.DataAplicacao)),
                ("@tx", i.Taxa), ("@v", Db.DataOuNulo(i.Vencimento)), ("@liq", i.LiquidezDiaria ? 1 : 0),
                ("@o", i.Obs), ("@ix", i.Indexador ?? "manual"), ("@it", TaxaTexto(i.IndiceTaxa)), ("@id", i.Id));
        }

        private static string TaxaTexto(decimal? t) => t.HasValue ? t.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;

        /// <summary>Aplicações e resgates de uma aplicação, em ordem de data (usado no cálculo automático).</summary>
        public static List<(DateTime Data, string Tipo, decimal Valor)> Movimentos(int id) =>
            Db.Consultar("SELECT data, tipo, valor FROM investimentos_mov WHERE investimento_id=@i ORDER BY data, id;",
                r => (r.Data("data"), r.Str("tipo"), r.Reais("valor")), ("@i", id));

        /// <summary>Grava o valor calculado e refaz o histórico mensal (usado no rendimento do mês do Painel).</summary>
        public static void GravarCalculo(int id, decimal valorAtual, DateTime calculadoAte, List<(DateTime Data, decimal Valor)> historico)
        {
            Db.EmTransacao((con, tr) =>
            {
                Db.ExecutarNa(con, tr, "UPDATE investimentos SET valor_atual=@v, atualizado_em=@d WHERE id=@id;",
                    ("@v", Dinheiro.ParaCentavos(valorAtual)), ("@d", Db.Data(calculadoAte)), ("@id", id));
                Db.ExecutarNa(con, tr, "DELETE FROM investimentos_saldos WHERE investimento_id=@id;", ("@id", id));
                foreach (var (data, valor) in historico)
                    GravarSaldo(con, tr, id, data, valor);
            });
        }

        /// <summary>Informa o valor atual (copiado do app do banco). A diferença vira rendimento.</summary>
        public static void AtualizarValor(int id, decimal valorAtual, DateTime data)
        {
            if (valorAtual < 0) throw new InvalidOperationException("O valor atual não pode ser negativo.");
            Db.EmTransacao((con, tr) =>
            {
                Db.ExecutarNa(con, tr, "UPDATE investimentos SET valor_atual=@v, atualizado_em=@d WHERE id=@id;",
                    ("@v", Dinheiro.ParaCentavos(valorAtual)), ("@d", Db.Data(data)), ("@id", id));
                GravarSaldo(con, tr, id, data, valorAtual);
            });
        }

        /// <summary>Aplicar mais dinheiro numa aplicação que já existe.</summary>
        public static void Aportar(Investimento i, decimal valor, DateTime data, int? contaId)
        {
            if (valor <= 0) throw new InvalidOperationException("O valor precisa ser maior que zero.");
            decimal novo = i.ValorAtual + valor;
            Db.EmTransacao((con, tr) =>
            {
                Movimentar(con, tr, i.Id, data, "A", valor, contaId);
                Db.ExecutarNa(con, tr, "UPDATE investimentos SET valor_atual=@v, atualizado_em=@d, ativo=1 WHERE id=@id;",
                    ("@v", Dinheiro.ParaCentavos(novo)), ("@d", Db.Data(data)), ("@id", i.Id));
                GravarSaldo(con, tr, i.Id, data, novo);
            });
        }

        /// <summary>Resgate parcial ou total. No total, a aplicação é encerrada.</summary>
        public static void Resgatar(Investimento i, decimal valor, DateTime data, int? contaId, bool total)
        {
            if (valor <= 0) throw new InvalidOperationException("O valor do resgate precisa ser maior que zero.");
            decimal novo = total ? 0m : Math.Max(0m, i.ValorAtual - valor);
            Db.EmTransacao((con, tr) =>
            {
                Movimentar(con, tr, i.Id, data, "R", valor, contaId);
                Db.ExecutarNa(con, tr, "UPDATE investimentos SET valor_atual=@v, atualizado_em=@d, ativo=@a WHERE id=@id;",
                    ("@v", Dinheiro.ParaCentavos(novo)), ("@d", Db.Data(data)), ("@a", total ? 0 : 1), ("@id", i.Id));
                GravarSaldo(con, tr, i.Id, data, novo);
            });
        }

        public static void Excluir(int id) => Db.Executar("DELETE FROM investimentos WHERE id=@id;", ("@id", id));

        private static void Movimentar(SQLiteConnection con, SQLiteTransaction tr, int id, DateTime data, string tipo, decimal valor, int? contaId) =>
            Db.InserirNa(con, tr, "INSERT INTO investimentos_mov (investimento_id, data, tipo, valor, conta_id) VALUES (@i, @d, @t, @v, @c);",
                ("@i", id), ("@d", Db.Data(data)), ("@t", tipo), ("@v", Dinheiro.ParaCentavos(valor)), ("@c", Db.IdOuNulo(contaId)));

        private static void GravarSaldo(SQLiteConnection con, SQLiteTransaction tr, int id, DateTime data, decimal valor) =>
            Db.ExecutarNa(con, tr, "INSERT OR REPLACE INTO investimentos_saldos (investimento_id, data, valor) VALUES (@i, @d, @v);",
                ("@i", id), ("@d", Db.Data(data)), ("@v", Dinheiro.ParaCentavos(valor)));

        /// <summary>
        /// Quanto a renda fixa rendeu no período: variação do valor (último registro até o fim
        /// menos o último antes do início) descontando o dinheiro que entrou ou saiu no período.
        /// </summary>
        public static decimal RendimentoNoPeriodo(DateTime de, DateTime ate)
        {
            var saldos = Db.Consultar("SELECT investimento_id, data, valor FROM investimentos_saldos WHERE data <= @ate ORDER BY data;",
                r => (Id: r.Int("investimento_id"), Data: r.Data("data"), Valor: r.Reais("valor")), ("@ate", Db.Data(ate)));
            var movs = Db.Consultar("SELECT investimento_id, tipo, SUM(valor) AS v FROM investimentos_mov WHERE data BETWEEN @de AND @ate GROUP BY investimento_id, tipo;",
                r => (Id: r.Int("investimento_id"), Tipo: r.Str("tipo"), Valor: r.Reais("v")), ("@de", Db.Data(de)), ("@ate", Db.Data(ate)));

            decimal total = 0m;
            foreach (var grupo in saldos.GroupBy(s => s.Id))
            {
                var lista = grupo.ToList();
                var antes = lista.LastOrDefault(s => s.Data < de);
                var fim = lista.LastOrDefault();
                decimal inicio = antes.Id == 0 ? 0m : antes.Valor;
                decimal aportes = movs.Where(m => m.Id == grupo.Key && m.Tipo == "A").Sum(m => m.Valor);
                decimal resgates = movs.Where(m => m.Id == grupo.Key && m.Tipo == "R").Sum(m => m.Valor);
                total += fim.Valor - inicio - aportes + resgates;
            }
            return total;
        }
    }

    /// <summary>Ações e FIIs: compras, vendas, proventos e cotações salvas.</summary>
    public static class AcoesRepo
    {
        public static List<AcaoTransacao> Transacoes() =>
            Db.Consultar("SELECT * FROM acoes_transacoes ORDER BY data DESC, id DESC;", r => new AcaoTransacao
            {
                Id = r.Int("id"),
                Ticker = r.Str("ticker"),
                Data = r.Data("data"),
                Tipo = r.Str("tipo"),
                Quantidade = r.Dec("quantidade"),
                Preco = r.Dec("preco"),
                Taxa = r.Reais("taxa"),
                Total = r.Reais("total"),
                ContaId = r.IntN("conta_id"),
                Obs = r.Str("obs")
            });

        public static void SalvarTransacao(AcaoTransacao t)
        {
            t.Ticker = (t.Ticker ?? "").Trim().ToUpperInvariant();
            if (t.Ticker.Length < 4) throw new InvalidOperationException("Informe o código do ativo, por exemplo ITSA4 ou MXRF11.");
            if (t.Quantidade <= 0) throw new InvalidOperationException("A quantidade precisa ser maior que zero.");
            if (t.Preco <= 0) throw new InvalidOperationException("O preço precisa ser maior que zero.");
            if (t.Tipo != "C" && t.Tipo != "V") throw new InvalidOperationException("Operação inválida.");

            decimal bruto = Math.Round(t.Quantidade * t.Preco, 2, MidpointRounding.AwayFromZero);
            t.Total = t.Tipo == "C" ? bruto + t.Taxa : Math.Max(0m, bruto - t.Taxa);

            var p = new (string, object)[]
            {
                ("@tk", t.Ticker), ("@d", Db.Data(t.Data)), ("@t", t.Tipo), ("@q", Db.Dec(t.Quantidade)), ("@p", Db.Dec(t.Preco)),
                ("@tx", Dinheiro.ParaCentavos(t.Taxa)), ("@tot", Dinheiro.ParaCentavos(t.Total)), ("@c", Db.IdOuNulo(t.ContaId)),
                ("@o", t.Obs), ("@id", t.Id)
            };
            if (t.Id == 0)
                t.Id = (int)Db.Inserir(@"INSERT INTO acoes_transacoes (ticker, data, tipo, quantidade, preco, taxa, total, conta_id, obs)
VALUES (@tk, @d, @t, @q, @p, @tx, @tot, @c, @o);", p);
            else
                Db.Executar(@"UPDATE acoes_transacoes SET ticker=@tk, data=@d, tipo=@t, quantidade=@q, preco=@p, taxa=@tx, total=@tot, conta_id=@c, obs=@o
WHERE id=@id;", p);
        }

        public static void ExcluirTransacao(int id) => Db.Executar("DELETE FROM acoes_transacoes WHERE id=@id;", ("@id", id));

        public static List<AcaoProvento> Proventos() =>
            Db.Consultar("SELECT * FROM acoes_proventos ORDER BY data DESC, id DESC;", r => new AcaoProvento
            {
                Id = r.Int("id"),
                Ticker = r.Str("ticker"),
                Data = r.Data("data"),
                Valor = r.Reais("valor"),
                ContaId = r.IntN("conta_id"),
                LancamentoId = r.IntN("lancamento_id"),
                Obs = r.Str("obs")
            });

        /// <summary>Registra o provento e lança a receita (Rendimentos › Investimentos) na conta onde caiu.</summary>
        public static void RegistrarProvento(AcaoProvento p)
        {
            p.Ticker = (p.Ticker ?? "").Trim().ToUpperInvariant();
            if (p.Ticker.Length < 4) throw new InvalidOperationException("Informe o código do ativo.");
            if (p.Valor <= 0) throw new InvalidOperationException("O valor recebido precisa ser maior que zero.");
            if (!p.ContaId.HasValue || p.ContaId <= 0) throw new InvalidOperationException("Escolha a conta onde o provento caiu.");

            Db.EmTransacao((con, tr) =>
            {
                long? categoria = null, sub = null;
                using (var cmd = Db.Criar(con, @"
SELECT c.id AS cat, s.id AS sub FROM categorias c
LEFT JOIN subcategorias s ON s.categoria_id = c.id AND s.nome = 'Investimentos'
WHERE c.tipo = 'R' AND c.nome = 'Rendimentos' LIMIT 1;"))
                {
                    cmd.Transaction = tr;
                    using var leitor = cmd.ExecuteReader();
                    if (leitor.Read())
                    {
                        categoria = leitor.IsDBNull(0) ? null : leitor.GetInt64(0);
                        sub = leitor.IsDBNull(1) ? null : leitor.GetInt64(1);
                    }
                }
                if (categoria == null)
                {
                    categoria = Db.InserirNa(con, tr, "INSERT INTO categorias (nome, tipo, cor) VALUES ('Rendimentos', 'R', '#F5B33F');");
                }
                if (sub == null)
                {
                    sub = Db.InserirNa(con, tr, "INSERT INTO subcategorias (categoria_id, nome) VALUES (@c, 'Investimentos');", ("@c", categoria));
                }

                long lanc = Db.InserirNa(con, tr, @"
INSERT INTO lancamentos (data, tipo, descricao, categoria_id, subcategoria_id, conta_id, valor, efetivado, obs)
VALUES (@d, 'R', @desc, @cat, @sub, @conta, @v, 1, @o);",
                    ("@d", Db.Data(p.Data)), ("@desc", "Proventos " + p.Ticker), ("@cat", categoria), ("@sub", sub),
                    ("@conta", p.ContaId), ("@v", Dinheiro.ParaCentavos(p.Valor)), ("@o", p.Obs));

                p.Id = (int)Db.InserirNa(con, tr, @"
INSERT INTO acoes_proventos (ticker, data, valor, conta_id, lancamento_id, obs) VALUES (@tk, @d, @v, @c, @l, @o);",
                    ("@tk", p.Ticker), ("@d", Db.Data(p.Data)), ("@v", Dinheiro.ParaCentavos(p.Valor)),
                    ("@c", p.ContaId), ("@l", lanc), ("@o", p.Obs));
            });
        }

        public static void ExcluirProvento(AcaoProvento p)
        {
            Db.EmTransacao((con, tr) =>
            {
                if (p.LancamentoId.HasValue)
                    Db.ExecutarNa(con, tr, "DELETE FROM lancamentos WHERE id=@id;", ("@id", p.LancamentoId.Value));
                Db.ExecutarNa(con, tr, "DELETE FROM acoes_proventos WHERE id=@id;", ("@id", p.Id));
            });
        }

        public static Dictionary<string, (decimal Preco, string Nome, DateTime? Em)> Cotacoes()
        {
            var dic = new Dictionary<string, (decimal, string, DateTime?)>(StringComparer.OrdinalIgnoreCase);
            foreach (var (tk, preco, nome, em) in Db.Consultar("SELECT * FROM acoes_cotacoes;",
                         r => (r.Str("ticker"), r.Dec("preco"), r.Str("nome"),
                               r.Nulo("cotacao_em") ? (DateTime?)null
                                   : DateTime.ParseExact(r.Str("cotacao_em"), "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))))
                dic[tk] = (preco, nome, em);
            return dic;
        }

        public static void GravarCotacao(string ticker, decimal preco, string nome, DateTime quando) =>
            Db.Executar("INSERT OR REPLACE INTO acoes_cotacoes (ticker, nome, preco, cotacao_em) VALUES (@t, @n, @p, @e);",
                ("@t", ticker.ToUpperInvariant()), ("@n", nome), ("@p", Db.Dec(preco)),
                ("@e", quando.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)));
    }
}
