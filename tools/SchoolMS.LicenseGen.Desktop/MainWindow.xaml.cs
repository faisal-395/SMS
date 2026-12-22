using System.Windows;
using System.Windows.Input;

namespace SchoolMS.LicenseGen.Desktop;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    private MainViewModel ViewModel => (MainViewModel)DataContext;

    /// <summary>A .lic file dropped anywhere on the window is checked.</summary>
    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) ViewModel.CheckFile(files[0]);
    }

    private void OnRegisterDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel.RenewCommand.CanExecute(null)) ViewModel.RenewCommand.Execute(null);
    }
}
