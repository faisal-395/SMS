using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SchoolMS.Application.Printing;

namespace SchoolMS.Infrastructure.Pdf;

/// <summary>CR80-size cards (85.6 × 54 mm), 10 per A4 page (2 × 5), with cutting borders.</summary>
public sealed class StudentIdCardsDocument(IdCardsData d) : IDocument
{
    private const float CardWidth = 85.6f * 2.8346f;
    private const float CardHeight = 54f * 2.8346f;

    public void Compose(IDocumentContainer container)
    {
        container.Page(page =>
        {
            page.DefaultPage(24);
            page.Content().Column(col =>
            {
                foreach (var pair in d.Cards.Chunk(2))
                {
                    col.Item().PaddingBottom(10).ShowEntire().Row(row =>
                    {
                        row.Spacing(14);
                        foreach (var card in pair) row.ConstantItem(CardWidth).Height(CardHeight).Element(c => Card(c, card));
                    });
                }
            });
        });
    }

    private void Card(IContainer container, IdCardData c)
    {
        container.Border(0.75f).BorderColor(PdfCommon.Border).Column(col =>
        {
            col.Item().Background(PdfCommon.Primary).PaddingVertical(4).PaddingHorizontal(6).Row(r =>
            {
                if (d.School.Logo is not null) r.ConstantItem(22).Height(22).Image(d.School.Logo).FitArea();
                r.RelativeItem().PaddingLeft(4).AlignMiddle().Column(h =>
                {
                    h.Item().Text(d.School.Name).FontSize(9).Bold().FontColor(Colors.White);
                    h.Item().Text($"STUDENT ID CARD · {d.SessionName}").FontSize(6).FontColor(Colors.White);
                });
            });
            col.Item().Padding(6).Row(r =>
            {
                r.ConstantItem(56).Height(68).Border(0.5f).BorderColor(PdfCommon.Border).AlignCenter().AlignMiddle().Element(e =>
                {
                    if (c.Photo is not null) e.Image(c.Photo).FitArea();
                    else e.Text("Photo").FontSize(7).FontColor(PdfCommon.Muted);
                });
                r.RelativeItem().PaddingLeft(8).Column(info =>
                {
                    info.Spacing(1.5f);
                    info.Item().Text(c.FullName).FontSize(10).Bold();
                    Line(info, "Father", c.FatherName);
                    Line(info, "Class", c.ClassLabel + (c.RollNo is null ? "" : $"  (Roll {c.RollNo})"));
                    Line(info, "Adm. No", c.AdmissionNo);
                    Line(info, "Contact", c.GuardianMobile);
                    if (c.BloodGroup is not null) Line(info, "Blood", c.BloodGroup);
                });
            });
            col.Item().ExtendVertical().AlignBottom().PaddingHorizontal(6).PaddingBottom(3).Row(r =>
            {
                r.RelativeItem().Text($"Valid till {PdfCommon.Date(d.ValidUntil)}").FontSize(6).FontColor(PdfCommon.Muted);
                r.RelativeItem().AlignRight().Text("Principal's signature").FontSize(6).FontColor(PdfCommon.Muted);
            });
        });
    }

    private static void Line(ColumnDescriptor col, string label, string? value) =>
        col.Item().Text(t =>
        {
            t.Span(label + ": ").FontSize(7).FontColor(PdfCommon.Muted);
            t.Span(value ?? "—").FontSize(7.5f);
        });
}
