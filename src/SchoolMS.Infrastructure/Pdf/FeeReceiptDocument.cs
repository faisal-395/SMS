using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SchoolMS.Application.Printing;

namespace SchoolMS.Infrastructure.Pdf;

/// <summary>Fee receipt: half an A4 sheet (A5 landscape), or an 80 mm thermal roll.</summary>
public sealed class FeeReceiptDocument(ReceiptData d, bool thermal) : IDocument
{
    public void Compose(IDocumentContainer container)
    {
        container.Page(page =>
        {
            if (thermal)
            {
                page.ContinuousSize(80, Unit.Millimetre);
                page.Margin(4, Unit.Millimetre);
                page.DefaultTextStyle(x => x.FontFamily(PdfCommon.Font).FontSize(8).FontColor(Colors.Black));
                page.Content().Element(Thermal);
            }
            else
            {
                page.Size(PageSizes.A5.Landscape());
                page.Margin(22);
                page.DefaultTextStyle(x => x.FontFamily(PdfCommon.Font).FontSize(9.5f).FontColor("#111827"));
                page.Content().Element(Half);
            }
        });
    }

    private void Half(IContainer container)
    {
        container.Column(col =>
        {
            col.Spacing(6);
            col.Item().SchoolHeader(d.School, d.IsReversed ? "FEE RECEIPT — REVERSED" : "FEE RECEIPT", 42);
            col.Item().Row(r =>
            {
                r.RelativeItem().Text(t => { t.Span("Receipt no: ").SemiBold(); t.Span(d.ReceiptNo); });
                r.RelativeItem().AlignRight().Text(t => { t.Span("Date: ").SemiBold(); t.Span(PdfCommon.Date(d.Date)); });
            });
            col.Item().Row(r =>
            {
                r.RelativeItem().Field(d.IsFamily ? "Received from (family of)" : "Student", d.StudentName);
                r.ConstantItem(12);
                r.RelativeItem().Field("Father", d.FatherName);
            });
            col.Item().Row(r =>
            {
                r.RelativeItem().Field("Adm. no", d.AdmissionNo);
                r.ConstantItem(12);
                r.RelativeItem().Field("Class", d.ClassLabel);
            });
            col.Item().Table(t =>
            {
                t.ColumnsDefinition(c => { c.RelativeColumn(); c.ConstantColumn(100); });
                t.Header(h =>
                {
                    h.Cell().HeaderCell().Text("Paid against").SemiBold();
                    h.Cell().HeaderCell().AlignRight().Text("Amount").SemiBold();
                });
                foreach (var l in d.Lines)
                {
                    t.Cell().Cell().Text(l.Description);
                    t.Cell().Cell().AlignRight().Text(PdfCommon.Rs(l.Amount));
                }
                t.Cell().HeaderCell().Text($"Total received ({d.Method}{(d.Reference is null ? "" : " · " + d.Reference)})").Bold();
                t.Cell().HeaderCell().AlignRight().Text(PdfCommon.Rs(d.Amount)).Bold();
            });
            col.Item().Text(t => { t.Span("Balance now: ").SemiBold(); t.Span(PdfCommon.Rs(d.BalanceNow)); });
            if (d.IsReversed)
                col.Item().Text($"This payment was reversed: {d.ReversalReason}").FontColor(Colors.Red.Darken2).Bold();
            col.Item().ExtendVertical().AlignBottom().Row(r =>
            {
                r.RelativeItem().AlignBottom().Text($"Received by: {d.ReceivedBy}").FontSize(8).FontColor(PdfCommon.Muted);
                r.ConstantItem(150).Signature("Cashier");
            });
        });
    }

    private void Thermal(IContainer container)
    {
        container.Column(col =>
        {
            col.Spacing(2);
            col.Item().AlignCenter().Text(d.School.Name).Bold().FontSize(10);
            if (d.School.Phone is not null) col.Item().AlignCenter().Text(d.School.Phone);
            col.Item().AlignCenter().Text(d.IsReversed ? "FEE RECEIPT (REVERSED)" : "FEE RECEIPT").Bold();
            col.Item().LineHorizontal(0.5f);
            col.Item().Text($"Receipt: {d.ReceiptNo}");
            col.Item().Text($"Date: {PdfCommon.Date(d.Date)}");
            col.Item().Text($"{d.StudentName} ({d.AdmissionNo})");
            if (d.ClassLabel is not null) col.Item().Text($"Class: {d.ClassLabel}");
            col.Item().LineHorizontal(0.5f);
            foreach (var l in d.Lines)
                col.Item().Row(r => { r.RelativeItem().Text(l.Description); r.AutoItem().Text(PdfCommon.Rs(l.Amount)); });
            col.Item().LineHorizontal(0.5f);
            col.Item().Row(r => { r.RelativeItem().Text("TOTAL").Bold(); r.AutoItem().Text(PdfCommon.Rs(d.Amount)).Bold(); });
            col.Item().Text($"Paid by {d.Method}{(d.Reference is null ? "" : " · " + d.Reference)}");
            col.Item().Text($"Balance now: {PdfCommon.Rs(d.BalanceNow)}");
            col.Item().Text($"Received by: {d.ReceivedBy}");
            col.Item().PaddingTop(4).AlignCenter().Text("Thank you").Italic();
        });
    }
}
