using System.IO;
using System.Data.SQLite;
using System.Globalization;
using ControleFinanceiro.Infra;
using ControleFinanceiro.Repositorios;

namespace ControleFinanceiro.Servicos
{
    public static class BackupServico
    {
        public static string Pasta
        {
            get
            {
                // Teste: tudo do programa de teste fica na pasta "Teste" do Dropbox (os backups de teste não importam)
                if (Ambiente.EhTeste && PastaTesteDropbox != null)
                {
                    string b = Path.Combine(PastaTesteDropbox, "Backups");
                    try
                    {
                        Directory.CreateDirectory(b);
                        return b;
                    }
                    catch { /* Dropbox indisponível: cai na pasta normal */ }
                }

                string p = ConfigRepo.Ler("backup_pasta", Ambiente.PastaBackupPadrao);
                if (string.IsNullOrWhiteSpace(p)) return Ambiente.PastaBackupPadrao;
                // "onedrive:..." = pasta dentro do OneDrive de cada computador (o caminho muda de um PC para outro)
                if (p.StartsWith("onedrive:", StringComparison.OrdinalIgnoreCase))
                    return PastaOneDrive == null ? Ambiente.PastaBackupPadrao : Path.Combine(PastaOneDrive, p.Substring(9));
                // Com o banco compartilhado, a pasta escolhida em outro computador pode não existir aqui
                try
                {
                    Directory.CreateDirectory(p);
                    return p;
                }
                catch
                {
                    return Ambiente.PastaBackupPadrao;
                }
            }
        }

        /// <summary>
        /// Pasta do programa de Teste no Dropbox: "Dropbox\Controle Financeiro\Teste" (ao lado da celular_teste do app).
        /// Nulo se o Dropbox não estiver instalado neste computador.
        /// </summary>
        public static string PastaTesteDropbox
        {
            get
            {
                try
                {
                    return SincronizacaoServico.ServicosInstalados().TryGetValue(SincronizacaoServico.Dropbox, out var raiz)
                        ? Path.Combine(raiz, "Controle Financeiro", "Teste")
                        : null;
                }
                catch
                {
                    return null;
                }
            }
        }

        /// <summary>Pasta do OneDrive deste computador (pessoal ou da empresa). Nulo se o OneDrive não estiver instalado.</summary>
        public static string PastaOneDrive
        {
            get
            {
                foreach (string v in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
                {
                    string p = Environment.GetEnvironmentVariable(v);
                    if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p)) return p;
                }
                string padrao = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "OneDrive");
                return Directory.Exists(padrao) ? padrao : null;
            }
        }

        /// <summary>Pasta de backup dentro do OneDrive (separada para Teste e Oficial).</summary>
        public static string PastaBackupOneDrive =>
            PastaOneDrive == null ? null : Path.Combine(PastaOneDrive, "ControleFinanceiro", "Backups", Ambiente.Nome);

        /// <summary>Se a pasta de backup atual fica dentro do OneDrive (ou seja, vai para a nuvem).</summary>
        public static bool NoOneDrive
        {
            get
            {
                string od = PastaOneDrive;
                if (od == null) return false;
                string a = Path.GetFullPath(Pasta).TrimEnd('\\') + "\\";
                string b = Path.GetFullPath(od).TrimEnd('\\') + "\\";
                return a.StartsWith(b, StringComparison.OrdinalIgnoreCase);
            }
        }

        public static int Manter => (int)ConfigRepo.LerDecimal("backup_manter", 10);

        public static DateTime? UltimoBackup
        {
            get
            {
                string s = ConfigRepo.Ler("backup_ultimo");
                return DateTime.TryParseExact(s, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                    ? d
                    : null;
            }
        }

        /// <summary>Copia o banco (com segurança, mesmo aberto) para a pasta de backup. Devolve o arquivo criado.</summary>
        public static string Fazer(string pasta = null)
        {
            pasta ??= Pasta;
            Directory.CreateDirectory(pasta);
            string prefixo = Path.GetFileNameWithoutExtension(Ambiente.NomeArquivoBanco);
            string arquivo = Path.Combine(pasta, $"{prefixo}_{DateTime.Now:yyyyMMdd_HHmmss}.db");

            using (var origem = Db.Abrir())
            using (var destino = new SQLiteConnection(new SQLiteConnectionStringBuilder { DataSource = arquivo, Pooling = false }.ToString()))
            {
                destino.Open();
                origem.BackupDatabase(destino, "main", "main", -1, null, 0);
            }

            ConfigRepo.Gravar("backup_ultimo", DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            ApagarAntigos(pasta, prefixo);
            return arquivo;
        }

        private static void ApagarAntigos(string pasta, string prefixo)
        {
            int manter = Math.Max(1, Manter);
            var antigos = new DirectoryInfo(pasta).GetFiles(prefixo + "_*.db")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Skip(manter);
            foreach (var f in antigos)
            {
                try { f.Delete(); } catch { /* arquivo em uso: tenta na próxima */ }
            }
        }

        /// <summary>Restaura um backup. Antes, salva o estado atual (por segurança).</summary>
        public static void Restaurar(string arquivoBackup)
        {
            if (!File.Exists(arquivoBackup)) throw new FileNotFoundException("Arquivo de backup não encontrado.", arquivoBackup);
            ValidarArquivo(arquivoBackup);

            Fazer();
            SQLiteConnection.ClearAllPools();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            File.Copy(arquivoBackup, Ambiente.CaminhoBanco, overwrite: true);
            Db.Inicializar();
        }

        private static void ValidarArquivo(string arquivo)
        {
            try
            {
                using var c = new SQLiteConnection(new SQLiteConnectionStringBuilder { DataSource = arquivo, ReadOnly = true, Pooling = false }.ToString());
                c.Open();
                using var cmd = c.CreateCommand();
                cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='lancamentos';";
                if (Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
                    throw new InvalidOperationException();
            }
            catch
            {
                throw new InvalidOperationException("Esse arquivo não é um backup válido do Controle Financeiro.");
            }
        }

        /// <summary>Somente no Teste: substitui a base de teste por uma cópia da oficial.</summary>
        public static void CopiarOficialParaTeste()
        {
            if (!Ambiente.EhTeste) throw new InvalidOperationException("Disponível apenas no ambiente de teste.");
            if (!File.Exists(Ambiente.CaminhoBancoOficial))
                throw new InvalidOperationException("Ainda não existe base oficial neste computador. Abra a versão oficial ao menos uma vez.");

            using (var origem = new SQLiteConnection(new SQLiteConnectionStringBuilder
                   { DataSource = Ambiente.CaminhoBancoOficial, ReadOnly = true, Pooling = false }.ToString()))
            using (var destino = Db.Abrir())
            {
                origem.Open();
                origem.BackupDatabase(destino, "main", "main", -1, null, 0);
            }
            // A cópia traz as preferências da oficial; a pasta de backup do teste continua separada.
            ConfigRepo.Gravar("backup_pasta", Ambiente.PastaBackupPadrao);
            ConfigRepo.Gravar("pin_hash", "");
            Db.Inicializar();
        }

        /// <summary>Somente no Teste: apaga todos os dados e recomeça do zero.</summary>
        public static void ZerarTeste()
        {
            if (!Ambiente.EhTeste) throw new InvalidOperationException("Disponível apenas no ambiente de teste.");
            SQLiteConnection.ClearAllPools();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            File.Delete(Ambiente.CaminhoBanco);
            Db.Inicializar();
        }
    }
}
