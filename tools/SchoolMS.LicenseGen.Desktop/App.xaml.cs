using System.Windows;
using System.Windows.Threading;

namespace SchoolMS.LicenseGen.Desktop;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Dates as 23-Dec-2026 everywhere (date pickers use the current culture's short date pattern), so 12/01 can't be
        // read as 1 December or 12 January, whatever the Windows region setting is.
        var culture = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.CurrentCulture.Clone();
        culture.DateTimeFormat.ShortDatePattern = "dd-MMM-yyyy";
        culture.DateTimeFormat.FirstDayOfWeek = DayOfWeek.Monday;
        System.Globalization.CultureInfo.CurrentCulture = culture;
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = culture;

        // A mistake (unreadable file, wrong key…) shows a message instead of closing the app.
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, "SchoolMS License Generator", MessageBoxButton.OK, MessageBoxImage.Warning);
            args.Handled = true;
        };
        base.OnStartup(e);
    }
}
