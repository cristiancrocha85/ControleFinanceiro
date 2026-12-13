using System.Diagnostics;
using System.IO;
using System.Windows;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using ControleFinanceiro.ViewModels;

namespace ControleFinanceiro.Servicos
{
    /// <summary>
    /// Gera o relatório anual em PDF (folha deitada, fundo branco, com o logo) e abre no visualizador
    /// padrão do Windows. De lá o usuário decide se salva, imprime ou só olha.
    /// </summary>
    public static class RelatorioImpressao
    {
        private const string Preto = "#1F242E", Cinza = "#6B7280", Linha = "#E3E6EB", FundoTotal = "#F2F4F7",
            Verde = "#1E8E5A", Vermelho = "#C93B3B", FundoVermelho = "#FCE4E4", FundoVerde = "#DFF5EA";

        private static string CorTom(string tom) => tom == "pos" ? Verde : tom == "neg" ? Vermelho : Preto;

        private static byte[] Logo()
        {
            try
            {
                var info = Application.GetResourceStream(new Uri("pack://application:,,,/Recursos/logo.png"));
                if (info == null) return null;
                using var ms = new MemoryStream();
                info.Stream.CopyTo(ms);
                return ms.ToArray();
            }
            catch
            {
                return null;
            }
        }

        public static void AbrirPdf(string titulo, List<IndicadorRelatorio> indicadores, List<string> meses,
            string colunaTotal, string colunaVs, List<LinhaRelatorio> linhas, string nota)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            byte[] logo = Logo();

            var doc = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(28);
                    page.PageColor("#FFFFFF");
                    page.DefaultTextStyle(x => x.FontSize(8.5f).FontFamily("Segoe UI").FontColor(Preto));

                    // ---------- cabeçalho com logo
                    page.Header().PaddingBottom(10).Row(row =>
                    {
                        if (logo != null) row.ConstantItem(38).Height(38).Image(logo).FitArea();
                        row.RelativeItem().PaddingLeft(logo != null ? 10 : 0).AlignMiddle().Column(col =>
                        {
                            col.Item().Text("Controle Financeiro").FontSize(16).Bold();
                            col.Item().Text(titulo).FontSize(11).FontColor(Cinza);
                        });
                        row.ConstantItem(170).AlignRight().AlignMiddle()
                            .Text("Gerado em " + DateTime.Now.ToString("dd/MM/yyyy HH:mm")).FontColor(Cinza);
                    });

                    page.Content().Column(col =>
                    {
                        // ---------- indicadores
                        col.Item().Row(row =>
                        {
                            bool primeiro = true;
                            foreach (var i in indicadores)
                            {
                                row.RelativeItem().PaddingLeft(primeiro ? 0 : 8).Border(1).BorderColor(Linha).Padding(8).Column(c =>
                                {
                                    c.Item().Text(i.Titulo).FontColor(Cinza);
                                    c.Item().PaddingVertical(2).Text(i.Valor).FontSize(13).Bold().FontColor(CorTom(i.Tom));
                                    c.Item().Text(i.Detalhe ?? "").FontColor(Cinza);
                                });
                                primeiro = false;
                            }
                        });

                        // ---------- tabela categoria × mês
                        col.Item().PaddingTop(14).Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(2.3f);
                                for (int k = 0; k < 12; k++) c.RelativeColumn(1);
                                c.RelativeColumn(1.5f);
                                c.RelativeColumn(1);
                            });

                            IContainer Cab(IContainer c) => c.BorderBottom(1).BorderColor(Linha).PaddingVertical(5).PaddingHorizontal(3);
                            t.Header(h =>
                            {
                                h.Cell().Element(Cab).Text("Categoria").SemiBold().FontColor(Cinza);
                                foreach (var m in meses) h.Cell().Element(Cab).AlignRight().Text(m).SemiBold().FontColor(Cinza);
                                h.Cell().Element(Cab).AlignRight().Text(colunaTotal).SemiBold().FontColor(Cinza);
                                h.Cell().Element(Cab).AlignRight().Text(colunaVs).SemiBold().FontColor(Cinza);
                            });

                            foreach (var l in linhas)
                            {
                                string fundoLinha = l.EhTotal ? FundoTotal : "#FFFFFF";
                                IContainer Cel(IContainer c, string fundo = null) =>
                                    c.Background(fundo ?? fundoLinha).BorderBottom(1).BorderColor(Linha).PaddingVertical(4).PaddingHorizontal(3);

                                t.Cell().Element(c => Cel(c)).Row(r =>
                                {
                                    if (l.TemCor) r.ConstantItem(7).AlignMiddle().Height(7).Background(l.Cor);
                                    var nome = r.RelativeItem().PaddingLeft(l.TemCor ? 4 : 0).Text(l.Nome);
                                    if (l.EhTotal) nome.Bold();
                                });
                                foreach (var c in l.Celulas)
                                {
                                    string fundo = c.Fundo == "neg" ? FundoVermelho : c.Fundo == "pos" ? FundoVerde : null;
                                    var txt = t.Cell().Element(x => Cel(x, fundo)).AlignRight().Text(c.Texto ?? "")
                                        .FontColor(c.Texto == "—" ? Cinza : CorTom(c.Tom));
                                    if (l.EhTotal) txt.Bold();
                                }
                                t.Cell().Element(c => Cel(c)).AlignRight().Text(l.Total ?? "").Bold().FontColor(CorTom(l.TomTotal));
                                t.Cell().Element(c => Cel(c)).AlignRight().Text(l.Vs ?? "").SemiBold().FontColor(CorTom(l.TomVs));
                            }
                        });

                        if (!string.IsNullOrEmpty(nota))
                            col.Item().PaddingTop(10).Text(nota).FontColor(Cinza);
                    });

                    page.Footer().AlignCenter().Text(x =>
                    {
                        x.DefaultTextStyle(s => s.FontColor(Cinza).FontSize(8));
                        x.Span("Página ");
                        x.CurrentPageNumber();
                        x.Span(" de ");
                        x.TotalPages();
                    });
                });
            });

            // Nome com a hora: se um PDF anterior ainda estiver aberto no visualizador, não dá conflito
            string pasta = Path.Combine(Path.GetTempPath(), "ControleFinanceiro");
            Directory.CreateDirectory(pasta);
            foreach (var antigo in Directory.GetFiles(pasta, "*.pdf"))
                try { if (File.GetCreationTime(antigo) < DateTime.Now.AddDays(-1)) File.Delete(antigo); } catch { }
            string nomeArquivo = string.Concat(titulo.Split(Path.GetInvalidFileNameChars())).Replace("·", "-");
            string arquivo = Path.Combine(pasta, $"Relatório - {nomeArquivo} ({DateTime.Now:HHmmss}).pdf");
            doc.GeneratePdf(arquivo);
            Process.Start(new ProcessStartInfo(arquivo) { UseShellExecute = true });
        }
    }
}
