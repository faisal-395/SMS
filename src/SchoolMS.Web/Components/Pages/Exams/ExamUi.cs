using MudBlazor;
using SchoolMS.Application.Exams;

namespace SchoolMS.Web.Components.Pages.Exams;

public static class ExamUi
{
    public static Color StatusColor(ResultStatus s) => s switch
    {
        ResultStatus.Pass => Color.Success,
        ResultStatus.Fail => Color.Error,
        _ => Color.Default,
    };

    public static string StatusText(ResultStatus s) => s switch
    {
        ResultStatus.Pass => "Pass",
        ResultStatus.Fail => "Fail",
        _ => "Incomplete",
    };

    public static string Percent(decimal? p) => ResultService.PercentText(p);

    public static string Position(int? p) => ResultService.PositionText(p);

    public static string Number(decimal? n) => n is { } v ? v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : "—";

    /// <summary>Colour band for a percentage, used for small visual hints.</summary>
    public static Color PercentColor(decimal? p) => p switch
    {
        null => Color.Default,
        >= 80 => Color.Success,
        >= 60 => Color.Info,
        >= 50 => Color.Warning,
        _ => Color.Error,
    };

    public static string MarkCss(SubjectResult s) => !s.IsEntered ? "mark-missing" : s.Passed ? "" : "mark-fail";
}
