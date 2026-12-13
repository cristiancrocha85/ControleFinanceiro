using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Repositorios;

namespace ControleFinanceiro.Servicos
{
    /// <summary>
    /// Atualização automática pelo GitHub (só na versão Oficial).
    ///
    /// Ao abrir, o programa consulta a última "Release" do repositório. Se a versão dela (a tag, ex.: v2.3.0)
    /// for maior que a deste programa, pergunta se quer atualizar; baixa o instalador (.exe anexado na Release),
    /// fecha o programa (fazendo o backup e a sincronização normais) e roda o instalador em modo silencioso,
    /// que reabre o programa já atualizado. Os dados não são tocados.
    /// </summary>
    public static class AtualizacaoServico
    {
        public const string Repositorio = "cristiancrocha85/ControleFinanceiro";
        public const string PaginaReleases = "https://github.com/" + Repositorio + "/releases";

        private static readonly HttpClient Http = CriarCliente();

        private static HttpClient CriarCliente()
        {
            var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            c.DefaultRequestHeaders.UserAgent.ParseAdd("ControleFinanceiro-Atualizador");
            c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            return c;
        }

        public class Novidade
        {
            public Version Versao { get; set; }
            public string Notas { get; set; }
            public string UrlInstalador { get; set; }
            public string NomeArquivo { get; set; }
            public long Tamanho { get; set; }
        }

        public static Version VersaoAtual
        {
            get
            {
                var v = typeof(AtualizacaoServico).Assembly.GetName().Version ?? new Version(0, 0, 0);
                return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            }
        }

        /// <summary>A versão de Teste (rodando pelo Visual Studio) nunca se atualiza sozinha.</summary>
        public static bool Disponivel => !Ambiente.EhTeste;

        /// <summary>Consulta o GitHub. Nulo se já está na última versão (ou se não há Release com instalador).</summary>
        public static async Task<Novidade> VerificarAsync()
        {
            using var resp = await Http.GetAsync($"https://api.github.com/repos/{Repositorio}/releases/latest");
            if ((int)resp.StatusCode == 404) return null; // ainda não há nenhuma Release publicada
            resp.EnsureSuccessStatusCode();

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var raiz = doc.RootElement;
            ConfigRepo.Gravar("atualizacao_verificada_em", DateTime.Now.ToString("dd/MM/yyyy HH:mm"));

            var versao = LerVersao(raiz.TryGetProperty("tag_name", out var t) ? t.GetString() : null);
            if (versao == null || versao <= VersaoAtual) return null;

            if (!raiz.TryGetProperty("assets", out var assets)) return null;
            foreach (var a in assets.EnumerateArray())
            {
                string nome = a.GetProperty("name").GetString() ?? "";
                if (!nome.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                return new Novidade
                {
                    Versao = versao,
                    Notas = raiz.TryGetProperty("body", out var b) ? (b.GetString() ?? "").Trim() : "",
                    UrlInstalador = a.GetProperty("browser_download_url").GetString(),
                    NomeArquivo = nome,
                    Tamanho = a.TryGetProperty("size", out var s) ? s.GetInt64() : 0
                };
            }
            return null; // Release sem o instalador anexado
        }

        /// <summary>"v2.3.0", "2.3", "versao-2.3.0" → 2.3.0</summary>
        public static Version LerVersao(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return null;
            var m = System.Text.RegularExpressions.Regex.Match(tag, @"\d+(\.\d+){1,3}");
            if (!m.Success || !Version.TryParse(m.Value, out var v)) return null;
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }

        /// <summary>Baixa o instalador para a pasta temporária. progresso recebe de 0 a 100.</summary>
        public static async Task<string> BaixarAsync(Novidade n, IProgress<int> progresso = null)
        {
            string pasta = Path.Combine(Path.GetTempPath(), "ControleFinanceiro", "atualizacao");
            Directory.CreateDirectory(pasta);
            string destino = Path.Combine(pasta, $"Instalador Controle Financeiro {n.Versao}.exe");

            using var resp = await Http.GetAsync(n.UrlInstalador, HttpCompletionOption.ResponseHeadersRead);
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? n.Tamanho;
            string tmp = destino + ".baixando";
            await using (var origem = await resp.Content.ReadAsStreamAsync())
            await using (var arq = File.Create(tmp))
            {
                var buffer = new byte[81920];
                long lido = 0;
                int ultimo = -1, q;
                while ((q = await origem.ReadAsync(buffer)) > 0)
                {
                    await arq.WriteAsync(buffer.AsMemory(0, q));
                    lido += q;
                    if (total > 0)
                    {
                        int pct = (int)(lido * 100 / total);
                        if (pct != ultimo) progresso?.Report(ultimo = pct);
                    }
                }
            }
            if (total > 0 && new FileInfo(tmp).Length != total)
                throw new IOException("O download veio incompleto. Tente de novo.");
            File.Move(tmp, destino, overwrite: true);
            return destino;
        }

        /// <summary>
        /// Agenda o instalador para rodar assim que este programa terminar de fechar (depois do backup e da
        /// sincronização) e fecha o programa. O instalador roda em silêncio e reabre o programa no fim.
        /// </summary>
        public static void InstalarEFechar(string instalador)
        {
            int pid = Environment.ProcessId;
            string arq = instalador.Replace("'", "''");
            string comando =
                $"Wait-Process -Id {pid} -ErrorAction SilentlyContinue; " +
                $"Start-Process -FilePath '{arq}' -ArgumentList '/SILENT','/SUPPRESSMSGBOXES','/NORESTART','/CLOSEAPPLICATIONS'";
            Process.Start(new ProcessStartInfo("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command \"{comando}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            });
            System.Windows.Application.Current.MainWindow?.Close();
        }

        public static void AbrirPaginaReleases() =>
            Process.Start(new ProcessStartInfo(PaginaReleases) { UseShellExecute = true });
    }
}
