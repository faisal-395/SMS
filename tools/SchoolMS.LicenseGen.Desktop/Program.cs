namespace SchoolMS.LicenseGen.Desktop;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
            MessageBox.Show(e.Exception.Message, "SchoolMS License Generator", MessageBoxButtons.OK, MessageBoxIcon.Error);
        Application.Run(new MainForm(AppSettings.Load()));
    }
}
