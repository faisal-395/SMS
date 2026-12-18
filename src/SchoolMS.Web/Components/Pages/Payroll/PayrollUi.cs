using MudBlazor;
using SchoolMS.Domain.Payroll;

namespace SchoolMS.Web.Components.Pages.Payroll;

public static class PayrollUi
{
    public static Color StatusColor(SalarySlipStatus s) => s switch
    {
        SalarySlipStatus.Paid => Color.Success,
        SalarySlipStatus.Finalized => Color.Info,
        _ => Color.Warning,
    };

    public static string StatusIcon(SalarySlipStatus s) => s switch
    {
        SalarySlipStatus.Paid => Icons.Material.Filled.CheckCircle,
        SalarySlipStatus.Finalized => Icons.Material.Filled.Lock,
        _ => Icons.Material.Outlined.EditNote,
    };

    public static string Rs(decimal v) => Application.Common.Money.Format(v);

    public static string Describe(SalaryCalcType t, decimal amount) =>
        t == SalaryCalcType.Fixed ? Rs(amount) : $"{amount:0.##}% of basic";
}
