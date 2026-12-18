using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SchoolMS.Application.Printing;

namespace SchoolMS.Infrastructure.Pdf;

public sealed class SchoolLeavingCertificateDocument(SlcData d) : IDocument
{
    public void Compose(IDocumentContainer container)
    {
        container.Page(page =>
        {
            page.DefaultPage(36);
            page.Content().Border(2).BorderColor(PdfCommon.Primary).Padding(4).Border(0.75f).BorderColor(PdfCommon.Primary).Padding(22).Column(col =>
            {
                col.Item().SchoolHeader(d.School, "SCHOOL LEAVING CERTIFICATE", 64);
                col.Item().PaddingTop(6).Row(r =>
                {
                    r.RelativeItem().Text(t => { t.Span("Certificate No: ").SemiBold(); t.Span(d.SlcNo); });
                    r.RelativeItem().AlignRight().Text(t => { t.Span("Admission No: ").SemiBold(); t.Span(d.AdmissionNo); });
                });

                col.Item().PaddingTop(18).Text(t =>
                {
                    t.DefaultTextStyle(x => x.FontSize(11.5f).LineHeight(1.9f));
                    var pronoun = d.Gender == "Female" ? "She" : "He";
                    var child = d.Gender == "Female" ? "daughter" : "son";
                    t.Span("This is to certify that ");
                    t.Span(d.StudentName).Bold().Underline();
                    t.Span($", {child} of ");
                    t.Span(d.FatherName).Bold().Underline();
                    t.Span(", was a bonafide student of this school. ");
                    t.Span($"{pronoun} was admitted on ");
                    t.Span(PdfCommon.Date(d.AdmissionDate)).SemiBold();
                    if (d.AdmissionClass is not null) { t.Span(" in "); t.Span(d.AdmissionClass).SemiBold(); }
                    t.Span($" and left the school on ");
                    t.Span(PdfCommon.Date(d.WithdrawalDate)).SemiBold();
                    if (d.LastClass is not null) { t.Span(" while studying in "); t.Span(d.LastClass).SemiBold(); }
                    t.Span(".");
                });

                col.Item().PaddingTop(14).Table(table =>
                {
                    table.ColumnsDefinition(c => { c.ConstantColumn(170); c.RelativeColumn(); });
                    void Row(string label, string? value)
                    {
                        table.Cell().HeaderCell().Text(label).SemiBold();
                        table.Cell().Cell().Text(string.IsNullOrWhiteSpace(value) ? "—" : value);
                    }
                    Row("Date of birth", PdfCommon.Date(d.DateOfBirth));
                    Row("B-Form no.", d.BFormNo);
                    Row("Reason for leaving", d.Reason);
                    Row("Conduct", d.Conduct);
                    Row("School dues", d.DuesCleared ? "Cleared" : "Not cleared");
                    if (!string.IsNullOrWhiteSpace(d.Remarks)) Row("Remarks", d.Remarks);
                });

                col.Item().PaddingTop(16).Text("We wish the student every success in the future.").Italic().FontColor(PdfCommon.Muted);

                col.Item().ExtendVertical().AlignBottom().Row(r =>
                {
                    r.RelativeItem().AlignBottom().Text($"Issued on: {PdfCommon.Date(d.IssuedOn)}");
                    r.ConstantItem(40);
                    r.RelativeItem().Signature("Class Teacher");
                    r.ConstantItem(40);
                    r.RelativeItem().Signature(d.School.PrincipalName is null ? "Principal" : $"Principal ({d.School.PrincipalName})");
                });
            });
        });
    }
}
