using System.Diagnostics;
using SchoolMS.LicenseGen.Core;
using SchoolMS.Licensing;

namespace SchoolMS.LicenseGen.Desktop;

/// <summary>
/// The licence generator window: a key bar at the top and four tabs (issue, check, issued licences, signing key).
/// Built in code (no designer file) so it stays readable in a diff.
/// </summary>
public sealed class MainForm : Form
{
    private const string AppTitle = "SchoolMS License Generator";
    private static readonly string[] Editions = ["Standard", "Premium"];

    private readonly AppSettings _settings;
    private readonly IssuedLog _log = new(AppSettings.IssuedLogPath);
    private KeyPair? _key;

    // Key bar
    private readonly Label _keyStatus = new() { AutoSize = true, Padding = new Padding(0, 6, 0, 0) };

    // Issue tab
    private readonly TextBox _school = new() { Width = 420 };
    private readonly TextBox _machine = new() { Width = 260, CharacterCasing = CharacterCasing.Upper, Font = new Font("Consolas", 11F) };
    private readonly Label _machineHint = new() { AutoSize = true, Padding = new Padding(6, 6, 0, 0) };
    private readonly ComboBox _edition = new() { Width = 180 };
    private readonly NumericUpDown _maxStudents = new() { Minimum = 1, Maximum = 100_000, Value = 500, Increment = 50, Width = 120, ThousandsSeparator = true };
    private readonly DateTimePicker _issued = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "dd MMM yyyy", Width = 150 };
    private readonly DateTimePicker _expires = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "dd MMM yyyy", Width = 150 };
    private readonly TextBox _features = new() { Width = 420, PlaceholderText = "Optional, comma-separated" };
    private readonly Button _generate = new() { Text = "Generate licence…", AutoSize = true, Padding = new Padding(12, 4, 12, 4) };
    private readonly Label _issueResult = new() { AutoSize = true, MaximumSize = new Size(640, 0), Padding = new Padding(0, 8, 0, 0) };

    // Check tab
    private readonly TextBox _checkOutput = new() { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 10.5F) };

    // Issued tab
    private readonly DataGridView _grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        BackgroundColor = SystemColors.Window, BorderStyle = BorderStyle.None,
    };
    private readonly TextBox _search = new() { Width = 260, PlaceholderText = "Search school or machine ID" };
    private IReadOnlyList<IssuedRecord> _records = [];

    // Key tab
    private readonly TextBox _publicKey = new() { Multiline = true, ReadOnly = true, Width = 620, Height = 110, Font = new Font("Consolas", 9.5F) };
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill };

    public MainForm(AppSettings settings)
    {
        _settings = settings;
        Text = AppTitle;
        Font = new Font("Segoe UI", 10F);
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(820, 600);
        Size = new Size(900, 660);
        StartPosition = FormStartPosition.CenterScreen;

        _tabs.TabPages.Add(BuildIssueTab());
        _tabs.TabPages.Add(BuildCheckTab());
        _tabs.TabPages.Add(BuildIssuedTab());
        _tabs.TabPages.Add(BuildKeyTab());
        Controls.Add(_tabs);
        Controls.Add(BuildKeyBar());

        LoadKey(_settings.PrivateKeyPath, quiet: true);
        RefreshIssued();
    }

    // ------------------------------------------------------------------ key bar

    private Control BuildKeyBar()
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10, 8, 10, 8), BackColor = Color.FromArgb(0xEE, 0xF3, 0xF9) };
        bar.Controls.Add(_keyStatus);
        return bar;
    }

    private void LoadKey(string? path, bool quiet)
    {
        _key = null;
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            try
            {
                _key = LicenseKeys.LoadFile(path);
                if (_settings.PrivateKeyPath != path) { _settings.PrivateKeyPath = path; _settings.Save(); }
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
            {
                if (!quiet) Error(ex.Message);
            }
        }
        else if (!quiet && path is not null)
        {
            Error($"The key file was not found:\n{path}");
        }

        if (_key is null)
        {
            _keyStatus.Text = "⚠  No signing key loaded. Open the \"Signing key\" tab to create your key (first time) or choose your existing key file.";
            _keyStatus.ForeColor = Color.FromArgb(0xB3, 0x5C, 0x00);
            _publicKey.Text = "";
        }
        else
        {
            _keyStatus.Text = $"✔  Signing key: {_settings.PrivateKeyPath}     Key ID: {_key.KeyId}";
            _keyStatus.ForeColor = Color.FromArgb(0x1B, 0x5E, 0x20);
            _publicKey.Text = _key.PublicPem.Replace("\n", Environment.NewLine, StringComparison.Ordinal);
        }
        _generate.Enabled = _key is not null;
    }

    // ------------------------------------------------------------------ issue

    private TabPage BuildIssueTab()
    {
        _edition.Items.AddRange(Editions);
        _edition.Text = "Standard";
        _issued.Value = DateTime.Today;
        _expires.Value = DateTime.Today.AddYears(1).AddDays(-1);
        _machine.TextChanged += (_, _) => ShowMachineHint();
        _generate.Click += (_, _) => Generate();
        ShowMachineHint();

        var oneYear = new Button { Text = "+1 year", AutoSize = true };
        oneYear.Click += (_, _) => _expires.Value = _issued.Value.AddYears(1).AddDays(-1);
        var twoYears = new Button { Text = "+2 years", AutoSize = true };
        twoYears.Click += (_, _) => _expires.Value = _issued.Value.AddYears(2).AddDays(-1);

        var grid = Grid();
        AddRow(grid, "School name", _school);
        AddRow(grid, "Machine ID", Row(_machine, _machineHint));
        AddRow(grid, "", Hint("Shown on the school PC under Licence (or on the Activation page of a new install). Ask the school to send it."));
        AddRow(grid, "Edition", _edition);
        AddRow(grid, "Maximum students", _maxStudents);
        AddRow(grid, "Issue date", _issued);
        AddRow(grid, "Valid until", Row(_expires, oneYear, twoYears));
        AddRow(grid, "Features", _features);
        AddRow(grid, "", Row(_generate));
        AddRow(grid, "", _issueResult);

        return Page("Issue licence", grid);
    }

    private void ShowMachineHint()
    {
        var formatted = LicenseRequest.FormatMachineId(_machine.Text);
        var id = formatted.Replace("-", "", StringComparison.Ordinal);
        if (id.Length == 0) { _machineHint.Text = "e.g. 7K2M-QX9D-4HTR-B8NW"; _machineHint.ForeColor = SystemColors.GrayText; }
        else if (id.Length == 16 && id.All(char.IsLetterOrDigit)) { _machineHint.Text = "✔ " + formatted; _machineHint.ForeColor = Color.FromArgb(0x1B, 0x5E, 0x20); }
        else { _machineHint.Text = $"{id.Length}/16 characters"; _machineHint.ForeColor = Color.FromArgb(0xB3, 0x26, 0x1E); }
    }

    private void Generate()
    {
        if (_key is null) { Error("Load your signing key first (Signing key tab)."); return; }
        var request = new LicenseRequest
        {
            SchoolName = _school.Text,
            MachineId = _machine.Text,
            Edition = _edition.Text,
            MaxStudents = (int)_maxStudents.Value,
            IssuedAt = DateOnly.FromDateTime(_issued.Value),
            ExpiresAt = DateOnly.FromDateTime(_expires.Value),
            Features = _features.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        };
        var errors = request.Validate();
        if (errors.Count > 0) { Error(string.Join(Environment.NewLine, errors)); return; }

        var signed = LicenseIssuer.Issue(request, _key);
        using var dialog = new SaveFileDialog
        {
            Title = "Save licence file", Filter = "SchoolMS licence (*.lic)|*.lic", FileName = LicenseIssuer.SuggestedFileName(signed.License),
            InitialDirectory = Directory.Exists(_settings.OutputFolder) ? _settings.OutputFolder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            OverwritePrompt = true,
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        File.WriteAllText(dialog.FileName, LicenseCodec.Write(signed));
        _settings.OutputFolder = Path.GetDirectoryName(dialog.FileName);
        _settings.Save();
        _log.Append(signed.License, _key.KeyId, dialog.FileName);
        RefreshIssued();

        var l = signed.License;
        _issueResult.ForeColor = Color.FromArgb(0x1B, 0x5E, 0x20);
        _issueResult.Text = $"✔  Saved {Path.GetFileName(dialog.FileName)}: {l.SchoolName}, {l.MaxStudents:N0} students, valid until {l.ExpiresAt:dd MMM yyyy}.";
        if (MessageBox.Show(this,
                $"Licence saved:\n{dialog.FileName}\n\nSend this file to the school. They open SchoolMS → Administration → Licence and upload it.\n\nOpen the folder now?",
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{dialog.FileName}\"") { UseShellExecute = true });
        }
    }

    // ------------------------------------------------------------------ check

    private TabPage BuildCheckTab()
    {
        var open = new Button { Text = "Open licence file…", AutoSize = true, Padding = new Padding(12, 4, 12, 4) };
        open.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Title = "Open licence file", Filter = "SchoolMS licence (*.lic)|*.lic|All files (*.*)|*.*" };
            if (dialog.ShowDialog(this) == DialogResult.OK) CheckFile(dialog.FileName);
        };

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 8) };
        top.Controls.Add(open);
        top.Controls.Add(Hint("…or drag a .lic file onto this window."));
        _checkOutput.Text = "Open a licence file to see what it contains and whether your key signed it.";

        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12), AllowDrop = true };
        panel.Controls.Add(_checkOutput);
        panel.Controls.Add(top);
        panel.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        panel.DragDrop += (_, e) => { if (e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) CheckFile(files[0]); };

        var page = new TabPage("Check a licence") { UseVisualStyleBackColor = true };
        page.Controls.Add(panel);
        return page;
    }

    private void CheckFile(string path)
    {
        string text;
        try { text = File.ReadAllText(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Error(ex.Message); return; }

        var nl = Environment.NewLine;
        // Without a loaded key, check against the key built into this copy of SchoolMS.Licensing.
        var publicPem = _key?.PublicPem ?? LicenseVerifier.PublicKeyPem;
        var check = LicenseChecker.Check(text, publicPem);
        if (check.License is not { } l)
        {
            _checkOutput.Text = $"{path}{nl}{nl}✘  This is not a SchoolMS licence file.{nl}{check.Error}";
            return;
        }
        var today = DateOnly.FromDateTime(DateTime.Today);
        var days = l.ExpiresAt.DayNumber - today.DayNumber;
        var expiry = days < 0 ? $"EXPIRED {-days} day(s) ago" : days <= 30 ? $"expires in {days} day(s)" : $"{days} days left";
        _checkOutput.Text =
            $"{path}{nl}{nl}" +
            $"School         {l.SchoolName}{nl}" +
            $"Machine ID     {l.MachineId}{nl}" +
            $"Edition        {l.Edition}{nl}" +
            $"Max students   {l.MaxStudents:N0}{nl}" +
            $"Issued         {l.IssuedAt:dd MMM yyyy}{nl}" +
            $"Valid until    {l.ExpiresAt:dd MMM yyyy}  ({expiry}){nl}" +
            $"Features       {(l.Features.Count == 0 ? "—" : string.Join(", ", l.Features))}{nl}{nl}" +
            (check.SignatureValid
                ? $"✔  Signature is valid for key {LicenseVerifier.KeyId(publicPem)}."
                : $"✘  Signature does NOT match key {LicenseVerifier.KeyId(publicPem)}. The file was changed, or it was signed with a different key.");
        _tabs.SelectedIndex = 1;
    }

    // ------------------------------------------------------------------ issued licences

    private TabPage BuildIssuedTab()
    {
        _search.TextChanged += (_, _) => BindIssued();
        var renew = new Button { Text = "Renew selected…", AutoSize = true };
        renew.Click += (_, _) => RenewSelected();
        var excel = new Button { Text = "Open in Excel", AutoSize = true };
        excel.Click += (_, _) =>
        {
            if (File.Exists(_log.Path)) Process.Start(new ProcessStartInfo(_log.Path) { UseShellExecute = true });
            else Info("No licences have been issued yet.");
        };
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) RenewSelected(); };
        // Columns are generated when the grid binds, which can happen again later (e.g. when the tab is first shown).
        _grid.DataBindingComplete += (_, _) =>
        {
            if (_grid.Columns["Record"] is { } hidden) hidden.Visible = false;
            if (_grid.Columns["ValidUntil"] is { } valid) valid.HeaderText = "Valid until";
        };

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 8) };
        top.Controls.AddRange([_search, renew, excel]);
        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12) };
        panel.Controls.Add(_grid);
        panel.Controls.Add(top);
        var page = new TabPage("Issued licences") { UseVisualStyleBackColor = true };
        page.Controls.Add(panel);
        return page;
    }

    private void RefreshIssued()
    {
        _records = _log.Read();
        BindIssued();
    }

    private void BindIssued()
    {
        var term = _search.Text.Trim();
        var rows = _records.Where(r => term.Length == 0
                || r.SchoolName.Contains(term, StringComparison.OrdinalIgnoreCase)
                || r.MachineId.Replace("-", "", StringComparison.Ordinal).Contains(term.Replace("-", "", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase))
            .Select(r => new
            {
                School = r.SchoolName, Machine = r.MachineId, r.Edition, Students = r.MaxStudents,
                Issued = r.IssuedAt.ToString("dd MMM yyyy"), ValidUntil = r.ExpiresAt.ToString("dd MMM yyyy"), Created = r.CreatedAt.ToString("dd MMM yyyy HH:mm"),
                Record = r,
            })
            .ToList();
        _grid.DataSource = rows;
    }

    private void RenewSelected()
    {
        if (_grid.CurrentRow?.DataBoundItem?.GetType().GetProperty("Record")?.GetValue(_grid.CurrentRow.DataBoundItem) is not IssuedRecord r)
        {
            Info("Select a licence in the list first.");
            return;
        }
        _school.Text = r.SchoolName;
        _machine.Text = r.MachineId;
        _edition.Text = r.Edition;
        _maxStudents.Value = Math.Clamp(r.MaxStudents, (int)_maxStudents.Minimum, (int)_maxStudents.Maximum);
        var start = r.ExpiresAt.ToDateTime(TimeOnly.MinValue).AddDays(1);
        _issued.Value = DateTime.Today;
        _expires.Value = (start > DateTime.Today ? start : DateTime.Today).AddYears(1).AddDays(-1);
        _issueResult.Text = $"Renewal for {r.SchoolName}: check the details and click Generate.";
        _issueResult.ForeColor = SystemColors.ControlText;
        _tabs.SelectedIndex = 0;
    }

    // ------------------------------------------------------------------ signing key

    private TabPage BuildKeyTab()
    {
        var choose = new Button { Text = "Choose my key file…", AutoSize = true, Padding = new Padding(12, 4, 12, 4) };
        choose.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Title = "Choose your SchoolMS private key", Filter = "Private key (*.pem)|*.pem|All files (*.*)|*.*" };
            if (dialog.ShowDialog(this) == DialogResult.OK) LoadKey(dialog.FileName, quiet: false);
        };
        var create = new Button { Text = "Create a new key…", AutoSize = true, Padding = new Padding(12, 4, 12, 4) };
        create.Click += (_, _) => CreateKey();
        var export = new Button { Text = "Save public key as…", AutoSize = true };
        export.Click += (_, _) => ExportPublicKey();
        var copy = new Button { Text = "Copy public key", AutoSize = true };
        copy.Click += (_, _) => { if (_key is not null) { Clipboard.SetText(_key.PublicPem); Info("Public key copied."); } };

        var grid = Grid();
        AddRow(grid, "", Hint(
            "Your private key signs every licence. Create it once, keep a backup (for example on a USB drive), and never share it.\n" +
            "If you lose it you cannot renew licences; if someone copies it they can make licences."));
        AddRow(grid, "Signing key", Row(choose, create));
        AddRow(grid, "Public key", _publicKey);
        AddRow(grid, "", Row(export, copy));
        AddRow(grid, "", Hint(
            "SchoolMS only accepts licences signed by the key whose PUBLIC half is built into it. After creating a key:\n" +
            "  1. Save the public key into the SchoolMS source as  src\\SchoolMS.Licensing\\Keys\\public.pem\n" +
            "  2. Rebuild SchoolMS and its installer (build\\build-installers.ps1).\n" +
            "  3. On an installed school PC, Administration → Licence shows the Key ID: it must match the Key ID above."));
        AddRow(grid, "Settings folder", Row(Hint(AppSettings.Folder), LinkButton("Open", () => OpenFolder(AppSettings.Folder))));

        return Page("Signing key", grid);
    }

    private void CreateKey()
    {
        if (_key is not null && MessageBox.Show(this,
                "You already have a signing key. A NEW key means SchoolMS must be rebuilt with the new public key, and licences signed with the old key will not work on those copies.\n\nCreate a new key anyway?",
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

        using var dialog = new SaveFileDialog
        {
            Title = "Save your NEW private key (keep it secret and backed up)", Filter = "Private key (*.pem)|*.pem",
            FileName = "schoolms-private.pem", OverwritePrompt = false,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var pair = LicenseKeys.Create();
            LicenseKeys.SavePrivateKey(dialog.FileName, pair);
            var publicPath = Path.Combine(Path.GetDirectoryName(dialog.FileName)!, "public.pem");
            if (!File.Exists(publicPath)) File.WriteAllText(publicPath, pair.PublicPem + Environment.NewLine);
            LoadKey(dialog.FileName, quiet: false);
            Info($"Key created. Key ID: {pair.KeyId}\n\nPrivate key: {dialog.FileName}\nPublic key:  {publicPath}\n\n" +
                 "Back up the private key now. Then copy public.pem into the SchoolMS source (src\\SchoolMS.Licensing\\Keys\\public.pem) and rebuild SchoolMS.");
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            Error(ex.Message);
        }
    }

    private void ExportPublicKey()
    {
        if (_key is null) { Error("Load or create your signing key first."); return; }
        using var dialog = new SaveFileDialog { Title = "Save public key", Filter = "Public key (*.pem)|*.pem", FileName = "public.pem" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        File.WriteAllText(dialog.FileName, _key.PublicPem + Environment.NewLine);
        Info($"Public key saved:\n{dialog.FileName}");
    }

    // ------------------------------------------------------------------ helpers

    private static TableLayoutPanel Grid()
    {
        var grid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(16) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        return grid;
    }

    private static void AddRow(TableLayoutPanel grid, string label, Control control)
    {
        grid.RowCount++;
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        grid.Controls.Add(new Label { Text = label, AutoSize = true, Padding = new Padding(0, 7, 8, 0), Font = new Font("Segoe UI", 10F, FontStyle.Bold) });
        control.Margin = new Padding(3, 4, 3, 4);
        grid.Controls.Add(control);
    }

    private static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        row.Controls.AddRange(controls);
        return row;
    }

    private static Label Hint(string text) =>
        new() { Text = text, AutoSize = true, MaximumSize = new Size(640, 0), ForeColor = SystemColors.GrayText, Padding = new Padding(0, 6, 0, 0) };

    private static LinkLabel LinkButton(string text, Action action)
    {
        var link = new LinkLabel { Text = text, AutoSize = true, Padding = new Padding(8, 6, 0, 0) };
        link.LinkClicked += (_, _) => action();
        return link;
    }

    private static TabPage Page(string title, Control content)
    {
        var page = new TabPage(title) { UseVisualStyleBackColor = true, AutoScroll = true };
        page.Controls.Add(content);
        return page;
    }

    private static void OpenFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }

    private void Info(string message) => MessageBox.Show(this, message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
    private void Error(string message) => MessageBox.Show(this, message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
}
