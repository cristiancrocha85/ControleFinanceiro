using System.Data.SQLite;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;

namespace ControleFinanceiro.Repositorios
{
    public static class ContaPagarRepo
    {
        public const string FiltroAbertas = "abertas";
        public const string FiltroVencidas = "vencidas";
        public const string FiltroPagas = "pagas";
        public const string FiltroTodas = "todas";

        private const string SelectBase = @"
SELECT cp.*, c.nome AS categoria_nome, s.nome AS subcategoria_nome, cb.nome AS conta_nome
FROM contas_pagar cp
LEFT JOIN categorias c        ON c.id = cp.categoria_id
LEFT JOIN subcategorias s     ON s.id = cp.subcategoria_id
LEFT JOIN contas_bancarias cb ON cb.id = cp.conta_id ";

        private static ContaPagar Mapear(SQLiteDataReader r) => new ContaPagar
        {
            Id = r.Int("id"),
            Descricao = r.Str("descricao"),
            CategoriaId = r.IntN("categoria_id"),
            SubcategoriaId = r.IntN("subcategoria_id"),
            ContaId = r.IntN("conta_id"),
            Vencimento = r.Data("vencimento"),
            Valor = r.Reais("valor"),
            Fixa = r.Bool("fixa"),
            Grupo = r.Str("grupo"),
            PagoEm = r.DataN("pago_em"),
            Encargos = r.ReaisN("encargos"),
            ValorPago = r.ReaisN("valor_pago"),
            LancamentoId = r.IntN("lancamento_id"),
            Obs = r.Str("obs"),
            CategoriaNome = r.Str("categoria_nome"),
            SubcategoriaNome = r.Str("subcategoria_nome"),
            ContaNome = r.Str("conta_nome"),
            FormaPagamento = r.Str("forma_pagamento")
        };

        /// <summary>
        /// abertas  = não pagas com vencimento até o fim do mês escolhido (inclui atrasadas de meses anteriores)
        /// vencidas = não pagas com vencimento antes de hoje
        /// pagas    = pagas dentro do mês escolhido
        /// todas    = com vencimento dentro do mês escolhido
        /// </summary>
        public static List<ContaPagar> Listar(string filtro, DateTime inicioMes, DateTime fimMes)
        {
            string where = filtro switch
            {
                FiltroVencidas => "cp.pago_em IS NULL AND cp.vencimento < @hoje",
                FiltroPagas => "cp.pago_em BETWEEN @de AND @ate",
                FiltroTodas => "cp.vencimento BETWEEN @de AND @ate",
                _ => "cp.pago_em IS NULL AND cp.vencimento <= @ate"
            };
            return Db.Consultar(SelectBase + "WHERE " + where + " ORDER BY cp.vencimento, cp.descricao;", Mapear,
                ("@de", Db.Data(inicioMes)), ("@ate", Db.Data(fimMes)), ("@hoje", Db.Data(DateTime.Today)));
        }

        public static List<ContaPagar> AbertasAte(DateTime ate) =>
            Db.Consultar(SelectBase + "WHERE cp.pago_em IS NULL AND cp.vencimento <= @ate ORDER BY cp.vencimento;", Mapear,
                ("@ate", Db.Data(ate)));

        public static List<ContaPagar> AbertasEntre(DateTime de, DateTime ate) =>
            Db.Consultar(SelectBase + "WHERE cp.pago_em IS NULL AND cp.vencimento BETWEEN @de AND @ate ORDER BY cp.vencimento;", Mapear,
                ("@de", Db.Data(de)), ("@ate", Db.Data(ate)));

        public static decimal TotalPagoEntre(DateTime de, DateTime ate) =>
            Dinheiro.DeCentavos(Db.EscalarLong(
                "SELECT COALESCE(SUM(COALESCE(valor_pago, valor)), 0) FROM contas_pagar WHERE pago_em BETWEEN @de AND @ate;",
                ("@de", Db.Data(de)), ("@ate", Db.Data(ate))));

        public static int ContarPagasEntre(DateTime de, DateTime ate) =>
            (int)Db.EscalarLong("SELECT COUNT(*) FROM contas_pagar WHERE pago_em BETWEEN @de AND @ate;",
                ("@de", Db.Data(de)), ("@ate", Db.Data(ate)));

        private static void Validar(ContaPagar c)
        {
            if (string.IsNullOrWhiteSpace(c.Descricao)) throw new InvalidOperationException("Informe a descrição da conta.");
            if (c.Valor <= 0) throw new InvalidOperationException("O valor precisa ser maior que zero.");
            if (!c.CategoriaId.HasValue) throw new InvalidOperationException("Escolha a categoria.");
        }

        private static (string, object)[] Parametros(ContaPagar c) => new (string, object)[]
        {
            ("@desc", c.Descricao.Trim()), ("@cat", Db.IdOuNulo(c.CategoriaId)), ("@sub", Db.IdOuNulo(c.SubcategoriaId)),
            ("@conta", Db.IdOuNulo(c.ContaId)), ("@venc", Db.Data(c.Vencimento)), ("@valor", Dinheiro.ParaCentavos(c.Valor)),
            ("@fixa", c.Fixa ? 1 : 0), ("@grupo", c.Grupo), ("@obs", c.Obs), ("@id", c.Id)
        };

        private const string SqlInserir = @"
INSERT INTO contas_pagar (descricao, categoria_id, subcategoria_id, conta_id, vencimento, valor, fixa, grupo, obs)
VALUES (@desc, @cat, @sub, @conta, @venc, @valor, @fixa, @grupo, @obs);";

        public static void Salvar(ContaPagar c)
        {
            Validar(c);
            if (c.Id == 0)
                c.Id = (int)Db.Inserir(SqlInserir, Parametros(c));
            else
                Db.Executar(@"
UPDATE contas_pagar SET descricao=@desc, categoria_id=@cat, subcategoria_id=@sub, conta_id=@conta,
       vencimento=@venc, valor=@valor, fixa=@fixa, obs=@obs
WHERE id=@id;", Parametros(c));
        }

        /// <summary>Cria N parcelas mensais com o mesmo valor (o valor informado é o de cada parcela).</summary>
        public static void InserirParcelado(ContaPagar modelo, int parcelas)
        {
            Validar(modelo);
            if (parcelas < 2) throw new InvalidOperationException("Informe pelo menos 2 parcelas.");
            string grupo = Guid.NewGuid().ToString("N");
            Db.EmTransacao((con, tr) =>
            {
                for (int i = 0; i < parcelas; i++)
                {
                    var c = new ContaPagar
                    {
                        Descricao = $"{modelo.Descricao.Trim()} ({i + 1}/{parcelas})",
                        CategoriaId = modelo.CategoriaId,
                        SubcategoriaId = modelo.SubcategoriaId,
                        ContaId = modelo.ContaId,
                        Vencimento = modelo.Vencimento.AddMonths(i),
                        Valor = modelo.Valor,
                        Fixa = false,
                        Grupo = grupo,
                        Obs = modelo.Obs
                    };
                    Db.InserirNa(con, tr, SqlInserir, Parametros(c));
                }
            });
        }

        public static void Excluir(int id) => Db.Executar("DELETE FROM contas_pagar WHERE id=@id;", ("@id", id));

        /// <summary>
        /// Registra o pagamento. Opcionalmente lança a despesa (descontando do saldo da conta)
        /// e, se for conta fixa, já cria a do mês seguinte.
        /// </summary>
        public static void Pagar(ContaPagar conta, DateTime dataPagamento, decimal encargos, int contaBancariaId,
                                 bool gerarLancamento, bool criarProxima, string formaPagamento = null)
        {
            if (conta.Paga) throw new InvalidOperationException("Esta conta já está paga.");
            if (gerarLancamento && contaBancariaId <= 0) throw new InvalidOperationException("Escolha a conta usada no pagamento.");

            decimal total = conta.Valor + encargos;

            Db.EmTransacao((con, tr) =>
            {
                long? lancamentoId = null;
                if (gerarLancamento)
                {
                    lancamentoId = Db.InserirNa(con, tr, @"
INSERT INTO lancamentos (data, tipo, descricao, categoria_id, subcategoria_id, conta_id, valor, efetivado, obs, conta_pagar_id, forma_pagamento)
VALUES (@data, 'D', @desc, @cat, @sub, @conta, @valor, 1, @obs, @cp, @forma);",
                        ("@data", Db.Data(dataPagamento)), ("@desc", conta.Descricao),
                        ("@cat", Db.IdOuNulo(conta.CategoriaId)), ("@sub", Db.IdOuNulo(conta.SubcategoriaId)),
                        ("@conta", contaBancariaId), ("@valor", Dinheiro.ParaCentavos(total)),
                        ("@obs", encargos > 0 ? $"Inclui {Dinheiro.Formatar(encargos)} de juros/multa" : null),
                        ("@cp", conta.Id), ("@forma", formaPagamento));
                }

                Db.ExecutarNa(con, tr, @"
UPDATE contas_pagar SET pago_em=@pago, encargos=@enc, valor_pago=@vp, conta_id=@conta, lancamento_id=@lanc, forma_pagamento=@forma
WHERE id=@id;",
                    ("@pago", Db.Data(dataPagamento)), ("@enc", Dinheiro.ParaCentavos(encargos)),
                    ("@vp", Dinheiro.ParaCentavos(total)), ("@conta", contaBancariaId > 0 ? (object)contaBancariaId : null),
                    ("@lanc", lancamentoId), ("@forma", formaPagamento), ("@id", conta.Id));

                if (criarProxima && conta.Fixa)
                {
                    DateTime proximoVenc = conta.Vencimento.AddMonths(1);
                    long existe;
                    using (var cmd = Db.Criar(con, "SELECT COUNT(*) FROM contas_pagar WHERE descricao=@d AND vencimento=@v;",
                               ("@d", conta.Descricao), ("@v", Db.Data(proximoVenc))))
                    {
                        cmd.Transaction = tr;
                        existe = Convert.ToInt64(cmd.ExecuteScalar());
                    }
                    if (existe == 0)
                    {
                        var proxima = new ContaPagar
                        {
                            Descricao = conta.Descricao,
                            CategoriaId = conta.CategoriaId,
                            SubcategoriaId = conta.SubcategoriaId,
                            ContaId = contaBancariaId > 0 ? contaBancariaId : conta.ContaId,
                            Vencimento = proximoVenc,
                            Valor = 0m, // valor a definir: cada fatura vem diferente
                            Fixa = true,
                            Grupo = conta.Grupo,
                            Obs = conta.Obs
                        };
                        Db.InserirNa(con, tr, SqlInserir, Parametros(proxima));
                    }
                }
            });
        }

        /// <summary>
        /// Contas fixas: ao virar o mês, cria a conta do mês atual de cada conta fixa (com valor zerado,
        /// para preencher quando a fatura chegar). Se o programa ficou meses sem abrir, cria os meses que faltam.
        /// A série para quando a última conta dela deixa de ser marcada como fixa. Devolve o que foi criado.
        /// </summary>
        public static List<ContaPagar> CriarFixasDoMes()
        {
            var criadas = new List<ContaPagar>();
            DateTime hoje = DateTime.Today;
            // A conta mais recente de cada descrição
            var ultimas = Db.Consultar(SelectBase + @"
WHERE cp.id = (SELECT c2.id FROM contas_pagar c2 WHERE lower(c2.descricao) = lower(cp.descricao)
               ORDER BY c2.vencimento DESC, c2.id DESC LIMIT 1);", Mapear);

            Db.EmTransacao((con, tr) =>
            {
                foreach (var u in ultimas.Where(x => x.Fixa))
                {
                    for (int k = 1; k <= 24; k++)
                    {
                        DateTime venc = u.Vencimento.AddMonths(k);
                        if (venc.Year > hoje.Year || (venc.Year == hoje.Year && venc.Month > hoje.Month)) break;
                        var nova = new ContaPagar
                        {
                            Descricao = u.Descricao,
                            CategoriaId = u.CategoriaId,
                            SubcategoriaId = u.SubcategoriaId,
                            ContaId = u.ContaId,
                            Vencimento = venc,
                            Valor = 0m,
                            Fixa = true,
                            Grupo = u.Grupo,
                            Obs = u.Obs
                        };
                        Db.InserirNa(con, tr, SqlInserir, Parametros(nova));
                        criadas.Add(nova);
                    }
                }
            });
            return criadas;
        }

        /// <summary>Desfaz um pagamento: volta a conta para "em aberto" e apaga o lançamento gerado.</summary>
        public static void DesfazerPagamento(ContaPagar conta)
        {
            Db.EmTransacao((con, tr) =>
            {
                if (conta.LancamentoId.HasValue)
                    Db.ExecutarNa(con, tr, "DELETE FROM lancamentos WHERE id=@id;", ("@id", conta.LancamentoId.Value));
                Db.ExecutarNa(con, tr,
                    "UPDATE contas_pagar SET pago_em=NULL, encargos=NULL, valor_pago=NULL, lancamento_id=NULL WHERE id=@id;",
                    ("@id", conta.Id));
            });
        }
    }
}
