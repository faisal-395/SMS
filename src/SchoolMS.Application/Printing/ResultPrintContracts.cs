using SchoolMS.Application.Exams;

namespace SchoolMS.Application.Printing;

public sealed record TermLine(string TermName, decimal Weightage, decimal? Percent, string? Grade);

public sealed record ResultCard(
    StudentResult Result, int SectionStrength, decimal? AttendancePercent, string? AttendanceText, string? Remarks, byte[]? Photo,
    IReadOnlyList<TermLine> TermLines);

public sealed record ResultCardsData(
    SchoolHeader School, string Title, string SessionName, bool Annual, bool Provisional, string? PrincipalName,
    IReadOnlyList<ResultCard> Cards);

public partial interface IPdfRenderer
{
    byte[] ResultCards(ResultCardsData data);
}
