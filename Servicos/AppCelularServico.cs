using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;
using ControleFinanceiro.Repositorios;

namespace ControleFinanceiro.Servicos
{
    /// <summary>
    /// App do celular (repositório controle-financeiro-celular), conforme o PROTOCOLO.md de lá.
    ///
    /// O celular nunca abre o banco: ele grava um JSON por lançamento em &lt;nuvem&gt;\Controle Financeiro\celular\pendentes\
    /// e lê o resumo.json que o PC escreve. Teste usa a pasta "celular_teste" (Dropbox, por padrão) e
    /// Oficial a pasta "celular" (OneDrive, por padrão): um nunca mexe nos dados do outro.
    ///
    /// - Importou: apaga o arquivo e põe o id em "app_confirmados" no próximo resumo.
    /// - Não conseguiu: move para pendentes\erros\, grava o motivo em &lt;nome&gt;.txt e põe o id em "app_erros".
    /// - Id repetido: ignora (tabela celular_app).
    /// </summary>
    public static class AppCelularServico
    {
        private static string NomePasta => Ambiente.EhTeste ? "celular_teste" : "celular";
        private static string ServicoPadrao => Ambiente.EhTeste ? SincronizacaoServico.Dropbox : SincronizacaoServico.OneDrive;

        public class Resultado
        {
            public int Importados { get; set; }
            public int Corrigidos { get; set; }
            public int Erros { get; set; }
            public List<string> Avisos { get; } = new List<string>();
        }

        // ================================================================ pasta na nuvem

        /// <summary>Pasta escolhida à mão neste computador (vazio = automático).</summary>
        public static string PastaManual => PreferenciasLocais.Ler("AppCelularPasta", "");

        /// <summary>
        /// Pasta "...\Controle Financeiro\celular(_teste)". Procura no Dropbox e no OneDrive (inclusive na pasta "Apps"
        /// do Dropbox, quando o app foi autorizado só na pasta dele). Se não achar, usa o serviço padrão da versão.
        /// </summary>
        public static string Pasta
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(PastaManual)) return AjustarManual(PastaManual);
                var servicos = SincronizacaoServico.ServicosInstalados();
                if (servicos.Count == 0) return null;

                var ordem = servicos.OrderBy(s => s.Key == ServicoPadrao ? 0 : 1).ToList();
                foreach (var (_, raiz) in ordem.Select(kv => (kv.Key, kv.Value)))
                    foreach (string c in Candidatas(raiz))
                        if (Directory.Exists(c)) return c;

                string padrao = ordem[0].Value;
                return Path.Combine(padrao, "Controle Financeiro", NomePasta);
            }
        }

        /// <summary>
        /// Se escolheram a pasta de cima (ex.: "Dropbox\Controle Financeiro" ou o próprio Dropbox),
        /// desce até a "celular_teste"/"celular" que o app do celular usa.
        /// </summary>
        private static string AjustarManual(string p)
        {
            if (string.Equals(Path.GetFileName(p.TrimEnd('\\', '/')), NomePasta, StringComparison.OrdinalIgnoreCase)) return p;
            foreach (string c in new[] { Path.Combine(p, NomePasta), Path.Combine(p, "Controle Financeiro", NomePasta) })
                if (Directory.Exists(c)) return c;
            return p;
        }

        private static IEnumerable<string> Candidatas(string raiz)
        {
            yield return Path.Combine(raiz, "Controle Financeiro", NomePasta);
            foreach (string apps in new[] { "Apps", "Aplicativos" })
                yield return Path.Combine(raiz, apps, "Controle Financeiro", "Controle Financeiro", NomePasta);
        }

        public static string ServicoDaPasta
        {
            get
            {
                string p = Pasta ?? "";
                foreach (var kv in SincronizacaoServico.ServicosInstalados())
                    if (p.StartsWith(kv.Value, StringComparison.OrdinalIgnoreCase)) return kv.Key;
                return "pasta escolhida";
            }
        }

        public static bool Ligado => PreferenciasLocais.Ler("AppCelularAtivo", "1") == "1" && Pasta != null;
        public static void Ligar(bool sim) => PreferenciasLocais.Gravar("AppCelularAtivo", sim ? "1" : "0");
        public static void DefinirPasta(string pasta) => PreferenciasLocais.Gravar("AppCelularPasta", pasta ?? "");

        private static string Pendentes => Path.Combine(Pasta, "pendentes");
        private static string Erros => Path.Combine(Pendentes, "erros");
        private static string ArquivoResumo => Path.Combine(Pasta, "resumo.json");

        public static int QuantosPendentes()
        {
            try { return Ligado && Directory.Exists(Pendentes) ? Directory.GetFiles(Pendentes, "*.json").Length : 0; }
            catch { return 0; }
        }

        // ================================================================ sincronizar

        /// <summary>Importa os pendentes e grava o resumo.json. Roda numa thread separada (a tela não trava).</summary>
        public static Task<Resultado> SincronizarAsync() => Task.Run(Sincronizar);

        private static readonly object Trava = new object();

        /// <summary>Verdadeiro durante a sincronização: o que ela mesma grava no banco não dispara outra.</summary>
        public static volatile bool Sincronizando;

        /// <summary>Uma sincronização por vez (abrir, fechar, botão e o vigia da pasta podem coincidir).</summary>
        public static Resultado Sincronizar()
        {
            if (!Monitor.TryEnter(Trava, TimeSpan.FromSeconds(30))) return new Resultado();
            Sincronizando = true;
            try { return SincronizarAgora(); }
            finally
            {
                Sincronizando = false;
                Monitor.Exit(Trava);
            }
        }

        private static Resultado SincronizarAgora()
        {
            var res = new Resultado();
            if (!Ligado) return res;
            Directory.CreateDirectory(Pendentes);

            var contas = ContaBancariaRepo.Listar();
            var cartoes = CartaoRepo.Listar();
            var categorias = CategoriaRepo.Listar();
            var regras = ExtratoServico.Regras();

            // Em ordem de nome: o nome começa com data e hora, então um lançamento chega antes da correção dele
            foreach (string arquivo in Directory.GetFiles(Pendentes, "*.json").OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal))
            {
                string nome = Path.GetFileName(arquivo);
                JsonObject j;
                try
                {
                    string texto = LerTexto(arquivo);
                    if (texto == null) continue; // ainda sendo gravado pela nuvem: tenta na próxima
                    j = JsonNode.Parse(texto) as JsonObject ?? throw new InvalidOperationException("arquivo vazio");
                }
                catch (Exception ex) when (ex is JsonException || ex is InvalidOperationException)
                {
                    MoverParaErros(arquivo, "arquivo inválido: " + ex.Message);
                    res.Erros++;
                    res.Avisos.Add($"{nome}: arquivo inválido");
                    continue;
                }

                string id = Str(j, "id");
                if (string.IsNullOrEmpty(id)) id = "arquivo:" + nome;
                if (JaProcessado(id))
                {
                    TentarApagar(arquivo);
                    continue;
                }

                try
                {
                    string acao = (Str(j, "acao") ?? "novo").ToLowerInvariant();
                    if (acao == "novo") Novo(j, id, contas, cartoes, categorias, regras);
                    else if (acao is "corrigir" or "excluir") Corrigir(j, acao);
                    else throw new InvalidOperationException($"ação \"{acao}\" desconhecida");

                    Registrar(id, "ok", null);
                    TentarApagar(arquivo);
                    if (acao == "novo") res.Importados++; else res.Corrigidos++;
                }
                catch (Exception ex) when (ex is InvalidOperationException || ex is FormatException || ex is KeyNotFoundException || ex is System.Data.SQLite.SQLiteException)
                {
                    Registrar(id, "erro", ex.Message);
                    MoverParaErros(arquivo, ex.Message);
                    res.Erros++;
                    res.Avisos.Add($"{Str(j, "descricao") ?? nome}: {ex.Message}");
                }
            }

            GravarResumo(contas, cartoes);
            ConfigRepo.Gravar("app_celular_em", DateTime.Now.ToString("dd/MM/yyyy HH:mm"));
            return res;
        }

        // ================================================================ lançamento novo

        private static void Novo(JsonObject j, string id, List<ContaBancaria> contas, List<Cartao> cartoes,
            List<Categoria> categorias, Dictionary<string, (int Cat, int? Sub)> regras)
        {
            string tipo = (Str(j, "tipo") ?? "").ToLowerInvariant();
            long centavos = Long(j, "valor_centavos") ?? throw new InvalidOperationException("valor em branco");
            if (centavos <= 0) throw new InvalidOperationException("o valor precisa ser maior que zero");
            decimal valor = centavos / 100m;
            DateTime data = Data(Str(j, "data")) ?? Data(Str(j, "criado_em")) ?? DateTime.Today;
            string desc = (Str(j, "descricao") ?? "").Trim();

            if (tipo == "cartao")
            {
                string nomeCartao = Str(j, "cartao");
                var cartao = cartoes.FirstOrDefault(c => Igual(c.Nome, nomeCartao))
                             ?? throw new InvalidOperationException($"cartão \"{nomeCartao}\" não existe no programa");
                var (cat, sub) = AcharCategoria(Str(j, "categoria"), TipoLancamento.Despesa, desc, categorias, regras);
                int parcelas = (int)(Long(j, "parcelas") ?? 1);
                var compra = new CartaoCompra
                {
                    CartaoId = cartao.Id,
                    Data = data,
                    Descricao = desc.Length > 0 ? desc : "Compra (celular)",
                    CategoriaId = cat,
                    SubcategoriaId = sub,
                    ValorTotal = valor,
                    Parcelas = Math.Max(1, parcelas),
                    Obs = "Lançado pelo app do celular"
                };
                CartaoRepo.SalvarCompra(cartao, compra);
                Db.Executar("UPDATE cartao_compras SET app_id=@a WHERE id=@id;", ("@a", id), ("@id", compra.Id));
                return;
            }

            var l = new Lancamento
            {
                Data = data,
                Valor = valor,
                Efetivado = true,
                IdExterno = "app:" + id,
                Obs = "Lançado pelo app do celular"
            };

            if (tipo == "transferencia")
            {
                l.Tipo = TipoLancamento.Transferencia;
                l.ContaId = Conta(Str(j, "de"), contas).Id;
                l.ContaDestinoId = Conta(Str(j, "para"), contas).Id;
                l.Descricao = desc.Length > 0 ? desc : "Transferência (celular)";
            }
            else if (tipo is "despesa" or "receita")
            {
                l.Tipo = tipo == "despesa" ? TipoLancamento.Despesa : TipoLancamento.Receita;
                l.ContaId = Conta(Str(j, "conta"), contas).Id;
                (l.CategoriaId, l.SubcategoriaId) = AcharCategoria(Str(j, "categoria"), l.Tipo, desc, categorias, regras);
                l.Descricao = desc.Length > 0 ? desc : (l.Tipo == "D" ? "Despesa (celular)" : "Receita (celular)");
                l.FormaPagamento = Forma(Str(j, "forma"), l.Tipo);
            }
            else throw new InvalidOperationException($"tipo \"{tipo}\" desconhecido");

            if (l.Descricao.Length > 200) l.Descricao = l.Descricao.Substring(0, 200);
            LancamentoRepo.Salvar(l);
        }

        // ================================================================ correção / exclusão

        private static void Corrigir(JsonObject j, string acao)
        {
            string alvo = Str(j, "alvo_id") ?? "";
            string tipo = (Str(j, "tipo") ?? "").ToLowerInvariant();
            long? errado = Long(j, "valor_errado");
            DateTime? data = Data(Str(j, "data"));

            // 1) pelo id: lançamento que veio do celular, compra de cartão do celular, ou "pc-123" / "pc-cartao-45"
            int? lancId = null, compraId = null;
            if (alvo.Length > 0)
            {
                lancId = IdOuNulo(Db.Consultar("SELECT id FROM lancamentos WHERE id_externo=@x;", r => r.Int("id"), ("@x", "app:" + alvo)));
                compraId = IdOuNulo(Db.Consultar("SELECT id FROM cartao_compras WHERE app_id=@x;", r => r.Int("id"), ("@x", alvo)));
                var m = Regex.Match(alvo, @"^pc-cartao-(\d+)$");
                if (m.Success) compraId = int.Parse(m.Groups[1].Value);
                else if ((m = Regex.Match(alvo, @"^pc-(\d+)$")).Success) lancId = int.Parse(m.Groups[1].Value);
            }

            // 2) se não achou, pela data + tipo + valor errado (mesmo jeito do Ganhos App)
            if (lancId == null && compraId == null && data.HasValue && errado.HasValue)
            {
                if (tipo == "cartao")
                    compraId = IdOuNulo(Db.Consultar("SELECT id FROM cartao_compras WHERE data=@d AND valor_total=@v ORDER BY id DESC;",
                        r => r.Int("id"), ("@d", Db.Data(data.Value)), ("@v", errado.Value)));
                else
                {
                    string t = tipo == "receita" ? "R" : tipo == "transferencia" ? "T" : "D";
                    lancId = IdOuNulo(Db.Consultar("SELECT id FROM lancamentos WHERE tipo=@t AND data=@d AND valor=@v ORDER BY id DESC;",
                        r => r.Int("id"), ("@t", t), ("@d", Db.Data(data.Value)), ("@v", errado.Value)));
                }
            }

            if (lancId == null && compraId == null)
                throw new InvalidOperationException("não achei o lançamento a corrigir" +
                                                    (data.HasValue && errado.HasValue ? $" ({data:dd/MM/yyyy}, {Dinheiro.Formatar(errado.Value / 100m)})" : ""));

            if (acao == "excluir")
            {
                if (compraId != null) CartaoRepo.ExcluirCompra(compraId.Value);
                else LancamentoRepo.Excluir(lancId.Value);
                return;
            }

            long certo = Long(j, "valor_certo") ?? throw new InvalidOperationException("faltou o valor certo");
            if (certo <= 0) throw new InvalidOperationException("o valor certo precisa ser maior que zero");
            if (compraId != null)
            {
                var compra = CartaoRepo.ObterCompra(compraId.Value) ?? throw new InvalidOperationException("compra não encontrada");
                if (CartaoRepo.CompraTemParcelaPaga(compra.Id))
                    throw new InvalidOperationException("a compra tem parcelas em fatura já paga; corrija no PC");
                var cartao = CartaoRepo.Listar(true).First(c => c.Id == compra.CartaoId);
                compra.ValorTotal = certo / 100m;
                compra.ValorPrimeira = null;
                compra.ValorDemais = null;
                CartaoRepo.SalvarCompra(cartao, compra);
            }
            else
                Db.Executar("UPDATE lancamentos SET valor=@v WHERE id=@id;", ("@v", certo), ("@id", lancId.Value));
        }

        // ================================================================ resumo.json (PC → celular)

        private static void GravarResumo(List<ContaBancaria> contas, List<Cartao> cartoes)
        {
            DateTime hoje = DateTime.Today;
            var saldos = ContaBancariaRepo.Saldos();

            var jContas = new JsonArray();
            foreach (var c in contas)
                jContas.Add(new JsonObject
                {
                    ["nome"] = c.Nome,
                    ["saldo_centavos"] = Dinheiro.ParaCentavos(saldos.TryGetValue(c.Id, out var s) ? s : c.SaldoInicial)
                });

            var jCartoes = new JsonArray();
            foreach (var c in cartoes)
            {
                string mes = CartaoRepo.FaturaAtual(c);
                var totais = CartaoRepo.TotaisPorFatura(c.Id);
                jCartoes.Add(new JsonObject
                {
                    ["nome"] = c.Nome,
                    ["fatura_centavos"] = Dinheiro.ParaCentavos(totais.TryGetValue(mes, out var t) ? t : 0m),
                    ["limite_centavos"] = Dinheiro.ParaCentavos(c.Limite),
                    ["usado_centavos"] = Dinheiro.ParaCentavos(CartaoRepo.LimiteUsado(c.Id)),
                    ["fechamento"] = Db.Data(CartaoRepo.Fechamento(c, mes)),
                    ["vencimento"] = Db.Data(CartaoRepo.Vencimento(c, mes))
                });
            }

            var jAvisos = new JsonArray();
            foreach (var cp in ContaPagarRepo.AbertasAte(hoje.AddDays(10)).OrderBy(x => x.Vencimento))
                jAvisos.Add(new JsonObject
                {
                    ["descricao"] = cp.Descricao,
                    ["valor_centavos"] = Dinheiro.ParaCentavos(cp.Valor),
                    ["vencimento"] = Db.Data(cp.Vencimento)
                });

            // Últimos 60 dias: lançamentos + compras no cartão
            var jLanc = new JsonArray();
            foreach (var l in LancamentoRepo.Listar(hoje.AddDays(-60), hoje.AddDays(31)).OrderByDescending(x => x.Data))
            {
                string idApp = l.IdExterno != null && l.IdExterno.StartsWith("app:") ? l.IdExterno.Substring(4) : null;
                var o = new JsonObject
                {
                    ["id"] = idApp ?? "pc-" + l.Id,
                    ["tipo"] = l.Tipo == "R" ? "receita" : l.Tipo == "T" ? "transferencia" : "despesa",
                    ["data"] = Db.Data(l.Data),
                    ["valor_centavos"] = Dinheiro.ParaCentavos(l.Valor),
                    ["descricao"] = l.Descricao
                };
                if (l.Tipo == "T")
                {
                    o["de"] = l.ContaNome;
                    o["para"] = l.ContaDestinoNome;
                }
                else
                {
                    o["conta"] = l.ContaNome;
                    o["forma"] = l.FormaPagamento;
                    o["categoria"] = string.IsNullOrEmpty(l.SubcategoriaNome) ? l.CategoriaNome : $"{l.CategoriaNome} › {l.SubcategoriaNome}";
                }
                jLanc.Add(o);
            }
            foreach (var (id, appId, cartao, data, desc, valor, parcelas, cat) in Db.Consultar(@"
SELECT c.id, c.app_id, k.nome AS cartao, c.data, c.descricao, c.valor_total, c.parcelas, cat.nome AS categoria
FROM cartao_compras c JOIN cartoes k ON k.id = c.cartao_id LEFT JOIN categorias cat ON cat.id = c.categoria_id
WHERE c.data >= @de ORDER BY c.data DESC;",
                         r => (r.Int("id"), r.Str("app_id"), r.Str("cartao"), r.Str("data"), r.Str("descricao"), r.Long("valor_total"), r.Int("parcelas"), r.Str("categoria")),
                         ("@de", Db.Data(hoje.AddDays(-60)))))
                jLanc.Add(new JsonObject
                {
                    ["id"] = appId ?? "pc-cartao-" + id,
                    ["tipo"] = "cartao",
                    ["data"] = data,
                    ["valor_centavos"] = valor,
                    ["descricao"] = desc,
                    ["cartao"] = cartao,
                    ["parcelas"] = parcelas,
                    ["categoria"] = cat
                });

            JsonArray Lista(IEnumerable<string> itens) => new JsonArray(itens.Select(i => (JsonNode)JsonValue.Create(i)).ToArray());
            var cats = CategoriaRepo.Listar();
            IEnumerable<string> NomesCat(string tipo) => cats.Where(c => c.Tipo == tipo).SelectMany(c =>
                c.Subcategorias.Count == 0 ? new[] { c.Nome } : new[] { c.Nome }.Concat(c.Subcategorias.Select(s => $"{c.Nome} › {s.Nome}")));

            var (ok, erros) = Processados(30);
            var resumo = new JsonObject
            {
                ["versao"] = 1,
                ["gerado_em"] = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                ["contas"] = jContas,
                ["cartoes"] = jCartoes,
                ["avisos"] = jAvisos,
                ["lancamentos"] = jLanc,
                ["categorias_despesa"] = Lista(NomesCat(TipoLancamento.Despesa)),
                ["categorias_receita"] = Lista(NomesCat(TipoLancamento.Receita)),
                ["formas_pagamento"] = Lista(new[] { "Pix", "Débito", "Dinheiro", "Boleto", "Transferência" }),
                ["app_confirmados"] = Lista(ok),
                ["app_erros"] = Lista(erros)
            };

            // Grava num .tmp e renomeia: o celular nunca lê um arquivo pela metade
            string json = resumo.ToJsonString(new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            string tmp = ArquivoResumo + ".tmp";
            File.WriteAllText(tmp, json, new UTF8Encoding(false));
            File.Move(tmp, ArquivoResumo, overwrite: true);
        }

        // ================================================================ ids já processados

        private static bool JaProcessado(string id) =>
            Db.EscalarLong("SELECT COUNT(*) FROM celular_app WHERE id=@i;", ("@i", id)) > 0;

        private static void Registrar(string id, string situacao, string motivo) =>
            Db.Executar("INSERT OR REPLACE INTO celular_app (id, situacao, motivo, data) VALUES (@i, @s, @m, @d);",
                ("@i", id), ("@s", situacao), ("@m", motivo), ("@d", Db.Data(DateTime.Today)));

        private static (List<string> Ok, List<string> Erros) Processados(int dias)
        {
            var linhas = Db.Consultar("SELECT id, situacao FROM celular_app WHERE data >= @d AND id NOT LIKE 'arquivo:%';",
                r => (r.Str("id"), r.Str("situacao")), ("@d", Db.Data(DateTime.Today.AddDays(-dias))));
            return (linhas.Where(x => x.Item2 == "ok").Select(x => x.Item1).ToList(),
                    linhas.Where(x => x.Item2 == "erro").Select(x => x.Item1).ToList());
        }

        // ================================================================ arquivos

        /// <summary>Lê o JSON (UTF-8 com ou sem BOM). Nulo se o arquivo ainda está sendo gravado.</summary>
        private static string LerTexto(string arquivo)
        {
            try
            {
                using var fs = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var sr = new StreamReader(fs, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true);
                string t = sr.ReadToEnd();
                return string.IsNullOrWhiteSpace(t) ? null : t;
            }
            catch (IOException)
            {
                return null;
            }
        }

        private static void TentarApagar(string arquivo)
        {
            try { File.Delete(arquivo); } catch { }
        }

        private static void MoverParaErros(string arquivo, string motivo)
        {
            try
            {
                Directory.CreateDirectory(Erros);
                string destino = Path.Combine(Erros, Path.GetFileName(arquivo));
                File.Move(arquivo, destino, overwrite: true);
                File.WriteAllText(Path.ChangeExtension(destino, ".txt"), motivo ?? "", new UTF8Encoding(false));
            }
            catch { }
        }

        // ================================================================ conversões

        private static string Str(JsonObject j, string chave) =>
            j.TryGetPropertyValue(chave, out var n) && n is JsonValue v && v.TryGetValue(out string s) ? s : null;

        private static long? Long(JsonObject j, string chave)
        {
            if (!j.TryGetPropertyValue(chave, out var n) || n is not JsonValue v) return null;
            if (v.TryGetValue(out long l)) return l;
            if (v.TryGetValue(out double d)) return (long)Math.Round(d);
            if (v.TryGetValue(out string s) && long.TryParse(s, out l)) return l;
            return null;
        }

        private static DateTime? Data(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            string[] f = { "yyyy-MM-dd", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.FFFFFFF", "dd/MM/yyyy" };
            return DateTime.TryParseExact(s.Trim(), f, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.Date : null;
        }

        private static int? IdOuNulo(List<int> ids) => ids.Count > 0 ? ids[0] : null;

        private static string Normal(string s) => ExtratoServico.SemAcento(s ?? "").ToUpperInvariant().Trim();
        private static bool Igual(string a, string b) => Normal(a) == Normal(b);

        private static ContaBancaria Conta(string nome, List<ContaBancaria> contas) =>
            contas.FirstOrDefault(c => Igual(c.Nome, nome))
            ?? throw new InvalidOperationException($"conta \"{nome}\" não existe no programa");

        private static (int?, int?) AcharCategoria(string texto, string tipo, string desc, List<Categoria> categorias,
            Dictionary<string, (int Cat, int? Sub)> regras)
        {
            if (!string.IsNullOrWhiteSpace(texto))
            {
                var partes = Regex.Split(texto, @"\s*(?:›|>|/| - |–|—)\s*").Where(p => p.Length > 0).ToList();
                var cat = categorias.FirstOrDefault(c => c.Tipo == tipo && Igual(c.Nome, partes[0]));
                if (cat != null)
                {
                    var sub = partes.Count > 1 ? cat.Subcategorias.FirstOrDefault(s => Igual(s.Nome, partes[1])) : null;
                    return (cat.Id, sub?.Id);
                }
                // Pode ter vindo só a subcategoria ("Mercado")
                foreach (var c in categorias.Where(x => x.Tipo == tipo))
                {
                    var s = c.Subcategorias.FirstOrDefault(x => Igual(x.Nome, partes[0]));
                    if (s != null) return (c.Id, s.Id);
                }
            }
            var sug = ExtratoServico.Sugerir(desc, tipo, regras, categorias);
            if (sug != null) return (sug.CategoriaId, sug.SubcategoriaId);
            var outros = categorias.FirstOrDefault(c => c.Tipo == tipo && Normal(c.Nome).StartsWith("OUTR"));
            if (outros != null) return (outros.Id, null);
            throw new InvalidOperationException($"categoria \"{texto}\" não existe no programa");
        }

        private static string Forma(string forma, string tipo)
        {
            if (string.IsNullOrWhiteSpace(forma)) return tipo == "D" ? FormaPagamento.Padrao : null;
            if (Igual(forma, "Transferência") || Igual(forma, "TED") || Igual(forma, "DOC")) return "TED/DOC";
            return FormaPagamento.Opcoes.FirstOrDefault(f => Igual(f, forma)) ?? (tipo == "D" ? FormaPagamento.Padrao : null);
        }
    }
}
