using System.Windows;
using System.Windows.Input;

namespace SchoolMS.LicenseGen.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        FitToScreen();
    }

    /// <summary>
    /// Opens at 90% of the screen's free area (without the taskbar), centred; maximised on small screens such as
    /// 1366×768 laptops where 90% would be cramped.
    /// </summary>
    private void FitToScreen()
    {
        var area = SystemParameters.WorkArea;
        if (area.Width < 1280 || area.Height < 760)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = area.Left;
            Top = area.Top;
            Width = area.Width;
            Height = area.Height;
            WindowState = WindowState.Maximized;
            return;
        }
        Width = Math.Min(area.Width * 0.9, 1600);
        Height = Math.Min(area.Height * 0.9, 1000);
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = area.Left + (area.Width - Width) / 2;
        Top = area.Top + (area.Height - Height) / 2;
    }

    private MainViewModel ViewModel => (MainViewModel)DataContext;

    /// <summary>A .lic file dropped anywhere on the window is checked.</summary>
    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) ViewModel.CheckFile(files[0]);
    }

    /// <summary>Keeps the newest build output in view.</summary>
    private void OnBuildLogChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => BuildLogBox.ScrollToEnd();

    private void OnRegisterDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel.RenewCommand.CanExecute(null)) ViewModel.RenewCommand.Execute(null);
    }
}
