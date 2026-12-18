using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SchoolMS.Application.Exams;
using SchoolMS.Application.Printing;

namespace SchoolMS.Infrastructure.Pdf;

/// <summary>Result card: one A4 page per student (term or annual result).</summary>
public sealed class ResultCardDocument(ResultCardsData d) : IDocument
{
    private const string Pass = "#15803D";
    private const string Fail = "#B91C1C";

    public void Compose(IDocumentContainer container)
    {
        foreach (var card in d.Cards)
        {
            container.Page(page =>
            {
                page.DefaultPage(30);
                page.Content().Element(c => Card(c, card));
                page.Footer().Footer(d.Provisional ? "PROVISIONAL — results not yet published" : null);
            });
        }
    }

    private void Card(IContainer container, ResultCard card)
    {
        var r = card.Result;
        container.Column(col =>
        {
            col.Spacing(10);
            col.Item().SchoolHeader(d.School, d.Title.ToUpperInvariant());
            col.Item().AlignCenter().Text(d.Provisional ? "RESULT CARD (PROVISIONAL)" : "RESULT CARD").FontSize(10).LetterSpacing(0.1f).FontColor(PdfCommon.Muted);

            col.Item().Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Spacing(5);
                    c.Item().Row(x => { x.RelativeItem(3).Field("Student", r.Name); x.ConstantItem(10); x.RelativeItem(2).Field("Adm. no", r.AdmissionNo); });
                    c.Item().Row(x => { x.RelativeItem(3).Field("Father", r.FatherName); x.ConstantItem(10); x.RelativeItem(2).Field("Roll no", r.RollNo); });
                    c.Item().Row(x => { x.RelativeItem(3).Field("Class", r.SectionLabel); x.ConstantItem(10); x.RelativeItem(2).Field("Session", d.SessionName); });
                });
                row.ConstantItem(14);
                var photo = row.ConstantItem(72).Height(86).Border(0.75f).BorderColor(PdfCommon.Border);
                if (card.Photo is not null) photo.Image(card.Photo).FitArea();
                else photo.AlignCenter().AlignMiddle().Text("Photo").FontSize(8).FontColor(PdfCommon.Muted);
            });

            col.Item().Element(c => { if (d.Annual) AnnualTable(c, r); else TermTable(c, r); });

            col.Item().Row(row =>
            {
                Box(row.RelativeItem(), "Percentage", ResultService.PercentText(r.Status == ResultStatus.Incomplete ? null : r.Percent));
                Box(row.RelativeItem(), "Grade", r.Status == ResultStatus.Incomplete ? "—" : r.Grade ?? "—");
                Box(row.RelativeItem(), "Result", r.Status == ResultStatus.Incomplete ? "Incomplete" : r.Status.ToString().ToUpperInvariant(),
                    r.Status == ResultStatus.Pass ? Pass : r.Status == ResultStatus.Fail ? Fail : null);
                Box(row.RelativeItem(), "Position (section)", r.SectionPosition is { } p ? $"{ResultCalculator.Ordinal(p)} of {card.SectionStrength}" : "—");
                Box(row.RelativeItem(), "Position (class)", ResultService.PositionText(r.ClassPosition));
                Box(row.RelativeItem(), "Attendance", card.AttendancePercent is { } a ? $"{a:0.#}%" : "—", sub: card.AttendanceText);
            });

            if (d.Annual && card.TermLines.Count > 0)
            {
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c => { c.RelativeColumn(3); c.RelativeColumn(2); c.RelativeColumn(2); c.RelativeColumn(2); });
                    t.Header(h =>
                    {
                        foreach (var x in new[] { "Term", "Weightage", "Percentage", "Grade" }) h.Cell().HeaderCell().Text(x).SemiBold();
                    });
                    foreach (var line in card.TermLines)
                    {
                        t.Cell().Cell().Text(line.TermName);
                        t.Cell().Cell().Text($"{line.Weightage:0.##}%");
                        t.Cell().Cell().Text(ResultService.PercentText(line.Percent));
                        t.Cell().Cell().Text(line.Grade ?? "—");
                    }
                });
            }

            col.Item().Border(0.75f).BorderColor(PdfCommon.Border).Padding(8).MinHeight(60).Column(c =>
            {
                c.Item().Text("Remarks").SemiBold().FontColor(PdfCommon.Primary);
                c.Item().PaddingTop(4).Text(card.Remarks ?? "");
            });

            col.Item().PaddingTop(20).Row(row =>
            {
                row.RelativeItem().Signature("Class Teacher");
                row.ConstantItem(30);
                row.RelativeItem().Signature(d.PrincipalName is null ? "Principal" : $"Principal ({d.PrincipalName})");
                row.ConstantItem(30);
                row.RelativeItem().Signature("Parent / Guardian");
            });
        });
    }

    private static void TermTable(IContainer container, StudentResult r)
    {
        container.Table(t =>
        {
            t.ColumnsDefinition(c => { c.RelativeColumn(4); c.RelativeColumn(); c.RelativeColumn(); c.RelativeColumn(1.2f); c.RelativeColumn(); c.RelativeColumn(); c.RelativeColumn(1.2f); });
            t.Header(h =>
            {
                h.Cell().HeaderCell().Text("Subject").SemiBold();
                foreach (var x in new[] { "Total", "Passing", "Obtained", "%", "Grade", "Status" }) h.Cell().HeaderCell().AlignCenter().Text(x).SemiBold();
            });
            foreach (var s in r.Subjects)
            {
                t.Cell().Cell().Text(s.SubjectName);
                t.Cell().Cell().AlignCenter().Text($"{s.Total:0.##}");
                t.Cell().Cell().AlignCenter().Text($"{s.Passing:0.##}");
                var obtained = t.Cell().Cell().AlignCenter().Text(s.IsAbsent ? "Absent" : s.Obtained is { } o ? $"{o:0.##}" : "—");
                if (s.IsEntered && !s.Passed) obtained.FontColor(Fail).SemiBold();
                t.Cell().Cell().AlignCenter().Text(s.Percent is { } p ? $"{p:0.#}" : "—");
                t.Cell().Cell().AlignCenter().Text(s.Grade ?? "—");
                t.Cell().Cell().AlignCenter().Text(!s.IsEntered ? "—" : s.Passed ? "Pass" : "Fail").FontColor(s.IsEntered ? (s.Passed ? Pass : Fail) : PdfCommon.Muted);
            }
            t.Cell().HeaderCell().Text("Total").SemiBold();
            t.Cell().HeaderCell().AlignCenter().Text($"{r.Total:0.##}").SemiBold();
            t.Cell().HeaderCell();
            t.Cell().HeaderCell().AlignCenter().Text($"{r.Obtained:0.##}").SemiBold();
            t.Cell().HeaderCell().AlignCenter().Text(r.Percent is { } pct ? $"{pct:0.##}" : "—").SemiBold();
            t.Cell().HeaderCell().AlignCenter().Text(r.Grade ?? "—").SemiBold();
            t.Cell().HeaderCell();
        });
    }

    private static void AnnualTable(IContainer container, StudentResult r)
    {
        container.Table(t =>
        {
            t.ColumnsDefinition(c => { c.RelativeColumn(4); c.RelativeColumn(1.5f); c.RelativeColumn(1.5f); c.RelativeColumn(); c.RelativeColumn(1.2f); });
            t.Header(h =>
            {
                h.Cell().HeaderCell().Text("Subject").SemiBold();
                foreach (var x in new[] { "Weighted %", "Passing %", "Grade", "Status" }) h.Cell().HeaderCell().AlignCenter().Text(x).SemiBold();
            });
            foreach (var s in r.Subjects)
            {
                t.Cell().Cell().Text(s.SubjectName);
                t.Cell().Cell().AlignCenter().Text(s.Obtained is { } o ? $"{o:0.##}" : "—");
                t.Cell().Cell().AlignCenter().Text($"{s.Passing:0.##}");
                t.Cell().Cell().AlignCenter().Text(s.Grade ?? "—");
                t.Cell().Cell().AlignCenter().Text(!s.IsEntered ? "—" : s.Passed ? "Pass" : "Fail").FontColor(s.IsEntered ? (s.Passed ? Pass : Fail) : PdfCommon.Muted);
            }
        });
    }

    private static void Box(IContainer c, string label, string value, string? color = null, string? sub = null)
    {
        c.Padding(2).Border(0.75f).BorderColor(PdfCommon.Border).Background(PdfCommon.Shade).PaddingVertical(6).PaddingHorizontal(4).Column(col =>
        {
            col.Item().AlignCenter().Text(label).FontSize(7.5f).FontColor(PdfCommon.Muted);
            var text = col.Item().AlignCenter().Text(value).FontSize(13).Bold();
            if (color is not null) text.FontColor(color);
            if (sub is not null) col.Item().AlignCenter().Text(sub).FontSize(7).FontColor(PdfCommon.Muted);
        });
    }
}
