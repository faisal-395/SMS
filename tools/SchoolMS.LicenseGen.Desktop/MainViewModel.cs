using System.IO;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using SchoolMS.LicenseGen.Core;
using SchoolMS.Licensing;

namespace SchoolMS.LicenseGen.Desktop;

/// <summary>A module tick box on the Issue tab.</summary>
public sealed class ModuleOption(string key, Action changed) : ObservableObject
{
    private bool _selected;
    public string Key { get; } = key;
    public string Name { get; } = LicenseModules.DisplayName(key);
    public string Description { get; } = LicenseModules.Description(key);
    public bool Selected
    {
        get => _selected;
        set { if (Set(ref _selected, value)) changed(); }
    }
}

/// <summary>A package button (Basic / Standard / Pro).</summary>
public sealed record PackageOption(string Name, string Description);

/// <summary>A row of the Licences tab.</summary>
public sealed record RegisterRow(IssuedLicense Entry, DateOnly Today)
{
    public string Id => Entry.Id;
    public string Issued => Entry.License.IssuedAt.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
    public string School => Entry.License.SchoolName;
    public string Contact => string.Join(" · ", new[] { Entry.ContactName, Entry.Phone }.Where(s => !string.IsNullOrWhiteSpace(s)));
    public string City => Entry.City ?? "";
    public string Package => Entry.License.Edition;
    public string Modules => LicenseIssuer.ModulesText(Entry.License.Features);
    public string Students => Entry.License.MaxStudents.ToString("#,0", CultureInfo.InvariantCulture);
    public string Expires => Entry.License.ExpiresAt.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
    public string Status => Entry.Status(Today);
    public bool IsExpired => Status == "Expired";
    public bool IsExpiring => Status.StartsWith("Expires", StringComparison.Ordinal);
}

/// <summary>Everything the window shows and does. Dialogs and the clipboard are used directly: this is a small vendor tool.</summary>
public sealed class MainViewModel : ObservableObject
{
    private const string Title = "SchoolMS License Generator";
    private readonly VendorPaths _paths = VendorPaths.Default();
    private readonly SigningKeyStore _keys;
    private readonly LicenseRegister _register;
    private readonly AppSettings _settings;
    private KeyPair? _key;

    public MainViewModel()
    {
        _keys = new SigningKeyStore(_paths);
        _register = new LicenseRegister(_paths);
        _settings = AppSettings.Load(_paths);
        _sourceFolder = _settings.SourceFolder ?? AppProjectKey.FindRepository(AppContext.BaseDirectory) ?? "";

        Modules = new(LicenseModules.All.Select(m => new ModuleOption(m, ModulesChanged)));
        Packages = LicensePackages.All.Select(p => new PackageOption(p, LicensePackages.Describe(p))).ToList();

        SelectPackageCommand = new RelayCommand(p => SelectPackage(p as string));
        SelectAllModulesCommand = new RelayCommand(p => { foreach (var m in Modules) m.Selected = p is true; });
        SetStudentsCommand = new RelayCommand(p => MaxStudents = p as string ?? MaxStudents);
        SetExpiryMonthsCommand = new RelayCommand(p => SetExpiry(int.Parse((string)p!, CultureInfo.InvariantCulture)));
        IssueCommand = new RelayCommand(Issue, () => _key is not null);
        ClearFormCommand = new RelayCommand(ClearForm);
        CopyLicenceCommand = new RelayCommand(() => Copy(LastIssued?.Text, "Licence text copied. The school can paste it under Administration → Licence."), () => LastIssued is not null);
        CopyMessageCommand = new RelayCommand(() => Copy(LastIssued is { } l ? LicenseIssuer.Message(l.License, l.ContactName) : null, "Message copied. Paste it into WhatsApp and attach the .lic file."), () => LastIssued is not null);
        SaveLicenceCommand = new RelayCommand(() => SaveAs(LastIssued), () => LastIssued is not null);
        ShowLicenceFileCommand = new RelayCommand(() => ShowInExplorer(LastFile), () => LastFile is not null);

        RenewCommand = new RelayCommand(() => Renew(SelectedRow?.Entry), () => SelectedRow is not null);
        CopySelectedCommand = new RelayCommand(() => Copy(SelectedRow?.Entry.Text, "Licence text copied."), () => SelectedRow is not null);
        MessageSelectedCommand = new RelayCommand(() => Copy(SelectedRow is { } r ? LicenseIssuer.Message(r.Entry.License, r.Entry.ContactName) : null, "Message copied."), () => SelectedRow is not null);
        SaveSelectedCommand = new RelayCommand(() => SaveAs(SelectedRow?.Entry), () => SelectedRow is not null);
        ExportRegisterCommand = new RelayCommand(ExportRegister);
        DeleteLicencesCommand = new RelayCommand(p => Delete(p as System.Collections.IList));

        OpenCheckFileCommand = new RelayCommand(OpenCheckFile);
        CheckPastedCommand = new RelayCommand(() => CheckText(CheckInput, "Pasted text"), () => !string.IsNullOrWhiteSpace(CheckInput));

        BrowseSourceCommand = new RelayCommand(BrowseSource);
        AddKeyToSourceCommand = new RelayCommand(AddKeyToSource, () => _key is not null);
        BackupKeyCommand = new RelayCommand(BackupKey, () => _key is not null);
        ImportKeyCommand = new RelayCommand(ImportKey);
        NewKeyCommand = new RelayCommand(NewKey);
        OpenDataFolderCommand = new RelayCommand(() => OpenFolder(_paths.Root));

        _installerVersion = _settings.InstallerVersion ?? "1.0.0";
        _outputFolder = _settings.InstallerOutputFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "SchoolMS installers");
        _postgresInstaller = _settings.PostgresInstaller ?? "";
        BuildInstallerCommand = new RelayCommand(BuildInstaller, () => !IsBuilding && _key is not null);
        CancelBuildCommand = new RelayCommand(() => _buildCancel?.Cancel(), () => IsBuilding);
        BrowseOutputCommand = new RelayCommand(BrowseOutput);
        BrowsePostgresCommand = new RelayCommand(BrowsePostgres);
        OpenPostgresPageCommand = new RelayCommand(() => Process.Start(new ProcessStartInfo(InstallerBuilder.PostgresDownloadPage) { UseShellExecute = true }));
        OpenInnoPageCommand = new RelayCommand(() => Process.Start(new ProcessStartInfo("https://jrsoftware.org/isdl.php") { UseShellExecute = true }));
        OpenOutputCommand = new RelayCommand(() => { if (LastInstaller is not null) ShowInExplorer(LastInstaller); else OpenFolder(OutputFolder); });
        InstallerForSelectedCommand = new RelayCommand(() => InstallerFor(SelectedRow?.Entry), () => SelectedRow is not null);
        InstallerForLastCommand = new RelayCommand(() => InstallerFor(LastIssued), () => LastIssued is not null);

        LoadKey();
        ClearForm();
        RefreshRegister();
    }

    // ------------------------------------------------------------------ build installer

    /// <summary>Licences that can go into an installer: the newest per school, current key, not expired.</summary>
    public ObservableCollection<IssuedLicense> InstallerLicences { get; } = [];

    private bool _trialInstaller = true;
    /// <summary>True: a 15-day trial installer for any school. False: the chosen school's licence goes inside.</summary>
    public bool TrialInstaller
    {
        get => _trialInstaller;
        set { if (Set(ref _trialInstaller, value)) { OnPropertyChanged(nameof(SchoolInstaller)); OnPropertyChanged(nameof(InstallerFileName)); } }
    }

    public bool SchoolInstaller { get => !TrialInstaller; set => TrialInstaller = !value; }

    private IssuedLicense? _installerLicence;
    public IssuedLicense? InstallerLicence
    {
        get => _installerLicence;
        set { if (Set(ref _installerLicence, value)) OnPropertyChanged(nameof(InstallerFileName)); }
    }

    private string _installerVersion;
    public string InstallerVersion
    {
        get => _installerVersion;
        set { if (Set(ref _installerVersion, value)) OnPropertyChanged(nameof(InstallerFileName)); }
    }

    private string _outputFolder;
    public string OutputFolder { get => _outputFolder; set => Set(ref _outputFolder, value); }

    private string _postgresInstaller;
    public string PostgresInstaller { get => _postgresInstaller; set { if (Set(ref _postgresInstaller, value)) OnPropertyChanged(nameof(PostgresStatus)); } }

    private bool _runTests;
    public bool RunTests { get => _runTests; set => Set(ref _runTests, value); }

    public string InstallerFileName =>
        $"SchoolMS-Setup-{InstallerVersion}{(TrialInstaller ? "" : InstallerBuilder.Suffix(InstallerLicence))}.exe";

    public string InnoStatus => File.Exists(InstallerBuilder.DefaultIscc())
        ? "✔ Inno Setup found." : "✘ Inno Setup 6 is not installed. Install it once (free), then reopen this tab.";

    public string PostgresStatus =>
        !string.IsNullOrWhiteSpace(PostgresInstaller) ? (File.Exists(PostgresInstaller) ? "✔ Will be packed into the installer." : "✘ File not found.")
        : AppProjectKey.FindRepository(SourceFolder) is { } repo && File.Exists(InstallerBuilder.RedistPostgres(repo)) ? "✔ Already in installer\\redist (used again)."
        : "✘ Choose the PostgreSQL 16 Windows x86-64 installer (.exe), downloaded once from EnterpriseDB.";

    private bool _isBuilding;
    public bool IsBuilding { get => _isBuilding; private set { if (Set(ref _isBuilding, value)) CommandManager.InvalidateRequerySuggested(); } }

    private string _buildLog = "";
    public string BuildLog { get => _buildLog; private set => Set(ref _buildLog, value); }

    private string? _buildStatus;
    public string? BuildStatus { get => _buildStatus; private set => Set(ref _buildStatus, value); }

    private bool _buildOk;
    public bool BuildOk { get => _buildOk; private set => Set(ref _buildOk, value); }

    private string? _lastInstaller;
    public string? LastInstaller { get => _lastInstaller; private set => Set(ref _lastInstaller, value); }

    private CancellationTokenSource? _buildCancel;
    private readonly System.Text.StringBuilder _log = new();

    private void RefreshInstallerLicences()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var keep = InstallerLicence?.Id;
        InstallerLicences.Clear();
        foreach (var l in _register.List()
                     .Where(l => l.License.ExpiresAt >= today && (l.KeyId is null || l.KeyId == _key?.KeyId))
                     .GroupBy(l => l.License.SchoolName.Trim(), StringComparer.OrdinalIgnoreCase)
                     .Select(g => g.OrderByDescending(l => l.IssuedAtUtc).First())
                     .OrderBy(l => l.License.SchoolName, StringComparer.OrdinalIgnoreCase))
            InstallerLicences.Add(l);
        InstallerLicence = InstallerLicences.FirstOrDefault(l => l.Id == keep) ?? InstallerLicences.FirstOrDefault();
    }

    private void InstallerFor(IssuedLicense? licence)
    {
        if (licence is null) return;
        RefreshInstallerLicences();
        var match = InstallerLicences.FirstOrDefault(l => l.Id == licence.Id);
        if (match is null)
        {
            Warn("That licence cannot go into an installer: it has expired, a newer licence exists for the school, or it was signed with an older key.");
            return;
        }
        InstallerLicence = match;
        TrialInstaller = false;
        SelectedTab = 4;
    }

    private void BrowseOutput()
    {
        var dialog = new OpenFolderDialog { Title = "Where should the installer be saved?" };
        if (Directory.Exists(OutputFolder)) dialog.InitialDirectory = OutputFolder;
        if (dialog.ShowDialog() == true) OutputFolder = dialog.FolderName;
    }

    private void BrowsePostgres()
    {
        var dialog = new OpenFileDialog { Title = "Choose the PostgreSQL 16 Windows x86-64 installer", Filter = "PostgreSQL installer (postgresql-16*.exe)|postgresql-16*.exe|Programs (*.exe)|*.exe" };
        if (dialog.ShowDialog() == true) PostgresInstaller = dialog.FileName;
    }

    private async void BuildInstaller()
    {
        if (_key is null || IsBuilding) return;
        if (AppProjectKey.FindRepository(SourceFolder) is not { } repo)
        {
            Warn("Choose the SchoolMS source folder first (Signing key tab).");
            SelectedTab = 3;
            return;
        }
        if (SchoolInstaller && InstallerLicence is null)
        {
            Warn("Choose the school whose licence goes inside, or pick \"Trial installer\".");
            return;
        }
        var options = new InstallerOptions
        {
            RepositoryRoot = repo,
            Version = InstallerVersion.Trim(),
            Key = _key,
            OutputDirectory = OutputFolder,
            License = SchoolInstaller ? InstallerLicence : null,
            PostgresInstaller = string.IsNullOrWhiteSpace(PostgresInstaller) ? null : PostgresInstaller.Trim(),
            RunTests = RunTests,
        };
        var problems = InstallerBuilder.Validate(options);
        if (problems.Count > 0)
        {
            BuildOk = false;
            BuildStatus = string.Join(Environment.NewLine, problems);
            return;
        }
        _settings.InstallerVersion = options.Version;
        _settings.InstallerOutputFolder = OutputFolder;
        _settings.PostgresInstaller = options.PostgresInstaller;
        _settings.Save(_paths);

        IsBuilding = true;
        BuildOk = false;
        LastInstaller = null;
        BuildStatus = "Building… this takes a few minutes. You can keep issuing licences meanwhile.";
        _log.Clear();
        BuildLog = "";
        _buildCancel = new CancellationTokenSource();
        var dispatcher = System.Windows.Application.Current.Dispatcher;
        void Log(string line) => dispatcher.BeginInvoke(() => { _log.AppendLine(line); BuildLog = _log.ToString(); });
        try
        {
            LastInstaller = await Task.Run(() => InstallerBuilder.BuildAsync(options, Log, _buildCancel.Token));
            BuildOk = true;
            BuildStatus = options.License is { } l
                ? $"✔ {Path.GetFileName(LastInstaller)} is ready. It installs SchoolMS for {l.License.SchoolName}, already activated ({l.License.Edition}, until {l.License.ExpiresAt:dd MMM yyyy})."
                : $"✔ {Path.GetFileName(LastInstaller)} is ready. It installs SchoolMS with a {LicenseEvaluator.TrialDays}-day free trial; send the school a licence before it ends.";
        }
        catch (OperationCanceledException)
        {
            BuildStatus = "Build cancelled.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            BuildStatus = "✘ " + ex.Message;
        }
        finally
        {
            IsBuilding = false;
            _buildCancel.Dispose();
            _buildCancel = null;
        }
    }

    // ------------------------------------------------------------------ key

    private string? _keyId;
    public string? KeyId { get => _keyId; private set => Set(ref _keyId, value); }

    private string? _keyMessage;
    public string? KeyMessage { get => _keyMessage; private set => Set(ref _keyMessage, value); }

    public string DataFolder => _paths.Root;

    private void LoadKey()
    {
        try
        {
            _key = _keys.EnsureKey();
            KeyId = _key.KeyId;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or ArgumentException or IOException)
        {
            _key = null;
            KeyId = null;
            KeyMessage = ex.Message;
            SelectedTab = 3;
        }
        OnPropertyChanged(nameof(SourceKeyStatus));
        OnPropertyChanged(nameof(SourceKeyMatches));
    }

    private string _sourceFolder;
    public string SourceFolder
    {
        get => _sourceFolder;
        set
        {
            if (!Set(ref _sourceFolder, value)) return;
            _settings.SourceFolder = value;
            _settings.Save(_paths);
            OnPropertyChanged(nameof(SourceKeyStatus));
            OnPropertyChanged(nameof(SourceKeyMatches));
            OnPropertyChanged(nameof(PostgresStatus));
        }
    }

    public bool SourceKeyMatches => _key is not null && AppProjectKey.FindRepository(SourceFolder) is { } repo && AppProjectKey.KeyIdIn(repo) == _key.KeyId;

    public string SourceKeyStatus
    {
        get
        {
            if (string.IsNullOrWhiteSpace(SourceFolder)) return "Choose the SchoolMS source folder (the one with SchoolMS.sln).";
            if (AppProjectKey.FindRepository(SourceFolder) is not { } repo) return "That folder is not the SchoolMS source (no SchoolMS.sln).";
            var inSource = AppProjectKey.KeyIdIn(repo);
            if (_key is not null && inSource == _key.KeyId) return $"✔ SchoolMS in this folder uses your key ({inSource}). Builds from it accept your licences.";
            return $"✘ SchoolMS in this folder uses key {inSource ?? "none"}, not yours. Click \"Put my key into SchoolMS\", then commit and rebuild.";
        }
    }

    private void BrowseSource()
    {
        var dialog = new OpenFolderDialog { Title = "Choose the SchoolMS source folder (with SchoolMS.sln)" };
        if (dialog.ShowDialog() == true) SourceFolder = AppProjectKey.FindRepository(dialog.FolderName) ?? dialog.FolderName;
    }

    private void AddKeyToSource()
    {
        if (_key is null) return;
        if (AppProjectKey.FindRepository(SourceFolder) is not { } repo) { Warn("Choose the SchoolMS source folder first (the one with SchoolMS.sln)."); return; }
        AppProjectKey.Write(repo, _key);
        OnPropertyChanged(nameof(SourceKeyStatus));
        OnPropertyChanged(nameof(SourceKeyMatches));
        KeyMessage = $"Public key written to {AppProjectKey.PublicKeyPath(repo)}. Commit it. (Installers made on the Build installer tab " +
                     "always use your key, even without this.)";
    }

    private void BackupKey()
    {
        var dialog = new SaveFileDialog { Title = "Back up the signing key (keep it secret: USB drive or private folder)", Filter = "Key backup (*.pem)|*.pem", FileName = $"schoolms-signing-key-{KeyId}.pem" };
        if (dialog.ShowDialog() != true) return;
        _keys.Backup(dialog.FileName);
        KeyMessage = $"Key saved to {dialog.FileName}. Anyone with this file can make licences: keep it safe.";
    }

    private void ImportKey()
    {
        if (_key is not null && !Confirm("Replace the current signing key with one from a backup?\n\nThe current key is kept in the data folder (keys\\old)."))
            return;
        var dialog = new OpenFileDialog { Title = "Import a signing key backup", Filter = "Key backup (*.pem)|*.pem|All files (*.*)|*.*" };
        if (dialog.ShowDialog() != true) return;
        var pair = _keys.Import(File.ReadAllText(dialog.FileName));
        LoadKey();
        KeyMessage = $"Key {pair.KeyId} imported.";
    }

    private void NewKey()
    {
        if (!Confirm("Make a NEW signing key?\n\nSchoolMS must then be rebuilt with the new public key, and copies built with the old key will NOT accept new licences. " +
                     "Licences already issued keep working on the copies they were made for.\n\nOnly do this if your key was lost or copied by someone else."))
            return;
        var pair = _keys.CreateNew();
        LoadKey();
        KeyMessage = $"New key {pair.KeyId}. Click \"Put my key into SchoolMS\", commit and rebuild. Back up the new key.";
    }

    // ------------------------------------------------------------------ tabs

    private int _selectedTab = 1;
    public int SelectedTab { get => _selectedTab; set => Set(ref _selectedTab, value); }

    // ------------------------------------------------------------------ issue

    public ObservableCollection<ModuleOption> Modules { get; }
    public IReadOnlyList<PackageOption> Packages { get; }

    private string _schoolName = "";
    public string SchoolName { get => _schoolName; set => Set(ref _schoolName, value); }

    private string? _contactName;
    public string? ContactName { get => _contactName; set => Set(ref _contactName, value); }

    private string? _phone;
    public string? Phone { get => _phone; set => Set(ref _phone, value); }

    private string? _city;
    public string? City { get => _city; set => Set(ref _city, value); }

    public string PackageName => LicensePackages.Matching(SelectedModules);

    private IReadOnlyList<string> SelectedModules => Modules.Where(m => m.Selected).Select(m => m.Key).ToList();

    private void ModulesChanged() => OnPropertyChanged(nameof(PackageName));

    private void SelectPackage(string? package)
    {
        if (package is null) return;
        var modules = LicensePackages.Modules(package);
        foreach (var m in Modules) m.Selected = modules.Contains(m.Key);
    }

    private string _maxStudents = "500";
    public string MaxStudents { get => _maxStudents; set => Set(ref _maxStudents, value); }

    private DateTime? _issuedOn;
    public DateTime? IssuedOn { get => _issuedOn; set { if (Set(ref _issuedOn, value)) OnPropertyChanged(nameof(ValidityText)); } }

    private DateTime? _expiresOn;
    public DateTime? ExpiresOn { get => _expiresOn; set { if (Set(ref _expiresOn, value)) OnPropertyChanged(nameof(ValidityText)); } }

    /// <summary>e.g. "365 days (1 year)" next to the dates, so a wrong date stands out.</summary>
    public string ValidityText
    {
        get
        {
            if (IssuedOn is not { } from || ExpiresOn is not { } to) return "";
            var days = (to.Date - from.Date).Days + 1;
            if (days <= 0) return "Ends before it starts";
            // Name the period only when it is exactly whole months (what the quick buttons set).
            var months = Enumerable.Range(1, 120).FirstOrDefault(m => from.Date.AddMonths(m).AddDays(-1) == to.Date);
            var span = months == 0 ? "" : months % 12 == 0 ? $"{months / 12} year{(months == 12 ? "" : "s")}" : $"{months} month{(months == 1 ? "" : "s")}";
            return span.Length == 0 ? $"{days} days" : $"{days} days ({span})";
        }
    }

    private void SetExpiry(int months)
    {
        // A renewal continues from the old expiry when that is still ahead.
        var start = (IssuedOn ?? DateTime.Today).Date;
        if (_renewFrom is { } from && from > start) start = from;
        ExpiresOn = start.AddMonths(months).AddDays(-1);
    }

    private string? _price;
    public string? Price { get => _price; set => Set(ref _price, value); }

    private string? _notes;
    public string? Notes { get => _notes; set => Set(ref _notes, value); }

    private string? _replaces;
    /// <summary>Register id of the licence being renewed.</summary>
    public string? Replaces { get => _replaces; private set => Set(ref _replaces, value); }
    private DateTime? _renewFrom;

    private string? _issueMessage;
    public string? IssueMessage { get => _issueMessage; private set => Set(ref _issueMessage, value); }

    private IssuedLicense? _lastIssued;
    public IssuedLicense? LastIssued
    {
        get => _lastIssued;
        private set { if (Set(ref _lastIssued, value)) OnPropertyChanged(nameof(LastSummary)); }
    }

    public string? LastSummary => LastIssued is not { } l ? null
        : $"{l.License.SchoolName} · {l.License.Edition}: {LicenseIssuer.ModulesText(l.License.Features)} · {l.License.MaxStudents:#,0} students · valid until {l.License.ExpiresAt:dd MMM yyyy}";

    private string? _lastFile;
    public string? LastFile { get => _lastFile; private set => Set(ref _lastFile, value); }

    private void ClearForm()
    {
        SchoolName = "";
        ContactName = Phone = City = Price = Notes = null;
        SelectPackage(LicensePackages.Standard);
        MaxStudents = "500";
        IssuedOn = DateTime.Today;
        _renewFrom = null;
        Replaces = null;
        SetExpiry(12);
        IssueMessage = null;
    }

    private void Issue()
    {
        if (_key is null) return;
        IssueMessage = null;
        if (!int.TryParse(MaxStudents.Replace(",", "", StringComparison.Ordinal), NumberStyles.Integer, CultureInfo.InvariantCulture, out var max))
        {
            IssueMessage = "Maximum students must be a number.";
            return;
        }
        decimal? price = null;
        if (!string.IsNullOrWhiteSpace(Price))
        {
            if (!decimal.TryParse(Price.Replace(",", "", StringComparison.Ordinal), NumberStyles.Number, CultureInfo.InvariantCulture, out var p) || p < 0)
            {
                IssueMessage = "Price must be a number (or leave it empty).";
                return;
            }
            price = p;
        }
        var request = new LicenseRequest
        {
            SchoolName = SchoolName,
            Modules = SelectedModules,
            MaxStudents = max,
            IssuedAt = DateOnly.FromDateTime(IssuedOn ?? DateTime.Today),
            ExpiresAt = DateOnly.FromDateTime(ExpiresOn ?? DateTime.Today),
        };
        var errors = request.Validate();
        if (errors.Count > 0)
        {
            IssueMessage = string.Join(Environment.NewLine, errors);
            return;
        }
        if (request.CleanModules.Count == 0 && !Confirm("No modules are ticked: the school gets students, fees, staff and backups only.\n\nIssue it anyway?"))
            return;

        var signed = LicenseIssuer.Issue(request, _key);
        var entry = new IssuedLicense
        {
            License = signed.License,
            Text = LicenseCodec.Write(signed),
            ContactName = Clean(ContactName),
            Phone = Clean(Phone),
            City = Clean(City),
            Price = price,
            Notes = Clean(Notes),
            Replaces = Replaces,
            KeyId = _key.KeyId,
        };
        LastFile = _register.Add(entry);
        LastIssued = entry;
        _renewFrom = null;
        Replaces = null;
        RefreshRegister();
    }

    private void Renew(IssuedLicense? entry)
    {
        if (entry is null) return;
        var l = entry.License;
        SchoolName = l.SchoolName;
        ContactName = entry.ContactName;
        Phone = entry.Phone;
        City = entry.City;
        foreach (var m in Modules) m.Selected = l.Features.Contains(m.Key, StringComparer.OrdinalIgnoreCase);
        MaxStudents = l.MaxStudents.ToString(CultureInfo.InvariantCulture);
        IssuedOn = DateTime.Today;
        _renewFrom = l.ExpiresAt.ToDateTime(TimeOnly.MinValue).AddDays(1);
        SetExpiry(12);
        Price = entry.Price?.ToString(CultureInfo.InvariantCulture);
        Notes = entry.Notes;
        Replaces = entry.Id;
        IssueMessage = null;
        LastIssued = null;
        LastFile = null;
        SelectedTab = 1;
    }

    // ------------------------------------------------------------------ register

    public ObservableCollection<RegisterRow> Register { get; } = [];

    private RegisterRow? _selectedRow;
    public RegisterRow? SelectedRow { get => _selectedRow; set => Set(ref _selectedRow, value); }

    private string? _search;
    public string? Search
    {
        get => _search;
        set { if (Set(ref _search, value)) RefreshRegister(); }
    }

    private string _registerSummary = "";
    public string RegisterSummary { get => _registerSummary; private set => Set(ref _registerSummary, value); }

    private void RefreshRegister()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        Register.Clear();
        foreach (var entry in _register.Search(Search)) Register.Add(new RegisterRow(entry, today));
        var all = _register.List().Select(e => new RegisterRow(e, today)).ToList();
        RefreshInstallerLicences();
        RegisterSummary = $"{all.Count} licences · {all.Count(r => r.IsExpiring)} expiring within {LicenseEvaluator.ExpiringSoonDays} days · {all.Count(r => r.IsExpired)} expired";
    }

    private void ExportRegister()
    {
        var dialog = new SaveFileDialog { Title = "Export licences", Filter = "CSV for Excel (*.csv)|*.csv", FileName = $"schoolms-licences-{DateTime.Today:yyyy-MM-dd}.csv" };
        if (dialog.ShowDialog() != true) return;
        File.WriteAllText(dialog.FileName, _register.ExportCsv(DateOnly.FromDateTime(DateTime.Today)), new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        ShowInExplorer(dialog.FileName);
    }

    private void Delete(System.Collections.IList? selected)
    {
        var rows = selected?.OfType<RegisterRow>().ToList() ?? (SelectedRow is { } r ? [r] : []);
        if (rows.Count == 0) return;
        var names = string.Join("\n", rows.Take(8).Select(x => $"• {x.School} ({x.Expires})")) + (rows.Count > 8 ? $"\n… and {rows.Count - 8} more" : "");
        if (!Confirm($"Delete {rows.Count} licence(s) from the register?\n\n{names}\n\nThis only removes them from your list; licences already sent keep working.")) return;
        _register.Remove(rows.Select(x => x.Id).ToList());
        RefreshRegister();
    }

    // ------------------------------------------------------------------ check

    private string? _checkInput;
    public string? CheckInput { get => _checkInput; set => Set(ref _checkInput, value); }

    private string? _checkResult;
    public string? CheckResult { get => _checkResult; private set => Set(ref _checkResult, value); }

    private bool? _checkOk;
    public bool? CheckOk { get => _checkOk; private set => Set(ref _checkOk, value); }

    private void OpenCheckFile()
    {
        var dialog = new OpenFileDialog { Title = "Open a licence file", Filter = "SchoolMS licence (*.lic)|*.lic|All files (*.*)|*.*" };
        if (dialog.ShowDialog() == true) CheckFile(dialog.FileName);
    }

    public void CheckFile(string path) => CheckText(File.ReadAllText(path), path);

    private void CheckText(string? text, string source)
    {
        SelectedTab = 2;
        var nl = Environment.NewLine;
        var publicPem = _key?.PublicPem ?? LicenseVerifier.PublicKeyPem;
        var check = LicenseChecker.Check(text ?? "", publicPem);
        if (check.License is not { } l)
        {
            CheckOk = false;
            CheckResult = $"{source}{nl}{nl}✘ This is not a SchoolMS licence. {check.Error}";
            return;
        }
        var days = l.ExpiresAt.DayNumber - DateOnly.FromDateTime(DateTime.Today).DayNumber;
        var expiry = days < 0 ? $"EXPIRED {-days} day(s) ago" : $"{days} day(s) left";
        var inRegister = _register.List().FirstOrDefault(e => e.Text.Trim() == (text ?? "").Trim());
        CheckOk = check.SignatureValid;
        CheckResult =
            $"{source}{nl}{nl}" +
            $"School          {l.SchoolName}{nl}" +
            $"Package         {l.Edition}{nl}" +
            $"Modules         {LicenseIssuer.ModulesText(l.Features)}{nl}" +
            $"Max students    {l.MaxStudents:#,0}{nl}" +
            $"Issued          {l.IssuedAt:dd MMM yyyy}{nl}" +
            $"Valid until     {l.ExpiresAt:dd MMM yyyy}  ({expiry}){nl}" +
            $"In register     {(inRegister is null ? "no" : $"yes ({inRegister.Id})")}{nl}{nl}" +
            (check.SignatureValid
                ? $"✔ Genuine: signed with your key {LicenseVerifier.KeyId(publicPem)}."
                : $"✘ NOT signed with your key {LicenseVerifier.KeyId(publicPem)}. It was changed, or made with a different key.");
    }

    // ------------------------------------------------------------------ commands

    public ICommand SelectPackageCommand { get; }
    public ICommand SelectAllModulesCommand { get; }
    public ICommand SetStudentsCommand { get; }
    public ICommand SetExpiryMonthsCommand { get; }
    public ICommand IssueCommand { get; }
    public ICommand ClearFormCommand { get; }
    public ICommand CopyLicenceCommand { get; }
    public ICommand CopyMessageCommand { get; }
    public ICommand SaveLicenceCommand { get; }
    public ICommand ShowLicenceFileCommand { get; }
    public ICommand RenewCommand { get; }
    public ICommand CopySelectedCommand { get; }
    public ICommand MessageSelectedCommand { get; }
    public ICommand SaveSelectedCommand { get; }
    public ICommand ExportRegisterCommand { get; }
    public ICommand DeleteLicencesCommand { get; }
    public ICommand OpenCheckFileCommand { get; }
    public ICommand CheckPastedCommand { get; }
    public ICommand BrowseSourceCommand { get; }
    public ICommand AddKeyToSourceCommand { get; }
    public ICommand BackupKeyCommand { get; }
    public ICommand ImportKeyCommand { get; }
    public ICommand NewKeyCommand { get; }
    public ICommand OpenDataFolderCommand { get; }
    public ICommand BuildInstallerCommand { get; }
    public ICommand CancelBuildCommand { get; }
    public ICommand BrowseOutputCommand { get; }
    public ICommand BrowsePostgresCommand { get; }
    public ICommand OpenPostgresPageCommand { get; }
    public ICommand OpenInnoPageCommand { get; }
    public ICommand OpenOutputCommand { get; }
    public ICommand InstallerForSelectedCommand { get; }
    public ICommand InstallerForLastCommand { get; }

    // ------------------------------------------------------------------ helpers

    private void SaveAs(IssuedLicense? entry)
    {
        if (entry is null) return;
        var dialog = new SaveFileDialog
        {
            Title = "Save licence file", Filter = "SchoolMS licence (*.lic)|*.lic", FileName = LicenseIssuer.SuggestedFileName(entry.License),
            InitialDirectory = Directory.Exists(_settings.SaveFolder) ? _settings.SaveFolder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dialog.ShowDialog() != true) return;
        File.WriteAllText(dialog.FileName, entry.Text);
        _settings.SaveFolder = Path.GetDirectoryName(dialog.FileName);
        _settings.Save(_paths);
        ShowInExplorer(dialog.FileName);
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static void Copy(string? text, string done)
    {
        if (string.IsNullOrEmpty(text)) return;
        Clipboard.SetText(text);
        MessageBox.Show(done, Title, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private static bool Confirm(string message) =>
        MessageBox.Show(message, Title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private static void Warn(string message) => MessageBox.Show(message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);

    private static void ShowInExplorer(string? file)
    {
        if (file is null || !File.Exists(file)) return;
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true });
    }

    private static void OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }
}
