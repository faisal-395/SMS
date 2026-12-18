using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SchoolMS.Application.Attendance;
using SchoolMS.Application.Printing;
using SchoolMS.Domain.Attendance;

namespace SchoolMS.Infrastructure.Pdf;

/// <summary>Monthly attendance register for one section: students × days, A4 landscape.</summary>
public sealed class AttendanceRegisterDocument(AttendanceRegisterData d) : IDocument
{
    private const string Off = "#E5E7EB";
    private const string Holiday = "#FDE68A";

    public void Compose(IDocumentContainer container)
    {
        var r = d.Register;
        container.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(20);
            page.DefaultTextStyle(x => x.FontFamily(PdfCommon.Font).FontSize(7.5f).FontColor("#111827"));
            page.Header().Column(c =>
            {
                c.Item().SchoolHeader(d.School, "ATTENDANCE REGISTER", 40);
                c.Item().PaddingTop(4).Row(row =>
                {
                    row.RelativeItem().Text(t => { t.Span("Class: ").SemiBold(); t.Span(r.SectionLabel); });
                    row.RelativeItem().AlignCenter().Text(t => { t.Span("Month: ").SemiBold(); t.Span(r.Month.ToString("MMMM yyyy")); });
                    row.RelativeItem().AlignRight().Text(t => { t.Span("Session: ").SemiBold(); t.Span(r.SessionName); });
                });
            });
            page.Content().PaddingTop(6).Element(Table);
            page.Footer().Column(c =>
            {
                c.Item().Text("P = Present   A = Absent   L = Late   Lv = Leave   H = Holiday   Shaded = weekly off. Late counts as attended.").FontSize(7).FontColor(PdfCommon.Muted);
                c.Item().Row(row =>
                {
                    row.RelativeItem().Signature("Class Teacher");
                    row.ConstantItem(80);
                    row.RelativeItem().Signature("Principal");
                });
                c.Item().PaddingTop(4).Footer();
            });
        });
    }

    private void Table(IContainer container)
    {
        var r = d.Register;
        container.Table(t =>
        {
            t.ColumnsDefinition(c =>
            {
                c.ConstantColumn(26);
                c.RelativeColumn(4);
                foreach (var _ in r.Days) c.ConstantColumn(17);
                for (var i = 0; i < 4; i++) c.ConstantColumn(21);
                c.ConstantColumn(28);
            });

            t.Header(h =>
            {
                h.Cell().HeaderCell().AlignCenter().Text("Roll").SemiBold();
                h.Cell().HeaderCell().Text("Student").SemiBold();
                foreach (var day in r.Days)
                {
                    h.Cell().Border(0.5f).BorderColor(PdfCommon.Border).Background(DayBackground(day.Kind, PdfCommon.Shade)).PaddingVertical(2)
                        .AlignCenter().Column(c =>
                        {
                            c.Item().AlignCenter().Text(day.Date.Day.ToString()).SemiBold();
                            c.Item().AlignCenter().Text(day.Date.DayOfWeek.ToString()[..2]).FontSize(6).FontColor(PdfCommon.Muted);
                        });
                }
                foreach (var label in new[] { "P", "A", "L", "Lv", "%" })
                    h.Cell().HeaderCell().AlignCenter().AlignMiddle().Text(label).SemiBold();
            });

            foreach (var row in r.Rows)
            {
                t.Cell().Cell().AlignCenter().Text(row.RollNo ?? "");
                t.Cell().Cell().Text(row.Name).ClampLines(1);
                for (var i = 0; i < r.Days.Count; i++)
                {
                    var day = r.Days[i];
                    var status = row.Cells[i];
                    var text = day.Kind == DayKind.Holiday ? "H" : status is { } s ? AttendanceRules.Code(s) : "";
                    var cell = t.Cell().Border(0.5f).BorderColor(PdfCommon.Border).Background(DayBackground(day.Kind, Colors.White)).AlignCenter().PaddingVertical(2);
                    var span = cell.Text(text).FontSize(7);
                    if (status == AttendanceStatus.Absent) span.Bold().FontColor("#B91C1C");
                    else if (status is AttendanceStatus.Late or AttendanceStatus.Leave) span.FontColor("#B45309");
                }
                t.Cell().Cell().AlignCenter().Text(row.Counts.Present.ToString());
                t.Cell().Cell().AlignCenter().Text(row.Counts.Absent.ToString());
                t.Cell().Cell().AlignCenter().Text(row.Counts.Late.ToString());
                t.Cell().Cell().AlignCenter().Text(row.Counts.Leave.ToString());
                t.Cell().Cell().AlignCenter().Text(row.Counts.Percent is { } p ? p.ToString("0") : "—").SemiBold();
            }

            // Daily totals (present + late).
            t.Cell().ColumnSpan(2).HeaderCell().AlignRight().Text("Present").SemiBold();
            foreach (var day in r.Days)
                t.Cell().Border(0.5f).BorderColor(PdfCommon.Border).Background(PdfCommon.Shade).AlignCenter().PaddingVertical(2)
                    .Text(day.Marked > 0 ? day.Present.ToString() : "").FontSize(6.5f);
            t.Cell().ColumnSpan(5).HeaderCell().AlignCenter().Text($"{r.SchoolDays} school days").FontSize(6.5f);
        });
    }

    private static string DayBackground(DayKind kind, string normal) => kind switch
    {
        DayKind.Holiday => Holiday,
        DayKind.WeeklyOff => Off,
        _ => normal,
    };
}
