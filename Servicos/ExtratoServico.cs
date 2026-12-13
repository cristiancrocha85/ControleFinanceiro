using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Modelos;
using ControleFinanceiro.Repositorios;

namespace ControleFinanceiro.Servicos
{
    /// <summary>Um lançamento lido do extrato do banco.</summary>
    public class ItemExtrato
    {
        public DateTime Data { get; set; }
        public string Descricao { get; set; }
        /// <summary>Positivo = entrou dinheiro; negativo = saiu.</summary>
        public decimal Valor { get; set; }
        public string IdExterno { get; set; }
    }

    /// <summary>
    /// Lê extratos OFX e CSV (Nubank, Inter e a maioria dos bancos), sugere categorias
    /// e identifica o que já foi lançado antes.
    /// </summary>
    public static class ExtratoServico
    {
        static ExtratoServico()
        {
            // Necessário para ler arquivos em Windows-1252 (comum em OFX de bancos brasileiros)
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        }

        // ================================================================ leitura

        public static List<ItemExtrato> Ler(string arquivo)
        {
            byte[] bytes = File.ReadAllBytes(arquivo);
            string texto = Decodificar(bytes);

            var itens = texto.IndexOf("<STMTTRN>", StringComparison.OrdinalIgnoreCase) >= 0
                ? LerOfx(texto)
                : LerCsv(texto);

            if (itens.Count == 0)
                throw new InvalidOperationException(
                    "Não encontrei lançamentos nesse arquivo. Use o extrato da CONTA exportado em OFX ou CSV.\n\n" +
                    "Se o arquivo veio do banco e mesmo assim não funcionou, me mande um exemplo (pode apagar os valores) para eu ajustar o leitor.");
            return itens.OrderBy(i => i.Data).ToList();
        }

        private static string Decodificar(byte[] bytes)
        {
            // UTF-8 com BOM
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return new UTF8Encoding(false).GetString(bytes, 3, bytes.Length - 3);

            string ascii = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 600)).ToUpperInvariant();
            if (ascii.Contains("CHARSET:1252") || ascii.Contains("ENCODING:USASCII"))
                return Encoding.GetEncoding(1252).GetString(bytes);

            // Tenta UTF-8; se tiver bytes inválidos, usa Windows-1252
            try
            {
                return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                return Encoding.GetEncoding(1252).GetString(bytes);
            }
        }

        // ---------------------------------------------------------------- OFX

        private static readonly Regex BlocoOfx = new Regex(@"<STMTTRN>(.*?)(</STMTTRN>|(?=<STMTTRN>)|</BANKTRANLIST>)",
            RegexOptions.Singleline | RegexOptions.IgnoreCase);

        private static string CampoOfx(string bloco, string tag)
        {
            var m = Regex.Match(bloco, "<" + tag + @">([^<\r\n]*)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }

        private static List<ItemExtrato> LerOfx(string texto)
        {
            var lista = new List<ItemExtrato>();
            foreach (Match m in BlocoOfx.Matches(texto))
            {
                string b = m.Groups[1].Value;
                string data = CampoOfx(b, "DTPOSTED");
                string valor = CampoOfx(b, "TRNAMT");
                if (data == null || valor == null || data.Length < 8) continue;
                if (!DateTime.TryParseExact(data.Substring(0, 8), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                    continue;
                if (!LerNumero(valor, out decimal v)) continue;

                string memo = CampoOfx(b, "MEMO");
                string nome = CampoOfx(b, "NAME");
                string desc = !string.IsNullOrWhiteSpace(memo) ? memo : nome;
                if (!string.IsNullOrWhiteSpace(memo) && !string.IsNullOrWhiteSpace(nome) && !memo.Contains(nome, StringComparison.OrdinalIgnoreCase))
                    desc = nome + " — " + memo;

                lista.Add(new ItemExtrato
                {
                    Data = d,
                    Valor = v,
                    Descricao = Limpar(desc) ?? "(sem descrição)",
                    IdExterno = CampoOfx(b, "FITID")
                });
            }
            return lista;
        }

        // ---------------------------------------------------------------- CSV

        private static List<ItemExtrato> LerCsv(string texto)
        {
            var linhas = texto.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
                .Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
            if (linhas.Count == 0) return new List<ItemExtrato>();

            // O cabeçalho pode não ser a primeira linha (o Inter coloca informações da conta antes)
            int iCab = -1;
            char sep = ',';
            for (int i = 0; i < Math.Min(linhas.Count, 15); i++)
            {
                string l = SemAcento(linhas[i]).ToLowerInvariant();
                if ((l.Contains("data") || l.Contains("date")) && (l.Contains("valor") || l.Contains("amount")))
                {
                    iCab = i;
                    sep = linhas[i].Count(c => c == ';') >= linhas[i].Count(c => c == ',') ? ';' : ',';
                    if (!linhas[i].Contains(';') && linhas[i].Contains('\t')) sep = '\t';
                    break;
                }
            }
            if (iCab < 0) return new List<ItemExtrato>();

            var cab = Dividir(linhas[iCab], sep).Select(c => SemAcento(c).ToLowerInvariant().Trim()).ToList();
            int cData = cab.FindIndex(c => c.StartsWith("data") || c == "date");
            int cValor = cab.FindIndex(c => c.StartsWith("valor") || c == "amount");
            int cDesc = cab.FindIndex(c => c.Contains("descri") || c == "title");
            int cHist = cab.FindIndex(c => c.Contains("histor") || (c.Contains("lancamento") && !c.StartsWith("data")));
            if (cDesc < 0) { cDesc = cHist; cHist = -1; }
            int cId = cab.FindIndex(c => c.Contains("identificador") || c == "id");
            if (cData < 0 || cValor < 0) return new List<ItemExtrato>();

            var lista = new List<ItemExtrato>();
            var vistos = new Dictionary<string, int>();
            for (int i = iCab + 1; i < linhas.Count; i++)
            {
                var col = Dividir(linhas[i], sep);
                if (col.Count <= Math.Max(cData, cValor)) continue;
                if (!LerData(col[cData], out DateTime d)) continue;
                if (!LerNumero(col[cValor], out decimal v)) continue;
                string desc = cDesc >= 0 && cDesc < col.Count ? Limpar(col[cDesc]) : null;
                // Inter: "Histórico" = tipo (Pix enviado...) e "Descrição" = com quem; junta os dois
                string hist = cHist >= 0 && cHist < col.Count ? Limpar(col[cHist]) : null;
                if (hist != null && desc != null && !desc.Contains(hist, StringComparison.OrdinalIgnoreCase)) desc = hist + " — " + desc;
                else if (desc == null) desc = hist;
                string id = cId >= 0 && cId < col.Count && !string.IsNullOrWhiteSpace(col[cId]) ? col[cId].Trim() : null;

                if (id == null)
                {
                    // Sem identificador no arquivo: cria um a partir dos dados (repetições iguais no mesmo dia ganham um número)
                    string baseId = $"{d:yyyyMMdd}|{v.ToString(CultureInfo.InvariantCulture)}|{desc}";
                    vistos.TryGetValue(baseId, out int n);
                    vistos[baseId] = n + 1;
                    id = "csv:" + Hash(baseId + "|" + n);
                }

                lista.Add(new ItemExtrato { Data = d, Valor = v, Descricao = desc ?? "(sem descrição)", IdExterno = id });
            }
            return lista;
        }

        /// <summary>Divide uma linha de CSV respeitando aspas.</summary>
        internal static List<string> Dividir(string linha, char sep)
        {
            var campos = new List<string>();
            var atual = new StringBuilder();
            bool aspas = false;
            for (int i = 0; i < linha.Length; i++)
            {
                char c = linha[i];
                if (c == '"')
                {
                    if (aspas && i + 1 < linha.Length && linha[i + 1] == '"') { atual.Append('"'); i++; }
                    else aspas = !aspas;
                }
                else if (c == sep && !aspas)
                {
                    campos.Add(atual.ToString());
                    atual.Clear();
                }
                else atual.Append(c);
            }
            campos.Add(atual.ToString());
            return campos;
        }

        private static bool LerData(string s, out DateTime d)
        {
            s = (s ?? "").Trim().Trim('"');
            string[] formatos = { "dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "dd/MM/yy", "dd-MM-yyyy", "yyyy-MM-dd HH:mm:ss", "dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy HH:mm" };
            return DateTime.TryParseExact(s, formatos, CultureInfo.InvariantCulture, DateTimeStyles.None, out d);
        }

        /// <summary>
        /// Lê "-1.234,56", "-1234.56", "R$ 1.234,56", "1,234.56"...
        /// O último separador (vírgula ou ponto) é tratado como separador decimal.
        /// </summary>
        public static bool LerNumero(string s, out decimal valor)
        {
            valor = 0m;
            if (string.IsNullOrWhiteSpace(s)) return false;
            string t = s.Replace("R$", "").Replace(" ", "").Replace(" ", "").Replace("\"", "").Trim();
            bool negativo = false;
            if (t.StartsWith("(") && t.EndsWith(")")) { negativo = true; t = t.Trim('(', ')'); }
            if (t.EndsWith("-")) { negativo = true; t = t.TrimEnd('-'); }
            if (t.StartsWith("-")) { negativo = !negativo; t = t.Substring(1); }
            if (t.StartsWith("+")) t = t.Substring(1);

            int ultVirgula = t.LastIndexOf(','), ultPonto = t.LastIndexOf('.');
            if (ultVirgula > ultPonto) t = t.Replace(".", "").Replace(',', '.');
            else t = t.Replace(",", "");

            if (!decimal.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out valor)) return false;
            if (negativo) valor = -valor;
            return true;
        }

        private static string Limpar(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = System.Net.WebUtility.HtmlDecode(s.Trim().Trim('"'));
            return Regex.Replace(s, @"\s+", " ");
        }

        private static string Hash(string s)
        {
            byte[] h = SHA1.HashData(Encoding.UTF8.GetBytes(s));
            return Convert.ToHexString(h).Substring(0, 16);
        }

        // ================================================================ categorias

        public static string SemAcento(string s)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            var normal = s.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(normal.Length);
            foreach (char c in normal)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        private static readonly string[] Prefixos =
        {
            "TRANSFERENCIA ENVIADA PELO PIX", "TRANSFERENCIA RECEBIDA PELO PIX", "TRANSFERENCIA ENVIADA", "TRANSFERENCIA RECEBIDA",
            "PIX ENVIADO", "PIX RECEBIDO", "PIX", "COMPRA NO DEBITO VIA NUPAY", "COMPRA NO DEBITO", "COMPRA NO CARTAO", "COMPRA",
            "PAGAMENTO DE BOLETO EFETUADO", "PAGAMENTO DE BOLETO", "PAGAMENTO EFETUADO", "PAGAMENTO", "DEBITO EM CONTA", "DEBITO",
            "CREDITO EM CONTA", "CREDITO", "PAG*", "PAG "
        };

        /// <summary>
        /// Chave usada para lembrar a categoria: descrição sem acentos, números e prefixos do banco,
        /// com no máximo 3 palavras. "Compra no débito - IFOOD *RESTAURANTE 123" → "IFOOD RESTAURANTE".
        /// </summary>
        public static string Chave(string descricao)
        {
            string s = SemAcento(descricao ?? "").ToUpperInvariant();
            bool mudou = true;
            while (mudou)
            {
                mudou = false;
                s = s.TrimStart(' ', '-', ':', '*', '–', '—');
                foreach (string p in Prefixos)
                    if (s.StartsWith(p, StringComparison.Ordinal)) { s = s.Substring(p.Length); mudou = true; break; }
            }
            s = Regex.Replace(s, @"[^A-Z ]", " ");
            var palavras = s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => p.Length > 1).Take(3);
            return string.Join(" ", palavras);
        }

        /// <summary>Palavras comuns em extratos → (categoria, subcategoria) com os nomes padrão do programa.</summary>
        private static readonly (string Palavra, string Categoria, string Sub)[] Dicas =
        {
            ("IFOOD", "Alimentação", "Delivery"), ("RAPPI", "Alimentação", "Delivery"), ("ZE DELIVERY", "Alimentação", "Delivery"),
            ("SUPERMERC", "Alimentação", "Mercado"), ("MERCADO", "Alimentação", "Mercado"), ("ATACADAO", "Alimentação", "Mercado"),
            ("ASSAI", "Alimentação", "Mercado"), ("CARREFOUR", "Alimentação", "Mercado"), ("PADARIA", "Alimentação", "Mercado"),
            ("RESTAURANTE", "Alimentação", "Restaurantes"), ("LANCHONETE", "Alimentação", "Restaurantes"),
            ("POSTO", "Transporte", "Combustível"), ("SHELL", "Transporte", "Combustível"), ("IPIRANGA", "Transporte", "Combustível"),
            ("PETROBRAS", "Transporte", "Combustível"), ("UBER", "Transporte", null), ("99APP", "Transporte", null), ("ESTACIONAMENTO", "Transporte", null),
            ("DROGA", "Saúde", "Farmácia"), ("FARMA", "Saúde", "Farmácia"), ("PAGUE MENOS", "Saúde", "Farmácia"),
            ("ACADEMIA", "Saúde", "Academia"), ("SMART FIT", "Saúde", "Academia"),
            ("NETFLIX", "Lazer", "Streaming"), ("SPOTIFY", "Lazer", "Streaming"), ("DISNEY", "Lazer", "Streaming"), ("PRIME VIDEO", "Lazer", "Streaming"),
            ("ALUGUEL", "Moradia", "Aluguel"), ("CONDOMINIO", "Moradia", "Condomínio"), ("ENERGIA", "Moradia", "Energia"),
            ("ENEL", "Moradia", "Energia"), ("CEMIG", "Moradia", "Energia"), ("COPEL", "Moradia", "Energia"), ("SABESP", "Moradia", "Água"),
            ("AGUA", "Moradia", "Água"), ("INTERNET", "Moradia", "Internet"), ("VIVO", "Moradia", "Internet"), ("CLARO", "Moradia", "Internet"),
            ("SALARIO", "Salário", "Mensal"), ("RENDIMENTO", "Rendimentos", null), ("RENDIMENTOS", "Rendimentos", null)
        };

        public class Sugestao
        {
            public int CategoriaId { get; set; }
            public int? SubcategoriaId { get; set; }
            public bool Aprendida { get; set; }
        }

        /// <summary>Sugere categoria: primeiro o que o usuário já escolheu antes; depois as palavras comuns.</summary>
        public static Sugestao Sugerir(string descricao, string tipo, Dictionary<string, (int Cat, int? Sub)> regras, List<Categoria> categorias)
        {
            string chave = Chave(descricao);
            if (chave.Length > 0 && regras.TryGetValue(chave, out var r) && categorias.Any(c => c.Id == r.Cat && c.Tipo == tipo))
                return new Sugestao { CategoriaId = r.Cat, SubcategoriaId = r.Sub, Aprendida = true };

            string texto = SemAcento(descricao ?? "").ToUpperInvariant();
            foreach (var (palavra, catNome, subNome) in Dicas)
            {
                if (!texto.Contains(SemAcento(palavra).ToUpperInvariant())) continue;
                var cat = categorias.FirstOrDefault(c => c.Tipo == tipo && string.Equals(SemAcento(c.Nome), SemAcento(catNome), StringComparison.OrdinalIgnoreCase));
                if (cat == null) continue;
                var sub = subNome == null ? null
                    : cat.Subcategorias.FirstOrDefault(s => string.Equals(SemAcento(s.Nome), SemAcento(subNome), StringComparison.OrdinalIgnoreCase));
                return new Sugestao { CategoriaId = cat.Id, SubcategoriaId = sub?.Id, Aprendida = false };
            }
            return null;
        }

        /// <summary>Forma de pagamento a partir da descrição do extrato.</summary>
        public static string AdivinharForma(string descricao, decimal valor)
        {
            string t = SemAcento(descricao ?? "").ToUpperInvariant();
            if (t.Contains("PIX")) return "Pix";
            if (t.Contains("BOLETO")) return "Boleto";
            if (t.Contains("TED") || t.Contains(" DOC ") || t.StartsWith("DOC ")) return "TED/DOC";
            if (t.Contains("SAQUE")) return "Dinheiro";
            if (t.Contains("CREDITO") && valor < 0) return "Crédito";
            return valor < 0 ? "Débito" : null;
        }

        // ================================================================ banco

        public static Dictionary<string, (int Cat, int? Sub)> Regras()
        {
            var dic = new Dictionary<string, (int, int?)>();
            foreach (var (chave, cat, sub) in Db.Consultar("SELECT chave, categoria_id, subcategoria_id FROM regras_categoria;",
                         r => (r.Str("chave"), r.Int("categoria_id"), r.IntN("subcategoria_id"))))
                dic[chave] = (cat, sub);
            return dic;
        }

        public static void Aprender(string descricao, int categoriaId, int? subcategoriaId)
        {
            string chave = Chave(descricao);
            if (chave.Length < 3) return;
            Db.Executar(@"
INSERT INTO regras_categoria (chave, categoria_id, subcategoria_id, usos) VALUES (@k, @c, @s, 1)
ON CONFLICT(chave) DO UPDATE SET categoria_id = excluded.categoria_id, subcategoria_id = excluded.subcategoria_id, usos = usos + 1;",
                ("@k", chave), ("@c", categoriaId), ("@s", Db.IdOuNulo(subcategoriaId)));
        }

        /// <summary>Já existe esse lançamento? (mesmo identificador do banco, ou mesma conta + data + valor + tipo)</summary>
        public static HashSet<int> Duplicados(int contaId, List<ItemExtrato> itens)
        {
            var resultado = new HashSet<int>();
            if (itens.Count == 0) return resultado;
            DateTime de = itens.Min(i => i.Data), ate = itens.Max(i => i.Data);

            var ids = new HashSet<string>(Db.Consultar("SELECT id_externo FROM lancamentos WHERE id_externo IS NOT NULL AND conta_id = @c;",
                r => r.Str("id_externo"), ("@c", contaId)));

            // Lançamentos já existentes da conta no período: cada um "casa" com no máximo um item do extrato
            var existentes = Db.Consultar(@"
SELECT data, tipo, valor FROM lancamentos WHERE conta_id = @c AND data BETWEEN @de AND @ate AND tipo IN ('R','D');",
                r => (Data: r.Str("data"), Tipo: r.Str("tipo"), Valor: r.Long("valor")),
                ("@c", contaId), ("@de", Db.Data(de)), ("@ate", Db.Data(ate)))
                .GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());

            for (int i = 0; i < itens.Count; i++)
            {
                var it = itens[i];
                if (!string.IsNullOrEmpty(it.IdExterno) && ids.Contains(it.IdExterno)) { resultado.Add(i); continue; }
                var chave = (Data: Db.Data(it.Data), Tipo: it.Valor < 0 ? "D" : "R", Valor: Dinheiro.ParaCentavos(Math.Abs(it.Valor)));
                if (existentes.TryGetValue(chave, out int n) && n > 0)
                {
                    existentes[chave] = n - 1;
                    resultado.Add(i);
                }
            }
            return resultado;
        }
    }
}
