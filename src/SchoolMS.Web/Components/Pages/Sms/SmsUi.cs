using MudBlazor;
using SchoolMS.Domain.Messaging;

namespace SchoolMS.Web.Components.Pages.Sms;

public static class SmsUi
{
    public static string Purpose(SmsPurpose p) => p switch
    {
        SmsPurpose.AbsentAlert => "Absent alert",
        SmsPurpose.FeeReminder => "Fee reminder",
        _ => "General",
    };

    public static Color StatusColor(SmsStatus s) => s switch
    {
        SmsStatus.Sent => Color.Success,
        SmsStatus.Pending => Color.Info,
        SmsStatus.Failed => Color.Error,
        _ => Color.Default,
    };

    public static string StatusIcon(SmsStatus s) => s switch
    {
        SmsStatus.Sent => Icons.Material.Outlined.DoneAll,
        SmsStatus.Pending => Icons.Material.Outlined.Schedule,
        SmsStatus.Failed => Icons.Material.Outlined.ErrorOutline,
        _ => Icons.Material.Outlined.Block,
    };
}
