using System.Data.SQLite;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using ControleFinanceiro.Infra;

namespace ControleFinanceiro.Servicos
{
    /// <summary>
    /// Sincronização do banco entre computadores pelo OneDrive ou Dropbox (mesmo modelo do Campanha FC).
    ///
    /// - O programa SEMPRE trabalha no banco do computador (%LocalAppData%\ControleFinanceiro\financeiro.db).
    /// - Ao FECHAR: se houve alteração, faz o backup e manda uma cópia para &lt;nuvem&gt;\Controle Financeiro\financeiro.db,
    ///   junto com "sync.info" (quem enviou, quando, versão e código de conferência).
    /// - Ao ABRIR: se a cópia da nuvem for mais nova (de outro computador), atualiza o banco do computador
    ///   (antes guarda um backup do banco local).
    /// - Os avisos só aparecem com 2 ou mais computadores (lista em "computadores.txt" na pasta da nuvem).
    /// - No programa de TESTE a sincronização fica sempre desligada.
    /// </summary>
    public static class SincronizacaoServico
    {
        public const string OneDrive = "OneDrive";
        public const string Dropbox = "Dropbox";
        private const string NomePasta = "Controle Financeiro";
        private const string NomeInfo = "sync.info";
        private const string NomeComputadores = "computadores.txt";
        private const string NomeEmUso = "em_uso.txt";

        private static string Este => Environment.MachineName;
        private static string NomeBanco => Ambiente.NomeArquivoBanco;

        // ---------------- preferências deste computador (fora do banco)
        public static bool Ativa => !Ambiente.EhTeste && PreferenciasLocais.Ler("SyncAtivo", "0") == "1" && Directory.Exists(PastaNuvem ?? "");
        public static bool Ligada => !Ambiente.EhTeste && PreferenciasLocais.Ler("SyncAtivo", "0") == "1";
        public static string Servico => PreferenciasLocais.Ler("SyncServico", "");
        public static string PastaNuvem
        {
            get { string p = PreferenciasLocais.Ler("SyncPasta", ""); return string.IsNullOrWhiteSpace(p) ? null : p; }
        }

        private static long VersaoLocal
        {
            get => long.TryParse(PreferenciasLocais.Ler("SyncVersao", "0"), out long v) ? v : 0;
            set => PreferenciasLocais.Gravar("SyncVersao", value.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>Data de modificação do banco do computador logo depois da última sincronização.</summary>
        private static long MarcaLocal
        {
            get => long.TryParse(PreferenciasLocais.Ler("SyncMarcaLocal", "0"), out long v) ? v : 0;
            set => PreferenciasLocais.Gravar("SyncMarcaLocal", value.ToString(CultureInfo.InvariantCulture));
        }

        private static string BancoLocal => Ambiente.CaminhoBanco;
        private static string BancoNuvem => Path.Combine(PastaNuvem, NomeBanco);

        // =================================================================
        // Onde estão o OneDrive e o Dropbox neste computador
        // =================================================================
        public static Dictionary<string, string> ServicosInstalados()
        {
            var r = new Dictionary<string, string>();
            string od = PastaOneDrive();
            if (od != null) r[OneDrive] = od;
            string db = PastaDropbox();
            if (db != null) r[Dropbox] = db;
            return r;
        }

        private static string PastaOneDrive()
        {
            var candidatos = new List<string>
            {
                Environment.GetEnvironmentVariable("OneDriveConsumer"),
                Environment.GetEnvironmentVariable("OneDrive")
            };
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\OneDrive\Accounts\Personal"))
                    candidatos.Add(k?.GetValue("UserFolder") as string);
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\OneDrive\Accounts\Business1"))
                    candidatos.Add(k?.GetValue("UserFolder") as string);
            }
            catch { }
            return candidatos.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && Directory.Exists(p));
        }

        private static string PastaDropbox()
        {
            foreach (var pasta in new[] { Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData })
            {
                try
                {
                    string info = Path.Combine(Environment.GetFolderPath(pasta), "Dropbox", "info.json");
                    if (!File.Exists(info)) continue;
                    var m = Regex.Match(File.ReadAllText(info), "\"path\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                    if (m.Success)
                    {
                        string caminho = Regex.Unescape(m.Groups[1].Value);
                        if (Directory.Exists(caminho)) return caminho;
                    }
                }
                catch { }
            }
            return null;
        }

        // =================================================================
        // Ligar / desligar
        // =================================================================

        /// <summary>Pergunta na primeira vez que o programa abre (se achar OneDrive ou Dropbox). Chamado antes de abrir o banco.</summary>
        public static void OferecerNaPrimeiraVez()
        {
            if (Ambiente.EhTeste || PreferenciasLocais.Ler("SyncPerguntado", "0") == "1") return;
            var servicos = ServicosInstalados();
            if (servicos.Count == 0) return; // sem nuvem: nem pergunta (fica para Configurações)

            PreferenciasLocais.Gravar("SyncPerguntado", "1");
            string nomes = string.Join(" e o ", servicos.Keys);
            if (Mensagens.Confirmar("Encontrei o " + nomes + " neste computador.\n\n" +
                                    "Quer sincronizar o banco de dados por ele? Assim você usa o Controle Financeiro em mais de um computador " +
                                    "(por exemplo, no PC e no notebook) com os mesmos dados.\n\n" +
                                    "Dá para ligar ou desligar depois em Configurações › Sincronização entre computadores.",
                    "Sincronização", "Sincronizar", "Agora não"))
                Ligar(false);
        }

        /// <summary>
        /// Liga a sincronização (pergunta o serviço se houver os dois). Devolve true se o banco do computador
        /// foi trocado pelo da nuvem (com o programa aberto, ele precisa reiniciar).
        /// </summary>
        public static bool Ligar(bool programaAberto)
        {
            var servicos = ServicosInstalados();
            if (servicos.Count == 0)
            {
                Mensagens.Atencao("Não encontrei o OneDrive nem o Dropbox neste computador.\n\nInstale um deles, entre na sua conta e tente de novo.",
                    "Sincronização");
                return false;
            }

            string servico = servicos.Keys.First();
            if (servicos.Count > 1)
            {
                var r = Mensagens.Perguntar("Encontrei o OneDrive e o Dropbox. Por qual deles quer sincronizar o banco de dados?\n\n" +
                                            "Use o mesmo serviço em todos os computadores.",
                    "Sincronização", "Usar o OneDrive", "Usar o Dropbox");
                if (r == Mensagens.Resposta.Cancelar) return false;
                servico = r == Mensagens.Resposta.Primeira ? OneDrive : Dropbox;
            }

            string pasta = Path.Combine(servicos[servico], NomePasta);
            Directory.CreateDirectory(pasta);
            PreferenciasLocais.Gravar("SyncServico", servico);
            PreferenciasLocais.Gravar("SyncPasta", pasta);
            PreferenciasLocais.Gravar("SyncAtivo", "1");
            PreferenciasLocais.Gravar("SyncPerguntado", "1");

            bool trocou = false;
            var info = LerInfo();
            if (File.Exists(BancoNuvem) && info != null)
            {
                // Já existe banco na nuvem (de outro computador): usar esse ou mandar o deste?
                bool usarNuvem = true;
                if (File.Exists(BancoLocal))
                {
                    var r = Mensagens.Perguntar("Já existe um banco compartilhado no " + servico + ", enviado por " + info.Computador +
                                                " em " + info.Data.ToString("dd/MM/yyyy 'às' HH:mm") + ".\n\n" +
                                                "Qual banco este computador deve usar?\n\n" +
                                                "O que não for escolhido fica guardado na pasta de backup.",
                        "Sincronização", "Usar o da nuvem", "Usar o deste computador");
                    usarNuvem = r != Mensagens.Resposta.Segunda;
                }
                if (usarNuvem)
                {
                    ComEspera(() => Baixar(info));
                    trocou = true;
                }
                else
                {
                    ComEspera(() =>
                    {
                        GuardarCopiaDaNuvem(info);
                        Enviar();
                    });
                }
            }
            else if (File.Exists(BancoLocal))
            {
                ComEspera(Enviar);
            }
            RegistrarComputador();
            if (programaAberto) MarcarUso();

            Mensagens.Atencao("Sincronização ligada pelo " + servico + ".\n\nPasta: " + pasta +
                              (trocou && programaAberto ? "\n\nO programa vai reiniciar para carregar os dados da nuvem." : ""),
                "Sincronização");
            return trocou;
        }

        public static void Desligar()
        {
            try { if (PastaNuvem != null) RemoverComputador(Este); } catch { }
            try { LiberarUso(); } catch { }
            PreferenciasLocais.Gravar("SyncAtivo", "0");
        }

        // =================================================================
        // Ao abrir e ao fechar
        // =================================================================

        /// <summary>Chamado no início do programa, antes de abrir o banco.</summary>
        public static void AoAbrir()
        {
            if (!Ativa) return;
            try
            {
                bool varios = Computadores().Any(c => !Igual(c, Este));
                var info = LerInfo();

                // Aberto em outro computador?
                string emUso = QuemEstaUsando();
                if (varios && emUso != null)
                    Mensagens.Atencao("O Controle Financeiro parece estar aberto em " + emUso + ".\n\n" +
                                      "Use em um computador de cada vez: feche lá antes de lançar aqui, senão os dados podem ficar diferentes.",
                        "Sincronização");

                if (info != null && File.Exists(BancoNuvem) && info.Versao > VersaoLocal && !Igual(info.Computador, Este))
                {
                    // A cópia da nuvem chegou inteira? (o código de conferência bate)
                    while (Hash(BancoNuvem) != info.Hash)
                    {
                        if (!varios) return;
                        var r = Mensagens.Perguntar("Há alterações de " + info.Computador + " (" + info.Data.ToString("dd/MM 'às' HH:mm") +
                                                    ") que ainda não chegaram completamente a este computador.\n\n" +
                                                    "Aguarde o " + Servico + " terminar de sincronizar e clique em \"Tentar de novo\".",
                            "Sincronização", "Tentar de novo", "Abrir com os dados deste computador");
                        if (r != Mensagens.Resposta.Primeira) return;
                        info = LerInfo();
                        if (info == null) return;
                    }

                    if (LocalAlterado())
                    {
                        // Os dois lados mudaram: o usuário escolhe.
                        var r = Mensagens.Perguntar("O banco foi alterado neste computador e também em " + info.Computador +
                                                    " (" + info.Data.ToString("dd/MM 'às' HH:mm") + ") desde a última sincronização.\n\n" +
                                                    "Qual você quer manter? O outro fica guardado na pasta de backup.",
                            "Sincronização", "Usar o de " + info.Computador, "Manter o deste computador");
                        if (r == Mensagens.Resposta.Primeira)
                        {
                            var i1 = info;
                            ComEspera(() => Baixar(i1));
                        }
                        else
                            GuardarCopiaDaNuvem(info); // o deste computador vai para a nuvem ao fechar
                    }
                    else
                    {
                        var i2 = info;
                        ComEspera(() => Baixar(i2));
                        if (varios)
                            Mensagens.Atencao("Dados atualizados com as alterações de " + info.Computador + " (" +
                                              info.Data.ToString("dd/MM/yyyy 'às' HH:mm") + ").", "Sincronização");
                    }
                }
                MarcarUso();
            }
            catch (Exception ex)
            {
                Mensagens.Atencao("Não foi possível sincronizar com a nuvem ao abrir. O programa vai usar os dados deste computador.\n\n" + ex.Message,
                    "Sincronização");
            }
        }

        /// <summary>Chamado ao fechar. "antes" = backup automático.</summary>
        public static void AoFechar(Action antes)
        {
            if (!Ativa)
            {
                antes?.Invoke();
                return;
            }

            bool enviar = false;
            InfoNuvem guardar = null;
            try
            {
                var info = LerInfo();
                bool varios = Computadores().Any(c => !Igual(c, Este));
                if (LocalAlterado() || !File.Exists(BancoNuvem))
                {
                    enviar = true;
                    // Outro computador enviou dados enquanto este estava aberto?
                    if (info != null && info.Versao > VersaoLocal && !Igual(info.Computador, Este) && varios)
                    {
                        bool sim = Mensagens.Confirmar(info.Computador + " enviou alterações para a nuvem (" + info.Data.ToString("dd/MM 'às' HH:mm") +
                                                       ") enquanto o programa estava aberto aqui.\n\n" +
                                                       "Enviar os dados deste computador mesmo assim? Os de " + info.Computador +
                                                       " ficam guardados na pasta de backup.\n\n" +
                                                       "Se escolher \"Não enviar\", você decide qual manter na próxima vez que abrir.",
                            "Sincronização", "Enviar", "Não enviar");
                        if (sim) guardar = info;
                        else enviar = false;
                    }
                }
            }
            catch { }

            ComEspera(() =>
            {
                try { antes?.Invoke(); } catch { }
                try
                {
                    if (guardar != null) GuardarCopiaDaNuvem(guardar);
                    if (enviar) Enviar();
                    RegistrarComputador();
                    LiberarUso();
                }
                catch { }
            });
        }

        private static void ComEspera(Action trabalho)
        {
            var antes = Mouse.OverrideCursor;
            Mouse.OverrideCursor = Cursors.Wait;
            try { trabalho(); }
            finally { Mouse.OverrideCursor = antes; }
        }

        /// <summary>Fecha e abre o programa de novo (depois de trocar o banco pelo da nuvem).</summary>
        public static void Reiniciar()
        {
            string exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe)) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
            Application.Current.Shutdown();
        }

        // =================================================================
        // Cópias
        // =================================================================

        /// <summary>Cópia segura de um banco SQLite (mesmo aberto), pela própria SQLite.</summary>
        private static void CopiarBanco(string origem, string destino)
        {
            SQLiteConnection.ClearAllPools();
            string temp = destino + ".tmp";
            if (File.Exists(temp)) File.Delete(temp);
            using (var o = new SQLiteConnection(new SQLiteConnectionStringBuilder { DataSource = origem, ReadOnly = true, Pooling = false }.ToString()))
            using (var d = new SQLiteConnection(new SQLiteConnectionStringBuilder { DataSource = temp, Pooling = false }.ToString()))
            {
                o.Open();
                d.Open();
                o.BackupDatabase(d, "main", "main", -1, null, 0);
            }
            SQLiteConnection.ClearAllPools();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            File.Copy(temp, destino, true);
            File.Delete(temp);
        }

        private static void Enviar()
        {
            if (!File.Exists(BancoLocal)) return;
            var atual = LerInfo();
            long nova = Math.Max(atual?.Versao ?? 0, VersaoLocal) + 1;

            string temp = Path.Combine(Path.GetTempPath(), "ControleFinanceiro_envio.db");
            CopiarBanco(BancoLocal, temp);
            string hash = Hash(temp);
            File.Copy(temp, BancoNuvem, true);
            try { File.Delete(temp); } catch { }

            GravarInfo(new InfoNuvem { Computador = Este, Data = DateTime.Now, Versao = nova, Hash = hash });
            VersaoLocal = nova;
            MarcaLocal = File.GetLastWriteTimeUtc(BancoLocal).Ticks;
        }

        private static void Baixar(InfoNuvem info)
        {
            try { if (File.Exists(BancoLocal)) BackupServico.Fazer(); } catch { } // guarda o banco deste computador antes
            Directory.CreateDirectory(Path.GetDirectoryName(BancoLocal));
            CopiarBanco(BancoNuvem, BancoLocal);
            VersaoLocal = info.Versao;
            MarcaLocal = File.GetLastWriteTimeUtc(BancoLocal).Ticks;
        }

        /// <summary>Guarda a cópia da nuvem junto dos backups (quando ela vai ser substituída).</summary>
        private static void GuardarCopiaDaNuvem(InfoNuvem info)
        {
            if (!File.Exists(BancoNuvem)) return;
            string pasta;
            try { pasta = BackupServico.Pasta; } catch { pasta = Ambiente.PastaBackupPadrao; }
            Directory.CreateDirectory(pasta);
            string nome = "Nuvem_" + Limpar(info?.Computador ?? "outro") + "_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".db";
            CopiarBanco(BancoNuvem, Path.Combine(pasta, nome));
            if (info != null) VersaoLocal = Math.Max(VersaoLocal, info.Versao);
        }

        private static bool LocalAlterado() =>
            File.Exists(BancoLocal) && File.GetLastWriteTimeUtc(BancoLocal).Ticks != MarcaLocal;

        private static string Hash(string arquivo)
        {
            using var sha = SHA1.Create();
            using var fs = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return Convert.ToHexString(sha.ComputeHash(fs));
        }

        private static string Limpar(string nome)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) nome = nome.Replace(c, '_');
            return nome;
        }

        private static bool Igual(string a, string b) => string.Equals(a?.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

        // =================================================================
        // sync.info (quem enviou, quando, versão e código de conferência)
        // =================================================================
        private class InfoNuvem
        {
            public string Computador = "";
            public DateTime Data;
            public long Versao;
            public string Hash = "";
        }

        /// <summary>O Teste e o Oficial usam arquivos diferentes; o Oficial mantém o nome "sync.info".</summary>
        private static string ArquivoInfo => Path.Combine(PastaNuvem, Ambiente.EhTeste ? "sync_teste.info" : NomeInfo);

        private static InfoNuvem LerInfo()
        {
            if (!File.Exists(ArquivoInfo)) return null;
            var info = new InfoNuvem();
            foreach (string linha in File.ReadAllLines(ArquivoInfo))
            {
                int i = linha.IndexOf('=');
                if (i <= 0) continue;
                string k = linha.Substring(0, i).Trim(), v = linha.Substring(i + 1).Trim();
                switch (k)
                {
                    case "Computador": info.Computador = v; break;
                    case "Data": DateTime.TryParse(v, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out info.Data); break;
                    case "Versao": long.TryParse(v, out info.Versao); break;
                    case "Hash": info.Hash = v; break;
                }
            }
            return info;
        }

        private static void GravarInfo(InfoNuvem info) =>
            File.WriteAllLines(ArquivoInfo, new[]
            {
                "Computador=" + info.Computador,
                "Data=" + info.Data.ToString("o", CultureInfo.InvariantCulture),
                "Versao=" + info.Versao,
                "Hash=" + info.Hash
            });

        // =================================================================
        // Computadores que usam o banco e "em uso"
        // =================================================================
        public static List<string> Computadores()
        {
            if (PastaNuvem == null) return new List<string>();
            string arquivo = Path.Combine(PastaNuvem, NomeComputadores);
            if (!File.Exists(arquivo)) return new List<string>();
            return File.ReadAllLines(arquivo)
                .Select(l => l.Split(';')[0].Trim())
                .Where(n => n.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static void RegistrarComputador()
        {
            string arquivo = Path.Combine(PastaNuvem, NomeComputadores);
            var linhas = File.Exists(arquivo) ? File.ReadAllLines(arquivo).ToList() : new List<string>();
            linhas.RemoveAll(l => Igual(l.Split(';')[0], Este));
            linhas.Add(Este + ";" + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            File.WriteAllLines(arquivo, linhas);
        }

        public static void RemoverComputador(string nome)
        {
            string arquivo = Path.Combine(PastaNuvem, NomeComputadores);
            if (!File.Exists(arquivo)) return;
            var linhas = File.ReadAllLines(arquivo).ToList();
            linhas.RemoveAll(l => Igual(l.Split(';')[0], nome));
            File.WriteAllLines(arquivo, linhas);
        }

        public static string EsteComputador => Este;

        /// <summary>Texto do rodapé (nulo quando desligada).</summary>
        public static string TextoRodape()
        {
            if (!Ativa) return null;
            var outros = Computadores().Where(c => !Igual(c, Este)).ToList();
            if (outros.Count == 0) return "Cópia na nuvem: " + Servico;
            return "Sincronizado pelo " + Servico + " com " + string.Join(", ", outros);
        }

        private static void MarcarUso() =>
            File.WriteAllText(Path.Combine(PastaNuvem, NomeEmUso), Este + ";" + DateTime.Now.ToString("o", CultureInfo.InvariantCulture));

        private static void LiberarUso()
        {
            if (PastaNuvem == null) return;
            string arquivo = Path.Combine(PastaNuvem, NomeEmUso);
            if (!File.Exists(arquivo)) return;
            if (Igual(File.ReadAllText(arquivo).Split(';')[0], Este)) File.Delete(arquivo);
        }

        /// <summary>Outro computador com o programa aberto (marca de até 12 horas atrás), ou nulo.</summary>
        private static string QuemEstaUsando()
        {
            string arquivo = Path.Combine(PastaNuvem, NomeEmUso);
            if (!File.Exists(arquivo)) return null;
            string[] partes = File.ReadAllText(arquivo).Split(';');
            if (partes.Length < 2 || Igual(partes[0], Este)) return null;
            if (!DateTime.TryParse(partes[1].Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime quando)) return null;
            if ((DateTime.Now - quando).TotalHours > 12) return null;
            return partes[0].Trim() + " desde " + quando.ToString("dd/MM 'às' HH:mm");
        }
    }
}
