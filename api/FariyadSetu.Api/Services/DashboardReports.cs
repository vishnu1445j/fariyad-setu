using ClosedXML.Excel;
using FariyadSetu.Api.Domain;
using FariyadSetu.Api.Dtos;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace FariyadSetu.Api.Services;

/// <summary>
/// The weekly PDF report and the Excel exports (PROMPTS.md Step 6).
///
/// Licences, because this is a government project:
///   QuestPDF  Community licence - free for individuals, non-profits, open source and
///             businesses under USD 1M revenue. Fine for this student project; a district
///             office putting it into production must check the licence first.
///   ClosedXML MIT.
///
/// Gujarati in a PDF needs a font that has Gujarati glyphs AND proper text shaping (the
/// conjuncts). QuestPDF shapes text with HarfBuzz; the font comes from the machine: Nirmala UI
/// on Windows, Noto Sans Gujarati on Linux (apt install fonts-noto-core) - see docs/deploy.md
/// in Step 10.
/// </summary>
public static class DashboardReports
{
    private static readonly string[] Fonts = { "Nirmala UI", "Noto Sans Gujarati", "Shruti", "Arial" };

    static DashboardReports()
    {
        QuestPDF.Settings.License = LicenseType.Community;

        // Since QuestPDF 2026.9 only fonts registered with it are used. The Gujarati fonts
        // live in Windows (Nirmala UI, Shruti), so allow system fonts, and let a family that
        // is missing on this machine fall through to the next one in the list. Missing
        // GLYPHS still throw (QuestPDF's default), so a PDF never ships with empty boxes
        // where Gujarati should be - see api/README.md if the report fails on a server.
        QuestPDF.Settings.UseSystemFonts = true;
        QuestPDF.Settings.ThrowOnMissingFontFamilies = false;
    }

    // ---------------------------------------------------------------- PDF

    public static byte[] WeeklyPdf(DashboardDto d, DateTimeOffset generatedAt)
    {
        var k = d.Kpis;
        var period = $"{d.Filter.From:dd-MM-yyyy} – {d.Filter.To:dd-MM-yyyy}";
        var scope = string.Join(" · ", new[] { d.Filter.Taluka, d.Filter.Branch, d.Filter.Category }.Where(x => x is not null));

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(28);
            page.DefaultTextStyle(t => t.FontSize(9.5f).FontFamily(Fonts));

            page.Header().Column(h =>
            {
                h.Item().Text("ફરિયાદ સેતુ – સાપ્તાહિક અહેવાલ / Weekly report").FontSize(16).Bold().FontColor(Colors.Blue.Darken3);
                h.Item().Text("જિલ્લા વિકાસ અધિકારીની કચેરી, બોટાદ · District Development Office, Botad").FontSize(10);
                h.Item().Text($"સમયગાળો / Period: {period}" + (scope.Length > 0 ? $"   ·   {scope}" : "")).FontSize(10);
                h.Item().PaddingTop(4).Background(Colors.Amber.Lighten4).Padding(4)
                    .Text("નમૂના ડેટા – વાસ્તવિક નથી. Sample data: villages, officers and SLA days are placeholders until the DDO office confirms them.")
                    .FontSize(8.5f).FontColor(Colors.Brown.Darken3);
            });

            page.Content().PaddingTop(10).Column(col =>
            {
                col.Spacing(12);

                // The headline first, large - it is what the DDO looks at.
                col.Item().Row(r =>
                {
                    r.RelativeItem(2).Border(1).BorderColor(Colors.Green.Darken2).Padding(8).Column(c =>
                    {
                        c.Item().Text("સમયમર્યાદામાં / Within SLA").FontSize(10);
                        c.Item().Text(Pct(k.WithinSlaPct)).FontSize(26).Bold().FontColor(Colors.Green.Darken3);
                        c.Item().Text($"નિકાલ સમયસર / disposed on time: {Pct(k.DisposedOnTimePct)}").FontSize(8.5f);
                    });
                    r.RelativeItem(5).PaddingLeft(8).Table(t =>
                    {
                        t.ColumnsDefinition(c => { c.RelativeColumn(); c.RelativeColumn(); c.RelativeColumn(); c.RelativeColumn(); });
                        Kpi(t, "મળેલ / Received", k.Received.ToString());
                        Kpi(t, "બાકી / Pending", k.Pending.ToString());
                        Kpi(t, "નિકાલ / Disposed", k.Disposed.ToString());
                        Kpi(t, "મુદત વીતી / Overdue", k.OverdueNow.ToString());
                        Kpi(t, "સરેરાશ દિવસ / Avg days", k.AvgDaysToDispose?.ToString("0.0") ?? "–");
                        Kpi(t, "ફરી ખૂલી / Reopened", Pct(k.ReopenedPct));
                        Kpi(t, "સંતોષ / Satisfied", Pct(k.SatisfactionPct));
                        Kpi(t, "નકલ / Duplicates", k.Duplicates.ToString());
                    });
                });

                col.Item().Element(Section("સમયમર્યાદા પ્રમાણે બાકી કામ / Pending work by SLA used"));
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c => { c.RelativeColumn(3); c.RelativeColumn(1); });
                    Head(t, "સ્થિતિ / Bucket", "ફરિયાદો / Count");
                    foreach (var b in d.Ageing) Row(t, $"{b.LabelGu} / {b.LabelEn}", b.Count.ToString());
                });

                col.Item().Element(Section("તાલુકા × વિષય (કુલ / બાકી) / Taluka × category (total / pending)"));
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn(2);
                        foreach (var _ in d.Matrix.Categories) c.RelativeColumn(1);
                    });
                    t.Header(h =>
                    {
                        h.Cell().Element(HeadCell).Text("તાલુકો");
                        foreach (var cat in d.Matrix.Categories) h.Cell().Element(HeadCell).Text(cat.NameGu).FontSize(7.5f);
                    });
                    foreach (var tal in d.Matrix.Talukas)
                    {
                        t.Cell().Element(BodyCell).Text(tal.NameGu);
                        foreach (var cat in d.Matrix.Categories)
                        {
                            var cell = d.Matrix.Cells.First(x => x.TalukaCode == tal.Code && x.CategoryCode == cat.Code);
                            t.Cell().Element(BodyCell).AlignCenter().Text(cell.Total == 0 ? "·" : $"{cell.Total} / {cell.Pending}");
                        }
                    }
                });

                col.Item().Element(Section("સૌથી વધુ બાકી - અધિકારી પ્રમાણે (ટોચના 10) / Pendency by officer, worst first"));
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c => { c.RelativeColumn(4); c.RelativeColumn(1); c.RelativeColumn(1); c.RelativeColumn(1); });
                    Head(t, "અધિકારી / Officer", "બાકી / Pending", "મુદત વીતી / Overdue", "સમય વપરાયો / Time used");
                    foreach (var p in d.PendencyByOfficer.Take(10))
                        Row(t, $"{p.NameGu}", p.Pending.ToString(), p.Overdue.ToString(), $"{p.AvgPercentUsed}%");
                });

                col.Item().Element(Section("વારંવાર આવતી સમસ્યા / Recurring hotspots"));
                if (d.Hotspots.Count == 0)
                {
                    col.Item().Text("આ સમયગાળામાં કોઈ નથી / None in this period");
                }
                else
                {
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c => { c.RelativeColumn(3); c.RelativeColumn(3); c.RelativeColumn(1); c.RelativeColumn(1); });
                        Head(t, "ગામ / Village", "વિષય / Subject", "ફરિયાદો / Complaints", "બાકી / Pending");
                        foreach (var h in d.Hotspots.Take(10))
                            Row(t, $"{h.VillageNameGu} ({h.TalukaNameGu})", h.SubCategoryNameGu, h.Complaints.ToString(), h.Pending.ToString());
                    });
                }

                col.Item().Element(Section("AI ની કામગીરી / AI health"));
                col.Item().Text(
                    $"વિશ્લેષણ / Analysed: {d.Ai.Analysed}   ·   આપોઆપ સોંપણી / Auto-routed: {Pct(d.Ai.AutoRoutePct)}   ·   " +
                    $"સરેરાશ વિશ્વાસ / Avg confidence: {(d.Ai.AvgConfidence is { } c ? $"{c * 100:0}%" : "–")}   ·   " +
                    $"ચકાસણી બાકી / In triage: {d.Ai.TriageBacklog}   ·   સલામતી P1 / Safety overrides: {d.Ai.SafetyOverrides}");
                col.Item().Text("એન્જિન / Engines: " + string.Join(", ", d.Ai.Engines.Select(e => $"{e.Engine} {e.Count}"))).FontSize(8.5f);
            });

            page.Footer().Row(r =>
            {
                r.RelativeItem().Text($"બનાવ્યો / Generated {IndiaTime.ToIst(generatedAt):dd-MM-yyyy HH:mm} IST · " +
                                      $"ડેટા / data as of {(d.DataAsOf is { } a ? IndiaTime.ToIst(a).ToString("dd-MM-yyyy HH:mm") : "–")}")
                    .FontSize(7.5f).FontColor(Colors.Grey.Darken1);
                r.ConstantItem(60).AlignRight().Text(x =>
                {
                    x.DefaultTextStyle(s => s.FontSize(7.5f).FontColor(Colors.Grey.Darken1));
                    x.CurrentPageNumber();
                    x.Span(" / ");
                    x.TotalPages();
                });
            });
        })).GeneratePdf();
    }

    private static string Pct(double? v) => v is null ? "–" : $"{v:0.#}%";

    private static Action<IContainer> Section(string title) => c =>
        // EnsureSpace: a heading never sits alone at the foot of a page, away from its table.
        c.EnsureSpace(90).BorderBottom(1).BorderColor(Colors.Blue.Darken2).PaddingBottom(2)
         .Text(title).FontSize(11).SemiBold().FontColor(Colors.Blue.Darken3);

    private static IContainer HeadCell(IContainer c) =>
        c.Background(Colors.Grey.Lighten3).BorderBottom(1).BorderColor(Colors.Grey.Medium).Padding(3);

    private static IContainer BodyCell(IContainer c) =>
        c.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(3);

    private static void Head(TableDescriptor t, params string[] cells)
    {
        t.Header(h => { foreach (var cell in cells) h.Cell().Element(HeadCell).Text(cell).SemiBold(); });
    }

    private static void Row(TableDescriptor t, params string[] cells)
    {
        foreach (var cell in cells) t.Cell().Element(BodyCell).Text(cell);
    }

    private static void Kpi(TableDescriptor t, string label, string value)
    {
        t.Cell().Padding(3).Column(c =>
        {
            c.Item().Text(label).FontSize(7.5f).FontColor(Colors.Grey.Darken2);
            c.Item().Text(value).FontSize(13).Bold();
        });
    }

    // ---------------------------------------------------------------- Excel

    /// <summary>The lists the dashboard can export, and what each sheet is called.</summary>
    public static readonly IReadOnlyDictionary<string, string> ExportableLists = new Dictionary<string, string>
    {
        ["pendency-officer"] = "Pendency by officer",
        ["pendency-branch"] = "Pendency by branch",
        ["hotspots"] = "Recurring hotspots",
        ["matrix"] = "Taluka x category",
        ["villages"] = "Villages",
        ["ageing"] = "SLA ageing",
        ["tickets"] = "Complaints",
    };

    /// <summary>
    /// One list as a real .xlsx, Gujarati and English column names. Contains no citizen data at
    /// all - no mobile number, not even masked: the facts view never had one.
    /// </summary>
    public static byte[] Excel(string list, DashboardDto d, IReadOnlyList<TicketFact> facts, DateTimeOffset now)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(ExportableLists[list]);

        void Header(params string[] names)
        {
            for (var i = 0; i < names.Length; i++) ws.Cell(1, i + 1).Value = names[i];
            var row = ws.Range(1, 1, 1, names.Length);
            row.Style.Font.Bold = true;
            row.Style.Fill.BackgroundColor = XLColor.FromHtml("#DDE7F2");
        }

        var r = 2;
        switch (list)
        {
            case "pendency-officer":
            case "pendency-branch":
                Header("અધિકારી / શાખા (Officer / branch)", "Name (en)", "શાખા (Branch)", "ક્ષેત્ર (Jurisdiction)",
                    "બાકી (Pending)", "મુદત વીતી (Overdue)", "આજે (Due today)", "સરેરાશ % (Avg % used)", "સૌથી જૂની (Oldest)");
                foreach (var p in list == "pendency-officer" ? d.PendencyByOfficer : d.PendencyByBranch)
                {
                    ws.Cell(r, 1).Value = p.NameGu; ws.Cell(r, 2).Value = p.NameEn; ws.Cell(r, 3).Value = p.BranchNameGu;
                    ws.Cell(r, 4).Value = p.JurisdictionNameGu; ws.Cell(r, 5).Value = p.Pending; ws.Cell(r, 6).Value = p.Overdue;
                    ws.Cell(r, 7).Value = p.DueToday; ws.Cell(r, 8).Value = p.AvgPercentUsed;
                    ws.Cell(r, 9).Value = p.OldestCreatedAt is { } o ? IndiaTime.ToIst(o).DateTime : "";
                    r++;
                }
                break;

            case "hotspots":
                Header("ગામ (Village)", "Village (en)", "તાલુકો (Taluka)", "વિષય (Subject)", "Subject (en)",
                    "ફરિયાદો (Complaints)", "બાકી (Pending)", "નકલ (Duplicates)", "P1", "પહેલી (First)", "છેલ્લી (Last)");
                foreach (var h in d.Hotspots)
                {
                    ws.Cell(r, 1).Value = h.VillageNameGu; ws.Cell(r, 2).Value = h.VillageNameEn; ws.Cell(r, 3).Value = h.TalukaNameGu;
                    ws.Cell(r, 4).Value = h.SubCategoryNameGu; ws.Cell(r, 5).Value = h.SubCategoryNameEn;
                    ws.Cell(r, 6).Value = h.Complaints; ws.Cell(r, 7).Value = h.Pending; ws.Cell(r, 8).Value = h.Duplicates;
                    ws.Cell(r, 9).Value = h.P1;
                    ws.Cell(r, 10).Value = IndiaTime.ToIst(h.FirstAt).DateTime; ws.Cell(r, 11).Value = IndiaTime.ToIst(h.LastAt).DateTime;
                    r++;
                }
                break;

            case "matrix":
                ws.Cell(1, 1).Value = "તાલુકો (Taluka)";
                for (var c = 0; c < d.Matrix.Categories.Count; c++)
                    ws.Cell(1, c + 2).Value = $"{d.Matrix.Categories[c].NameGu} ({d.Matrix.Categories[c].NameEn})";
                ws.Range(1, 1, 1, d.Matrix.Categories.Count + 1).Style.Font.Bold = true;
                foreach (var t in d.Matrix.Talukas)
                {
                    ws.Cell(r, 1).Value = $"{t.NameGu} ({t.NameEn})";
                    for (var c = 0; c < d.Matrix.Categories.Count; c++)
                        ws.Cell(r, c + 2).Value = d.Matrix.Cells.First(x => x.TalukaCode == t.Code && x.CategoryCode == d.Matrix.Categories[c].Code).Total;
                    r++;
                }
                break;

            case "villages":
                Header("ગામ (Village)", "Village (en)", "તાલુકો (Taluka)", "કુલ (Total)", "બાકી (Pending)", "મુદત વીતી (Overdue)", "નકલ (Duplicates)", "Lat", "Lng", "Sample data");
                foreach (var v in d.Heatmap)
                {
                    ws.Cell(r, 1).Value = v.NameGu; ws.Cell(r, 2).Value = v.NameEn; ws.Cell(r, 3).Value = v.TalukaNameGu;
                    ws.Cell(r, 4).Value = v.Total; ws.Cell(r, 5).Value = v.Pending; ws.Cell(r, 6).Value = v.Overdue;
                    ws.Cell(r, 7).Value = v.Duplicates; ws.Cell(r, 8).Value = v.Lat; ws.Cell(r, 9).Value = v.Lng;
                    ws.Cell(r, 10).Value = v.IsSample ? "yes" : "no";
                    r++;
                }
                break;

            case "ageing":
                Header("સ્થિતિ (Bucket)", "Bucket (en)", "ફરિયાદો (Count)");
                foreach (var b in d.Ageing)
                {
                    ws.Cell(r, 1).Value = b.LabelGu; ws.Cell(r, 2).Value = b.LabelEn; ws.Cell(r, 3).Value = b.Count; r++;
                }
                break;

            case "tickets":
                Header("ફરિયાદ નં. (Ticket)", "તારીખ (Received)", "સ્થિતિ (Status)", "અગ્રતા (Priority)", "તાલુકો (Taluka)",
                    "ગામ (Village)", "વિષય (Subject)", "શાખા (Branch)", "અધિકારી (Officer)", "છેલ્લી તારીખ (Due)",
                    "નિકાલ (Disposed)", "સમયસર (Within SLA)", "નકલ (Duplicate)", "ફરી ખૂલી (Reopened)", "AI engine", "AI confidence");
                foreach (var f in facts.OrderBy(x => x.CreatedAt))
                {
                    ws.Cell(r, 1).Value = f.TicketNo;
                    ws.Cell(r, 2).Value = IndiaTime.ToIst(f.CreatedAt).DateTime;
                    ws.Cell(r, 3).Value = f.Status.ToString();
                    ws.Cell(r, 4).Value = f.Priority.ToString();
                    ws.Cell(r, 5).Value = f.TalukaNameGu;
                    ws.Cell(r, 6).Value = f.VillageNameGu;
                    ws.Cell(r, 7).Value = f.SubCategoryNameGu;
                    ws.Cell(r, 8).Value = f.BranchNameGu;
                    ws.Cell(r, 9).Value = f.OfficerNameGu;
                    ws.Cell(r, 10).Value = f.DueAt is { } due ? IndiaTime.ToIst(due).DateTime : "";
                    ws.Cell(r, 11).Value = f.DisposedAt is { } disp ? IndiaTime.ToIst(disp).DateTime : "";
                    ws.Cell(r, 12).Value = DashboardCalculator.IsWithinSla(f, now) switch { true => "yes", false => "no", null => "" };
                    ws.Cell(r, 13).Value = f.IsDuplicate ? "yes" : "";
                    ws.Cell(r, 14).Value = f.ReopenCount;
                    ws.Cell(r, 15).Value = f.AiEngine;
                    ws.Cell(r, 16).Value = f.AiConfidence;
                    r++;
                }
                break;
        }

        // Dates read as dates in Excel, in Indian style.
        foreach (var cell in ws.CellsUsed(c => c.DataType == XLDataType.DateTime))
            cell.Style.DateFormat.Format = "dd-mm-yyyy hh:mm";

        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents(1, Math.Max(2, r), 8, 60);

        // A note on the sheet itself: an exported file travels without the screen's warnings.
        var note = ws.Cell(r + 1, 1);
        note.Value = "નમૂના ડેટા - વાસ્તવિક નથી / Sample data - villages, officers and SLA days are placeholders.";
        note.Style.Font.Italic = true;

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
