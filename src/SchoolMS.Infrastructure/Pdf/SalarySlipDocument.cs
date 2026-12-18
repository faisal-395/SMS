using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SchoolMS.Application.Printing;
using SchoolMS.Domain.Payroll;

namespace SchoolMS.Infrastructure.Pdf;

/// <summary>Salary slips, two per A4 page (cut along the dashed line).</summary>
public sealed class SalarySlipDocument(SalarySlipsData d) : IDocument
{
    public void Compose(IDocumentContainer container)
    {
        container.Page(page =>
        {
            page.DefaultPage(22);
            page.Content().Column(col =>
            {
                for (var i = 0; i < d.Slips.Count; i++)
                {
                    if (i > 0 && i % 2 == 0) col.Item().PageBreak();
                    if (i % 2 == 1) col.Item().PaddingVertical(10).LineHorizontal(0.75f).LineDashPattern([4f, 4f]).LineColor(PdfCommon.Border);
                    var slip = d.Slips[i];
                    col.Item().Height(380).Element(c => Slip(c, slip));
                }
            });
        });
    }

    private void Slip(IContainer container, SalarySlipPrint s)
    {
        container.Column(col =>
        {
            col.Item().SchoolHeader(d.School, $"SALARY SLIP — {s.Month:MMMM yyyy}".ToUpperInvariant(), 40);
            col.Item().PaddingTop(6).Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Spacing(3);
                    c.Item().Field("Name", s.Name);
                    c.Item().Field("Designation", s.Designation);
                    c.Item().Field("CNIC", s.Cnic);
                });
                row.ConstantItem(16);
                row.RelativeItem().Column(c =>
                {
                    c.Spacing(3);
                    c.Item().Field("Slip no", s.SlipNo);
                    c.Item().Field("Employee no", s.EmployeeNo);
                    c.Item().Field("Joined", PdfCommon.Date(s.JoinDate));
                });
            });

            col.Item().PaddingTop(8).Row(row =>
            {
                row.RelativeItem().Element(c => Side(c, "Earnings", Earnings(s), s.PayableBasic + s.Allowances));
                row.ConstantItem(10);
                row.RelativeItem().Element(c => Side(c, "Deductions", s.Lines.Where(l => l.Kind == SalaryComponentKind.Deduction).Select(l => (l.Name, l.Amount)).ToList(), s.Deductions));
            });

            col.Item().PaddingTop(6).Background(PdfCommon.Shade).Padding(6).Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text("NET SALARY").FontSize(8).FontColor(PdfCommon.Muted);
                    c.Item().Text(s.NetInWords).FontSize(8).Italic();
                });
                row.AutoItem().AlignMiddle().Text(PdfCommon.Rs(s.Net)).FontSize(15).Bold().FontColor(PdfCommon.Primary);
            });

            col.Item().PaddingTop(5).Text(t =>
            {
                t.DefaultTextStyle(x => x.FontSize(8).FontColor(PdfCommon.Muted));
                t.Span($"Days in month {s.DaysInMonth} · absent {s.DaysAbsent} · late {s.DaysLate} · leave {s.DaysLeave}");
                if (s.UnpaidDays > 0) t.Span($" · unpaid days {s.UnpaidDays:0.##}");
                t.Span(s.PaidOn is { } p ? $"   |   Paid {PdfCommon.Date(p)} by {s.PaymentMethod}" : $"   |   {s.Status}");
            });
            if (!string.IsNullOrWhiteSpace(s.Remarks)) col.Item().PaddingTop(2).Text("Remarks: " + s.Remarks).FontSize(8);

            col.Item().Row(row =>
            {
                row.RelativeItem().Signature("Accountant");
                row.ConstantItem(30);
                row.RelativeItem().Signature(d.PrincipalName is null ? "Principal" : $"Principal ({d.PrincipalName})");
                row.ConstantItem(30);
                row.RelativeItem().Signature("Received by");
            });
        });
    }

    private static List<(string Name, decimal Amount)> Earnings(SalarySlipPrint s)
    {
        var list = new List<(string, decimal)>
        {
            (s.PayableBasic == s.BasicSalary ? "Basic salary" : $"Basic salary (pro-rated from {PdfCommon.Rs(s.BasicSalary)})", s.PayableBasic),
        };
        list.AddRange(s.Lines.Where(l => l.Kind == SalaryComponentKind.Allowance).Select(l => (l.Name, l.Amount)));
        return list;
    }

    private static void Side(IContainer container, string title, IReadOnlyList<(string Name, decimal Amount)> lines, decimal total)
    {
        container.Table(t =>
        {
            t.ColumnsDefinition(c =>
            {
                c.RelativeColumn();
                c.ConstantColumn(80);
            });
            t.Header(h =>
            {
                h.Cell().HeaderCell().Text(title).SemiBold();
                h.Cell().HeaderCell().AlignRight().Text("Amount").SemiBold();
            });
            foreach (var (name, amount) in lines)
            {
                t.Cell().Cell().Text(name);
                t.Cell().Cell().AlignRight().Text(PdfCommon.Rs(amount));
            }
            if (lines.Count == 0)
            {
                t.Cell().Cell().Text("—").FontColor(PdfCommon.Muted);
                t.Cell().Cell().Text("");
            }
            t.Cell().HeaderCell().Text("Total " + title.ToLowerInvariant()).SemiBold();
            t.Cell().HeaderCell().AlignRight().Text(PdfCommon.Rs(total)).SemiBold();
        });
    }
}

/// <summary>Monthly salary sheet: every staff member with totals and a signature column, A4 landscape.</summary>
public sealed class SalarySheetDocument(SalarySheetData d) : IDocument
{
    public void Compose(IDocumentContainer container)
    {
        container.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(22);
            page.DefaultTextStyle(x => x.FontFamily(PdfCommon.Font).FontSize(8.5f).FontColor("#111827"));
            page.Header().SchoolHeader(d.School, $"SALARY SHEET — {d.Month:MMMM yyyy}".ToUpperInvariant(), 40);
            page.Content().PaddingTop(8).Table(t =>
            {
                t.ColumnsDefinition(c =>
                {
                    c.ConstantColumn(24);
                    c.ConstantColumn(50);
                    c.RelativeColumn(3);
                    c.RelativeColumn(2);
                    c.ConstantColumn(62);
                    c.ConstantColumn(62);
                    c.ConstantColumn(62);
                    c.ConstantColumn(34);
                    c.ConstantColumn(66);
                    c.ConstantColumn(52);
                    c.RelativeColumn(2);
                });
                t.Header(h =>
                {
                    foreach (var head in new[] { "#", "Emp. no", "Name", "Designation", "Basic", "Allowances", "Deductions", "Absent", "Net salary", "Status", "Signature" })
                        h.Cell().HeaderCell().Text(head).SemiBold();
                });
                var n = 1;
                foreach (var r in d.Rows)
                {
                    t.Cell().Cell().Text((n++).ToString());
                    t.Cell().Cell().Text(r.EmployeeNo);
                    t.Cell().Cell().Text(r.Name);
                    t.Cell().Cell().Text(r.Designation);
                    t.Cell().Cell().AlignRight().Text(PdfCommon.Rs(r.PayableBasic));
                    t.Cell().Cell().AlignRight().Text(PdfCommon.Rs(r.Allowances));
                    t.Cell().Cell().AlignRight().Text(PdfCommon.Rs(r.Deductions));
                    t.Cell().Cell().AlignCenter().Text(r.DaysAbsent.ToString());
                    t.Cell().Cell().AlignRight().Text(PdfCommon.Rs(r.NetSalary)).SemiBold();
                    t.Cell().Cell().Text(r.Status.ToString());
                    t.Cell().Cell().MinHeight(18).Text("");
                }
                t.Cell().ColumnSpan(4).HeaderCell().AlignRight().Text($"Total ({d.Rows.Count} staff)").SemiBold();
                t.Cell().HeaderCell().AlignRight().Text(PdfCommon.Rs(d.Rows.Sum(r => r.PayableBasic))).SemiBold();
                t.Cell().HeaderCell().AlignRight().Text(PdfCommon.Rs(d.Rows.Sum(r => r.Allowances))).SemiBold();
                t.Cell().HeaderCell().AlignRight().Text(PdfCommon.Rs(d.Rows.Sum(r => r.Deductions))).SemiBold();
                t.Cell().HeaderCell().AlignCenter().Text(d.Rows.Sum(r => r.DaysAbsent).ToString()).SemiBold();
                t.Cell().HeaderCell().AlignRight().Text(PdfCommon.Rs(d.Rows.Sum(r => r.NetSalary))).Bold();
                t.Cell().ColumnSpan(2).HeaderCell().Text("");
            });
            page.Footer().Column(c =>
            {
                c.Item().Row(row =>
                {
                    row.RelativeItem().Signature("Prepared by (Accountant)");
                    row.ConstantItem(80);
                    row.RelativeItem().Signature("Approved by (Principal)");
                });
                c.Item().PaddingTop(4).Footer();
            });
        });
    }
}
