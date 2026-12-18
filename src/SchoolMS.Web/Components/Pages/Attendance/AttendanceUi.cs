using MudBlazor;
using SchoolMS.Application.Attendance;
using SchoolMS.Domain.Attendance;

namespace SchoolMS.Web.Components.Pages.Attendance;

/// <summary>Colours and labels shared by the attendance screens.</summary>
public static class AttendanceUi
{
    public static readonly AttendanceStatus[] All = [AttendanceStatus.Present, AttendanceStatus.Absent, AttendanceStatus.Late, AttendanceStatus.Leave];

    public static Color Color(AttendanceStatus s) => s switch
    {
        AttendanceStatus.Present => MudBlazor.Color.Success,
        AttendanceStatus.Absent => MudBlazor.Color.Error,
        AttendanceStatus.Late => MudBlazor.Color.Warning,
        _ => MudBlazor.Color.Info,
    };

    public static string Css(AttendanceStatus? s) => s switch
    {
        AttendanceStatus.Present => "att-p",
        AttendanceStatus.Absent => "att-a",
        AttendanceStatus.Late => "att-l",
        AttendanceStatus.Leave => "att-lv",
        _ => "",
    };

    public static string Code(AttendanceStatus s) => AttendanceRules.Code(s);

    public static string Percent(decimal? p) => p is { } v ? $"{v:0.#}%" : "—";

    public static Color PercentColor(decimal? p) => p switch
    {
        null => MudBlazor.Color.Default,
        < 75 => MudBlazor.Color.Error,
        < 90 => MudBlazor.Color.Warning,
        _ => MudBlazor.Color.Success,
    };
}
