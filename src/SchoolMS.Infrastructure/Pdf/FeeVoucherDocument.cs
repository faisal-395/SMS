using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SchoolMS.Application.Printing;

namespace SchoolMS.Infrastructure.Pdf;

/// <summary>A4 landscape: each voucher on one page as Bank / School / Student copies side by side, with cut lines.</summary>
public sealed class FeeVoucherDocument(VouchersPrintData d) : IDocument
{
    private static readonly string[] Copies = ["BANK COPY", "SCHOOL COPY", "STUDENT COPY"];

    public void Compose(IDocumentContainer container)
    {
        foreach (var v in d.Vouchers)
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(14);
                page.DefaultTextStyle(x => x.FontFamily(PdfCommon.Font).FontSize(8).FontColor("#111827"));
                page.Content().Row(row =>
                {
                    for (var i = 0; i < Copies.Length; i++)
                    {
                        if (i > 0)
                            row.ConstantItem(14).AlignCenter().ExtendVertical().LineVertical(0.75f).LineColor(PdfCommon.Muted).LineDashPattern([4, 3]);
                        var label = Copies[i];
                        row.RelativeItem().Element(c => VoucherCopy(c, v, label));
                    }
                });
            });
        }
    }

    private void VoucherCopy(IContainer container, VoucherCopyData v, string copy)
    {
        container.Border(0.75f).BorderColor(PdfCommon.Border).Padding(8).Column(col =>
        {
            col.Spacing(4);
            col.Item().Row(r =>
            {
                if (d.School.Logo is not null) r.ConstantItem(30).Height(30).Image(d.School.Logo).FitArea();
                r.RelativeItem().PaddingLeft(d.School.Logo is null ? 0 : 6).Column(c =>
                {
                    c.Item().Text(d.School.Name).FontSize(11).Bold().FontColor(PdfCommon.Primary);
                    if (d.School.Address is not null) c.Item().Text(d.School.Address).FontSize(6.5f).FontColor(PdfCommon.Muted);
                    if (d.School.Phone is not null) c.Item().Text("Ph: " + d.School.Phone).FontSize(6.5f).FontColor(PdfCommon.Muted);
                });
            });
            col.Item().Background(PdfCommon.Primary).PaddingVertical(2).AlignCenter()
                .Text($"{copy} · {v.Title ?? "FEE VOUCHER"}".ToUpperInvariant()).FontColor(Colors.White).FontSize(7.5f).Bold();

            if (d.BankName is not null || d.AccountNo is not null)
            {
                col.Item().Background(PdfCommon.Shade).Padding(4).Column(b =>
                {
                    if (d.BankName is not null) b.Item().Text(t => { t.Span("Bank: ").SemiBold(); t.Span(d.BankName); });
                    if (d.AccountTitle is not null) b.Item().Text(t => { t.Span("Title: ").SemiBold(); t.Span(d.AccountTitle); });
                    if (d.AccountNo is not null) b.Item().Text(t => { t.Span("A/C No: ").SemiBold(); t.Span(d.AccountNo); });
                });
            }

            col.Item().Table(t =>
            {
                t.ColumnsDefinition(c => { c.ConstantColumn(58); c.RelativeColumn(); });
                void Row(string k, string? val, bool bold = false)
                {
                    t.Cell().PaddingVertical(1).Text(k).FontColor(PdfCommon.Muted);
                    var text = t.Cell().PaddingVertical(1).Text(val ?? "—");
                    if (bold) text.Bold();
                }
                Row("Voucher no", v.VoucherNo, true);
                if (v.Covers is not null) Row("Covers", v.Covers);
                Row("Month", v.MonthLabel, true);
                Row("Issue date", PdfCommon.Date(v.IssueDate));
                Row("Due date", PdfCommon.Date(v.DueDate), true);
                Row(v.Title is null ? "Student" : "Children", v.StudentName, true);
                Row("Father", v.FatherName);
                Row("Adm. no", v.AdmissionNo);
                Row("Class", v.ClassLabel);
                Row("Family", v.FamilyCode);
            });

            col.Item().Table(t =>
            {
                t.ColumnsDefinition(c => { c.RelativeColumn(); c.ConstantColumn(44); c.ConstantColumn(38); c.ConstantColumn(44); });
                t.Header(h =>
                {
                    h.Cell().HeaderCell().Text("Particulars").SemiBold();
                    h.Cell().HeaderCell().AlignRight().Text("Amount").SemiBold();
                    h.Cell().HeaderCell().AlignRight().Text("Disc.").SemiBold();
                    h.Cell().HeaderCell().AlignRight().Text("Net").SemiBold();
                });
                foreach (var l in v.Lines)
                {
                    t.Cell().Cell().Text(l.Description);
                    t.Cell().Cell().AlignRight().Text(Num(l.Amount));
                    t.Cell().Cell().AlignRight().Text(l.Discount == 0 ? "" : Num(l.Discount));
                    t.Cell().Cell().AlignRight().Text(Num(l.Net));
                }
            });

            col.Item().Table(t =>
            {
                t.ColumnsDefinition(c => { c.RelativeColumn(); c.ConstantColumn(70); });
                void Total(string k, decimal amount, bool strong = false, string? bg = null)
                {
                    var a = t.Cell().Background(bg ?? Colors.White).Cell().Text(k);
                    var b = t.Cell().Background(bg ?? Colors.White).Cell().AlignRight().Text(PdfCommon.Rs(amount));
                    if (strong) { a.Bold(); b.Bold(); }
                }
                Total("Current dues (after payments)", v.CurrentDue);
                Total("Arrears", v.Arrears);
                Total($"Payable by {PdfCommon.Date(v.DueDate)}", v.Payable, true, PdfCommon.Shade);
                if (v.Fine > 0 && v.Payable > 0) Total(d.AfterDueLabel, v.PayableAfterDue, true);
            });

            if (v.IsPaid)
                col.Item().AlignCenter().Border(1.5f).BorderColor(Colors.Green.Darken2).PaddingHorizontal(16).PaddingVertical(2)
                    .Text("PAID").FontSize(14).Bold().FontColor(Colors.Green.Darken2);

            if (d.FineNote is not null) col.Item().Text(d.FineNote).FontSize(7).Italic();
            if (d.Note is not null) col.Item().Text(d.Note).FontSize(7).FontColor(PdfCommon.Muted);

            col.Item().ExtendVertical().AlignBottom().Row(r =>
            {
                r.RelativeItem().PaddingRight(6).Column(c => { c.Item().LineHorizontal(0.5f); c.Item().AlignCenter().Text("Depositor").FontSize(7); });
                r.RelativeItem().PaddingLeft(6).Column(c => { c.Item().LineHorizontal(0.5f); c.Item().AlignCenter().Text("Cashier / Bank stamp").FontSize(7); });
            });
        });
    }

    private static string Num(decimal n) => n.ToString("#,0.##", System.Globalization.CultureInfo.InvariantCulture);
}
