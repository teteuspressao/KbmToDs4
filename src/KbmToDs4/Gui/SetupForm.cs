using System.ComponentModel;
using KbmToDs4.Engine;

namespace KbmToDs4.Gui;

/// <summary>
/// Start-up screen that installs the drivers. ViGEmBus is required: the app only opens once it is ready.
/// HidHide is optional. Returns DialogResult.OK to open the app, anything else to quit.
/// </summary>
public sealed class SetupForm : Form
{
    private const int ErrorCancelled = 1223; // the user answered "No" to the Windows permission prompt

    private readonly CheckBox _chkViGEm = MakeCheck("ViGEmBus  (required)");
    private readonly CheckBox _chkHidHide = MakeCheck("HidHide  (optional)");
    private readonly Label _lblViGEm = DarkTheme.MakeLabel("", DarkTheme.Bold);
    private readonly Label _lblHidHide = DarkTheme.MakeLabel("", DarkTheme.Bold);
    private readonly Label _lblStatus = DarkTheme.MakeLabel("");
    private readonly ProgressBar _bar = new() { Dock = DockStyle.Fill, Height = 8, Margin = new Padding(3, 4, 3, 8) };
    private readonly Button _btnInstall = DarkTheme.MakeButton("Install", 150);
    private readonly Button _btnOpen = DarkTheme.MakeButton("Open KbmToDs4", 150);
    private readonly CancellationTokenSource _cts = new();
    private bool _busy;

    public SetupForm()
    {
        Text = "KbmToDs4 setup";
        BackColor = DarkTheme.Background;
        ForeColor = DarkTheme.Text;
        Font = DarkTheme.Base;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(18);
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath); } catch { }

        var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 350));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));

        AddWide(grid, DarkTheme.MakeLabel("Welcome to KbmToDs4", DarkTheme.Title));
        AddWide(grid, Note("The app needs a driver to create the virtual controller. Setup downloads the official installer from GitHub and checks it before opening it."));
        grid.Controls.Add(_chkViGEm);
        grid.Controls.Add(_lblViGEm);
        AddWide(grid, Note("Creates the virtual DualShock 4. The app cannot work without it."));
        grid.Controls.Add(_chkHidHide);
        grid.Controls.Add(_lblHidHide);
        AddWide(grid, Note("Hides your physical controllers from games. Only useful if you also have a real controller connected. Usually needs a restart."));
        AddWide(grid, _bar);
        _lblStatus.MaximumSize = new Size(470, 0);
        AddWide(grid, _lblStatus);

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            Margin = new Padding(0, 12, 0, 0),
        };
        buttons.Controls.Add(_btnOpen);
        buttons.Controls.Add(_btnInstall);
        AddWide(grid, buttons);
        Controls.Add(grid);

        _chkHidHide.CheckedChanged += (_, _) => RefreshState();
        _btnInstall.Click += async (_, _) => await InstallSelectedAsync();
        _btnOpen.Click += (_, _) => DialogResult = DialogResult.OK;
        // Also notices a driver installed by hand while this window is open.
        Activated += (_, _) => RefreshState();

        RefreshState();
        SetStatus(DriverSetup.IsViGEmBusReady() ? "Everything required is installed." : "Click Install to continue.", DarkTheme.Muted);
    }

    private void RefreshState()
    {
        if (_busy || IsDisposed) return;
        bool vigem = DriverSetup.IsViGEmBusReady();
        bool hidHide = DriverSetup.IsHidHideInstalled();

        _chkViGEm.Checked = !vigem;
        _chkViGEm.AutoCheck = false; // required: it cannot be unticked
        SetBadge(_lblViGEm, vigem, "Required", DarkTheme.Error);
        if (hidHide) _chkHidHide.Checked = false;
        _chkHidHide.AutoCheck = !hidHide; // not Enabled: disabled text is unreadable on the dark theme
        SetBadge(_lblHidHide, hidHide, "Not installed", DarkTheme.Muted);

        _btnInstall.Enabled = _chkViGEm.Checked || _chkHidHide.Checked;
        _btnOpen.Enabled = vigem;
    }

    private async Task InstallSelectedAsync()
    {
        var wanted = new List<(DriverPackage Package, Func<bool> Ready)>();
        if (_chkViGEm.Checked) wanted.Add((DriverSetup.ViGEmBus, DriverSetup.IsViGEmBusReady));
        if (_chkHidHide.Checked) wanted.Add((DriverSetup.HidHide, DriverSetup.IsHidHideInstalled));

        _busy = true;
        _btnInstall.Enabled = _btnOpen.Enabled = _chkHidHide.AutoCheck = false;
        string message = "Done. You can open the app now.";
        Color color = DarkTheme.Ok;
        try
        {
            foreach (var (package, ready) in wanted)
            {
                SetStatus($"Downloading {package.Name}…", DarkTheme.Text);
                var progress = new Progress<int>(v =>
                {
                    if (IsDisposed) return;
                    _bar.Value = Math.Clamp(v, 0, 100);
                    if (v >= 100) SetStatus($"Follow the {package.Name} installer window. Windows will ask for permission.", DarkTheme.Text);
                });
                int code = await DriverSetup.InstallAsync(package, progress, _cts.Token);

                // The driver can take a moment to start after the installer closes.
                bool ok = ready();
                for (int i = 0; i < 10 && !ok; i++)
                {
                    await Task.Delay(500, _cts.Token);
                    ok = ready();
                }
                if (ok && code is not (3010 or 1641)) continue;

                color = DarkTheme.Warn;
                message = code is 0 or 3010 or 1641
                    ? $"{package.Name} was installed. Restart Windows to finish."
                    : $"{package.Name} was not installed (code {code}). Click Install to try again.";
                break;
            }
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested)
        {
            return; // window closed
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            message = "Permission was denied, so nothing was installed. Click Install to try again.";
            color = DarkTheme.Warn;
        }
        catch (Exception ex)
        {
            message = "Could not install: " + ex.Message + ". Check your connection and try again.";
            color = DarkTheme.Error;
        }
        finally
        {
            _busy = false;
        }
        if (IsDisposed) return;
        _bar.Value = 0;
        SetStatus(message, color);
        RefreshState();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _cts.Cancel();
        base.OnFormClosing(e);
    }

    private void SetStatus(string text, Color color)
    {
        _lblStatus.Text = text;
        _lblStatus.ForeColor = color;
    }

    private static void SetBadge(Label label, bool installed, string missingText, Color missingColor)
    {
        label.Text = installed ? "✔ Installed" : missingText;
        label.ForeColor = installed ? DarkTheme.Ok : missingColor;
    }

    private static void AddWide(TableLayoutPanel grid, Control control)
    {
        grid.Controls.Add(control);
        grid.SetColumnSpan(control, 2);
    }

    private static Label Note(string text)
    {
        var l = DarkTheme.MakeLabel(text, DarkTheme.Base, DarkTheme.Muted);
        l.MaximumSize = new Size(470, 0);
        l.Margin = new Padding(3, 2, 3, 12);
        return l;
    }

    private static CheckBox MakeCheck(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = DarkTheme.Bold,
        ForeColor = DarkTheme.Text,
        FlatStyle = FlatStyle.Flat,
        Margin = new Padding(3, 6, 3, 0),
    };
}
