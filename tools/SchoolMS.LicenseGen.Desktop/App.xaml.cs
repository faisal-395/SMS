using System.Windows;
using System.Windows.Threading;

namespace SchoolMS.LicenseGen.Desktop;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // A mistake (unreadable file, wrong key…) shows a message instead of closing the app.
        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(args.Exception.Message, "SchoolMS License Generator", MessageBoxButton.OK, MessageBoxImage.Warning);
            args.Handled = true;
        };
        base.OnStartup(e);
    }
}
