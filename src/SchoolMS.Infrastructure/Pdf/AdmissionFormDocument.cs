using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SchoolMS.Application.Printing;

namespace SchoolMS.Infrastructure.Pdf;

public sealed class AdmissionFormDocument(AdmissionFormData d) : IDocument
{
    public void Compose(IDocumentContainer container)
    {
        container.Page(page =>
        {
            page.DefaultPage();
            page.Header().SchoolHeader(d.School, "ADMISSION FORM");
            page.Footer().Footer($"Admission No {d.AdmissionNo} · Family {d.FamilyCode}");
            page.Content().PaddingTop(12).Column(col =>
            {
                col.Spacing(8);
                col.Item().Row(row =>
                {
                    row.RelativeItem().Column(c =>
                    {
                        c.Spacing(8);
                        c.Item().Row(r =>
                        {
                            r.RelativeItem().Field("Admission No", d.AdmissionNo);
                            r.ConstantItem(12);
                            r.RelativeItem().Field("Admission Date", PdfCommon.Date(d.AdmissionDate));
                        });
                        c.Item().Row(r =>
                        {
                            r.RelativeItem().Field("Session", d.SessionName);
                            r.ConstantItem(12);
                            r.RelativeItem().Field("Class", d.ClassLabel);
                            r.ConstantItem(12);
                            r.ConstantItem(90).Field("Roll No", d.RollNo);
                        });
                    });
                    row.ConstantItem(16);
                    row.ConstantItem(90).Height(110).Border(0.75f).BorderColor(PdfCommon.Border).AlignCenter().AlignMiddle().Element(e =>
                    {
                        if (d.Photo is not null) e.Image(d.Photo).FitArea();
                        else e.Text("Photo").FontColor(PdfCommon.Muted);
                    });
                });

                col.Item().PaddingTop(6).Element(Section("Student details"));
                col.Item().Field("Full name", d.FullName);
                col.Item().Row(r => { r.RelativeItem().Field("Father's name", d.FatherName); r.ConstantItem(12); r.ConstantItem(150).Field("Gender", d.Gender); });
                col.Item().Row(r =>
                {
                    r.RelativeItem().Field("Date of birth", PdfCommon.Date(d.DateOfBirth));
                    r.ConstantItem(12);
                    r.RelativeItem().Field("B-Form no.", d.BFormNo);
                });
                col.Item().Row(r =>
                {
                    r.RelativeItem().Field("Religion", d.Religion);
                    r.ConstantItem(12);
                    r.RelativeItem().Field("Blood group", d.BloodGroup);
                });
                col.Item().Field("Address", d.Address);
                col.Item().Field("Previous school", d.PreviousSchool);

                col.Item().PaddingTop(6).Element(Section("Parent / guardian"));
                col.Item().Row(r => { r.RelativeItem().Field("Name", d.GuardianName); r.ConstantItem(12); r.ConstantItem(170).Field("Relation", d.GuardianRelation); });
                col.Item().Row(r => { r.RelativeItem().Field("CNIC", d.GuardianCnic); r.ConstantItem(12); r.RelativeItem().Field("Occupation", d.GuardianOccupation); });
                col.Item().Row(r => { r.RelativeItem().Field("Mobile", d.GuardianMobile); r.ConstantItem(12); r.RelativeItem().Field("WhatsApp", d.GuardianWhatsApp); });

                col.Item().PaddingTop(10).Element(Section("Declaration"));
                col.Item().Text("I declare that the information given above is correct. I agree to abide by the rules and regulations of the school and to pay the dues on time.")
                    .FontSize(9).LineHeight(1.4f);

                col.Item().PaddingTop(10).Element(Section("For office use"));
                col.Item().Row(r => { r.RelativeItem().Field("Documents received", " "); r.ConstantItem(12); r.RelativeItem().Field("Fee concession", " "); });

                col.Item().PaddingTop(20).Row(r =>
                {
                    r.RelativeItem().Signature("Parent / guardian");
                    r.ConstantItem(30);
                    r.RelativeItem().Signature("Admission clerk");
                    r.ConstantItem(30);
                    r.RelativeItem().Signature("Principal");
                });
            });
        });
    }

    private static Action<IContainer> Section(string title) => c =>
        c.Background(PdfCommon.Shade).PaddingVertical(4).PaddingHorizontal(6).Text(title.ToUpperInvariant()).FontSize(9).Bold().FontColor(PdfCommon.Primary);
}
