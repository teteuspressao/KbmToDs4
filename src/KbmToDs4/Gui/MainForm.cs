using KbmToDs4.Aim;
using KbmToDs4.Config;
using KbmToDs4.Core;
using KbmToDs4.Engine;
using KbmToDs4.Mapping;

namespace KbmToDs4.Gui;

public sealed class MainForm : Form
{
    private enum CaptureTarget { None, Mapping, ToggleKey, EmergencyKey }

    private readonly ControllerEngine _engine;
    private readonly ConfigManager _config = new();
    private readonly HidHideManager _hidHide;
    private CheckBox _chkHidHide = null!;
    private Profile _profile;
    private MappingValidator _validator;

    private readonly Dictionary<Ds4Control, Button> _bindButtons = new();
    private readonly Dictionary<Ds4Control, Label> _rowLabels = new();
    private readonly List<Action> _settingRefreshers = new();

    private readonly System.Windows.Forms.Timer _uiTimer = new() { Interval = 33 };
    private readonly System.Windows.Forms.Timer _captureTimer = new() { Interval = 10_000 };
    private readonly System.Windows.Forms.Timer _flashTimer = new() { Interval = 1600 };

    private Label _lblStatus = null!;
    private Label _lblToggle = null!;
    private Label _lblEmergency = null!;
    private Label _lblPad = null!;
    private Label _lblMsg = null!;
    private Button _btnActivate = null!;
    private Button _btnToggleKey = null!;
    private Button _btnEmergencyKey = null!;
    private DiagnosticsView _diag = null!;

    private CaptureTarget _captureTarget = CaptureTarget.None;
    private Ds4Control _captureControl;
    private Ds4Control _flashControl;
    private bool _suppressEvents;

    public MainForm()
    {
        _profile = _config.LoadLastOrDefault();
        var warnings = new List<string>();
        _validator = MappingValidator.FromDictionary(_profile.Mapping, IsReservedKey, warnings);
        _engine = new ControllerEngine();
        _hidHide = new HidHideManager(_config.ProfilesDir);

        BuildUi();
        ApplyAll();
        UpdateStatus(false);

        _engine.ActiveChanged += active => RunOnUi(() => UpdateStatus(active));
        _engine.Hook.CaptureCancelled += () => RunOnUi(() =>
        {
            EndCapture();
            ShowMessage("Capture cancelled.", DarkTheme.Muted);
        });

        try
        {
            _engine.Start();
        }
        catch (Exception ex)
        {
            ShowMessage(ex.Message, DarkTheme.Error);
        }

        _lblPad.Text = _engine.Pad.Description;
        _lblPad.ForeColor = _engine.Pad.IsConnected ? DarkTheme.Ok : DarkTheme.Error;

        if (warnings.Count > 0)
            ShowMessage("Profile loaded with warnings: " + string.Join(" | ", warnings), DarkTheme.Warn);

        _hidHide.RecoverFromCrash();
        Shown += (_, _) => ApplyHidHide(); // só depois do handle existir (o resultado volta via BeginInvoke)

        _uiTimer.Tick += (_, _) => _diag.UpdateSnapshot(_engine.GetSnapshot());
        _uiTimer.Start();
        _captureTimer.Tick += (_, _) =>
        {
            EndCapture();
            ShowMessage("Capture timed out (10 s).", DarkTheme.Muted);
        };
        _flashTimer.Tick += (_, _) =>
        {
            _flashTimer.Stop();
            if (_flashControl != Ds4Control.None && _bindButtons.TryGetValue(_flashControl, out var b))
                b.BackColor = DarkTheme.SurfaceAlt;
            _flashControl = Ds4Control.None;
        };
    }

    private bool IsReservedKey(int vk) => vk == (_profile?.ToggleVk ?? KeyboardLayout.ApostropheVk) || vk == (_profile?.EmergencyVk ?? 0x13);

    // ================================================================== construção da UI

    private void BuildUi()
    {
        Text = "KBM → DualShock 4 (ViGEm)";
        BackColor = DarkTheme.Background;
        ForeColor = DarkTheme.Text;
        Font = DarkTheme.Base;
        ClientSize = new Size(1200, 800);
        MinimumSize = new Size(1000, 680);
        StartPosition = FormStartPosition.CenterScreen;
        Padding = new Padding(8);
        try
        {
            Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath);
        }
        catch
        {
            // mantém o ícone padrão
        }

        // ---- cabeçalho
        var header = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 56,
            BackColor = DarkTheme.Surface,
            Padding = new Padding(8, 8, 8, 4),
            WrapContents = false,
        };
        _lblStatus = DarkTheme.MakeLabel("● INACTIVE", DarkTheme.Title, DarkTheme.Muted);
        _lblStatus.Margin = new Padding(3, 3, 16, 3);
        _btnActivate = DarkTheme.MakeButton("Enable Controller Mode", 170);
        _btnActivate.Click += (_, _) => _engine.SetActive(!_engine.IsActive);
        _lblToggle = DarkTheme.MakeLabel("Toggle: '");
        _btnToggleKey = DarkTheme.MakeButton("Change", 80);
        _btnToggleKey.Click += (_, _) => BeginCapture(CaptureTarget.ToggleKey, Ds4Control.None);
        _lblEmergency = DarkTheme.MakeLabel("Emergency: Pause");
        _btnEmergencyKey = DarkTheme.MakeButton("Change", 80);
        _btnEmergencyKey.Click += (_, _) => BeginCapture(CaptureTarget.EmergencyKey, Ds4Control.None);
        _lblPad = DarkTheme.MakeLabel("", DarkTheme.Small, DarkTheme.Muted);
        _lblPad.Margin = new Padding(16, 10, 3, 3);
        header.Controls.AddRange(new Control[]
        {
            _lblStatus, _btnActivate, _lblToggle, _btnToggleKey, _lblEmergency, _btnEmergencyKey, _lblPad,
        });

        _lblMsg = new Label
        {
            Dock = DockStyle.Top,
            Height = 28,
            Padding = new Padding(8, 6, 8, 0),
            ForeColor = DarkTheme.Muted,
            BackColor = DarkTheme.Background,
            Text = "Press the toggle key inside the game to enter Controller Mode. Pause = emergency.",
            AutoEllipsis = true,
        };

        // ---- corpo: mapeamento | ajustes + perfis + diagnóstico
        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = DarkTheme.Background,
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        body.Controls.Add(BuildMappingPanel(), 0, 0);
        body.Controls.Add(BuildRightPanel(), 1, 0);

        Controls.Add(body);
        Controls.Add(_lblMsg);
        Controls.Add(header);
    }

    private Control BuildMappingPanel()
    {
        var group = DarkTheme.MakeGroup("1:1 mapping matrix  (each input ↔ exactly one control)");
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = DarkTheme.Surface };

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 3,
            BackColor = DarkTheme.Surface,
            Padding = new Padding(0, 0, 12, 0),
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 175));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78));

        foreach (var (groupName, controls) in Ds4ControlInfo.Groups)
        {
            var title = DarkTheme.MakeLabel(groupName.ToUpperInvariant(), DarkTheme.Bold, DarkTheme.Accent);
            title.Margin = new Padding(3, 12, 3, 2);
            grid.Controls.Add(title);
            grid.SetColumnSpan(title, 3);

            foreach (var control in controls)
            {
                var c = control;
                var name = DarkTheme.MakeLabel(Ds4ControlInfo.DisplayName(c), DarkTheme.Base, DarkTheme.Text);
                var bind = DarkTheme.MakeButton("");
                bind.AutoSize = false;
                bind.Dock = DockStyle.Fill;
                bind.TextAlign = ContentAlignment.MiddleLeft;
                bind.Click += (_, _) => OnBindClick(c);
                var clear = DarkTheme.MakeButton("Clear", 72);
                clear.Click += (_, _) => OnClearClick(c);

                grid.Controls.Add(name);
                grid.Controls.Add(bind);
                grid.Controls.Add(clear);
                _bindButtons[c] = bind;
                _rowLabels[c] = name;
            }
        }

        var hint = DarkTheme.MakeLabel(
            "Free keys by default: R, 2, X, Z, C, G, V. To use one, clear a slot and click it.",
            DarkTheme.Small, DarkTheme.Muted);
        hint.Margin = new Padding(3, 12, 3, 6);
        grid.Controls.Add(hint);
        grid.SetColumnSpan(hint, 3);

        scroll.Controls.Add(grid);
        group.Controls.Add(scroll);
        return group;
    }

    private Control BuildRightPanel()
    {
        var col = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = DarkTheme.Background,
        };
        col.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        col.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        col.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        col.Controls.Add(BuildAimPanel(), 0, 0);
        col.Controls.Add(BuildProfilePanel(), 0, 1);

        var diagGroup = DarkTheme.MakeGroup("Live diagnostics");
        _diag = new DiagnosticsView { Dock = DockStyle.Fill };
        diagGroup.Controls.Add(_diag);
        col.Controls.Add(diagGroup, 0, 2);
        return col;
    }

    private Control BuildAimPanel()
    {
        var group = DarkTheme.MakeGroup("Aim: Mouse → Right Stick");
        group.AutoSize = true;
        group.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        group.Dock = DockStyle.Top;

        var t = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 3,
            BackColor = DarkTheme.Surface,
        };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 165));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));

        AddSlider(t, "Sensitivity X", 10, 1000, p => (int)Math.Round(p.SensX * 100), (p, v) => p.SensX = v / 100.0, v => $"{v / 100.0:0.00}x");
        AddSlider(t, "Sensitivity Y", 10, 1000, p => (int)Math.Round(p.SensY * 100), (p, v) => p.SensY = v / 100.0, v => $"{v / 100.0:0.00}x");
        AddSlider(t, "Anti-Deadzone", 0, 100, p => (int)Math.Round(p.AntiDeadzone * 100), (p, v) => p.AntiDeadzone = v / 100.0, v => $"{v}%");
        AddSlider(t, "Smoothing", 0, 95, p => (int)Math.Round(p.Smoothing * 100), (p, v) => p.Smoothing = v / 100.0, v => $"{v}%");
        AddSlider(t, "Exponent (exp. curve)", 10, 40, p => (int)Math.Round(p.CurveExponent * 10), (p, v) => p.CurveExponent = v / 10.0, v => $"{v / 10.0:0.0}");
        AddSlider(t, "Speed for 100%", 5, 100, p => (int)Math.Round(p.FullScaleSpeed / 100), (p, v) => p.FullScaleSpeed = v * 100.0, v => $"{v * 100} c/s");
        AddSlider(t, "Precision window", 1, 50, p => p.DirectionWindowMs, (p, v) => p.DirectionWindowMs = v, v => $"{v} ms");
        AddSlider(t, "Return to center", 5, 100, p => p.StopTimeoutMs, (p, v) => p.StopTimeoutMs = v, v => $"{v} ms");
        AddSlider(t, "Poll rate (loop)", 60, 1000, p => p.PollHz, (p, v) => p.PollHz = v, v => $"{v} Hz");

        // curva
        var curveLabel = DarkTheme.MakeLabel("Response curve");
        var curve = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            FlatStyle = FlatStyle.Flat,
            BackColor = DarkTheme.SurfaceAlt,
            ForeColor = DarkTheme.Text,
            Dock = DockStyle.Fill,
        };
        curve.Items.AddRange(new object[] { "Linear", "Exponential", "S-Curve" });
        curve.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressEvents || curve.SelectedIndex < 0) return;
            _profile.Curve = (ResponseCurve)curve.SelectedIndex;
            PushSettings();
        };
        _settingRefreshers.Add(() => curve.SelectedIndex = (int)_profile.Curve);
        t.Controls.Add(curveLabel);
        t.Controls.Add(curve);
        t.SetColumnSpan(curve, 2);

        // opções
        var opts = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, BackColor = DarkTheme.Surface };
        opts.Controls.Add(MakeCheck("Invert Y", p => p.InvertY, (p, v) => p.InvertY = v));
        opts.Controls.Add(MakeCheck("Lock cursor", p => p.LockCursor, (p, v) => p.LockCursor = v));
        opts.Controls.Add(MakeCheck("Hide cursor", p => p.HideCursor, (p, v) => p.HideCursor = v));
        opts.Controls.Add(MakeCheck("Normalize WASD diagonal", p => p.NormalizeDiagonal, (p, v) => p.NormalizeDiagonal = v));
        t.Controls.Add(opts);
        t.SetColumnSpan(opts, 3);

        group.Controls.Add(t);
        return group;
    }

    private void AddSlider(TableLayoutPanel t, string label, int min, int max,
        Func<Profile, int> get, Action<Profile, int> set, Func<int, string> format)
    {
        var name = DarkTheme.MakeLabel(label);
        var value = DarkTheme.MakeLabel("", DarkTheme.Bold, DarkTheme.Accent);
        var bar = new TrackBar
        {
            Minimum = min,
            Maximum = max,
            TickStyle = TickStyle.None,
            AutoSize = false,
            Height = 28,
            Dock = DockStyle.Fill,
            BackColor = DarkTheme.Surface,
            SmallChange = 1,
            LargeChange = Math.Max(1, (max - min) / 20),
        };
        bar.ValueChanged += (_, _) =>
        {
            value.Text = format(bar.Value);
            if (_suppressEvents) return;
            set(_profile, bar.Value);
            PushSettings();
        };
        _settingRefreshers.Add(() =>
        {
            bar.Value = Math.Clamp(get(_profile), min, max);
            value.Text = format(bar.Value);
        });
        t.Controls.Add(name);
        t.Controls.Add(bar);
        t.Controls.Add(value);
    }

    private CheckBox MakeCheck(string text, Func<Profile, bool> get, Action<Profile, bool> set)
    {
        var cb = new CheckBox
        {
            Text = text,
            AutoSize = true,
            ForeColor = DarkTheme.Text,
            BackColor = DarkTheme.Surface,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(3, 6, 12, 3),
        };
        cb.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            set(_profile, cb.Checked);
            PushSettings();
        };
        _settingRefreshers.Add(() => cb.Checked = get(_profile));
        return cb;
    }

    private Control BuildProfilePanel()
    {
        var group = DarkTheme.MakeGroup("Profiles (JSON)");
        group.AutoSize = true;
        group.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        group.Dock = DockStyle.Top;

        var flow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = DarkTheme.Surface };
        var save = DarkTheme.MakeButton("Save…", 100);
        var load = DarkTheme.MakeButton("Load…", 100);
        var reset = DarkTheme.MakeButton("Reset to 1:1 default", 150);
        var restore = DarkTheme.MakeButton("Release cursor (emergency)", 200);
        restore.ForeColor = DarkTheme.Warn;

        save.Click += (_, _) => SaveProfile();
        load.Click += (_, _) => LoadProfile();
        reset.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "Restore mapping and settings to the 1:1 default?", "Reset",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _engine.SetActive(false);
            _profile = Profile.CreateDefault();
            _validator = MappingValidator.CreateDefault(IsReservedKey);
            ApplyAll();
            ApplyHidHide();
            ShowMessage("1:1 default restored.", DarkTheme.Ok);
        };
        restore.Click += (_, _) =>
        {
            _engine.SetActive(false);
            CursorLock.ForceRestore();
            ShowMessage("Cursor released and Controller Mode turned off.", DarkTheme.Ok);
        };

        _chkHidHide = new CheckBox
        {
            Text = "Hide physical controllers (HidHide)",
            AutoSize = true,
            ForeColor = DarkTheme.Text,
            BackColor = DarkTheme.Surface,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(3, 9, 12, 3),
            Enabled = _hidHide.Available,
        };
        _chkHidHide.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            _profile.HideRealControllers = _chkHidHide.Checked;
            ApplyHidHide();
        };
        _settingRefreshers.Add(() => _chkHidHide.Checked = _profile.HideRealControllers && _hidHide.Available);

        flow.WrapContents = false;
        flow.Controls.AddRange(new Control[] { save, load, reset, restore });

        // Linha própria para o HidHide (não depende de quebra de linha do FlowLayoutPanel).
        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = DarkTheme.Surface,
        };
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        stack.Controls.Add(flow, 0, 0);
        stack.Controls.Add(_chkHidHide, 0, 1);
        if (!_hidHide.Available) _chkHidHide.Text += "  — HidHide not installed";

        group.Controls.Add(stack);
        return group;
    }

    // ================================================================== mapeamento

    private void OnBindClick(Ds4Control c)
    {
        if (_engine.IsActive)
        {
            ShowMessage("Turn off Controller Mode to edit the mapping.", DarkTheme.Warn);
            return;
        }
        if (_captureTarget != CaptureTarget.None) return;

        if (_validator.TryGet(c, out var current))
        {
            ShowMessage($"{Ds4ControlInfo.DisplayName(c)} is already taken by {current.DisplayName}. Click Clear before reassigning it.", DarkTheme.Warn);
            Flash(c);
            return;
        }

        if (c == Ds4Control.RightStickMouse)
        {
            ApplyBind(c, PhysicalInput.MouseMove);
            return;
        }

        BeginCapture(CaptureTarget.Mapping, c);
    }

    private void OnClearClick(Ds4Control c)
    {
        if (_engine.IsActive)
        {
            ShowMessage("Turn off Controller Mode to edit the mapping.", DarkTheme.Warn);
            return;
        }
        if (_validator.Clear(c))
        {
            RefreshMapping();
            ShowMessage($"{Ds4ControlInfo.DisplayName(c)} cleared.", DarkTheme.Muted);
        }
    }

    private void ApplyBind(Ds4Control c, PhysicalInput p)
    {
        var result = _validator.TryBind(c, p);
        if (result.Ok)
        {
            RefreshMapping();
            ShowMessage("✔ " + result.Message, DarkTheme.Ok);
            return;
        }
        ShowMessage("✖ " + result.Message, DarkTheme.Error);
        if (result.Conflict != Ds4Control.None) Flash(result.Conflict);
    }

    private void RefreshMapping()
    {
        foreach (var (c, button) in _bindButtons)
        {
            if (_validator.TryGet(c, out var p))
            {
                button.Text = p.DisplayName;
                button.ForeColor = DarkTheme.Text;
            }
            else
            {
                button.Text = "— empty — click to assign";
                button.ForeColor = DarkTheme.Muted;
            }
        }
        _profile.Mapping = _validator.ToDictionary();
        _engine.SetMapping(_validator.BuildTable());
    }

    private void Flash(Ds4Control c)
    {
        if (!_bindButtons.TryGetValue(c, out var b)) return;
        if (_flashControl != Ds4Control.None && _bindButtons.TryGetValue(_flashControl, out var prev))
            prev.BackColor = DarkTheme.SurfaceAlt;
        _flashControl = c;
        b.BackColor = Color.FromArgb(110, 40, 40);
        _flashTimer.Stop();
        _flashTimer.Start();
    }

    // ================================================================== captura de entrada

    private void BeginCapture(CaptureTarget target, Ds4Control control)
    {
        if (_engine.IsActive)
        {
            ShowMessage("Turn off Controller Mode before capturing an input.", DarkTheme.Warn);
            return;
        }
        if (_captureTarget != CaptureTarget.None) return;

        _captureTarget = target;
        _captureControl = control;
        bool keysOnly = target != CaptureTarget.Mapping;

        // Executa na thread do hook: apenas filtra e agenda o resultado na GUI.
        _engine.Hook.Capture = p =>
        {
            if (p.Kind == PhysicalKind.MouseMove) return false;
            if (keysOnly && p.Kind != PhysicalKind.Key) return false;
            RunOnUi(() => OnCaptured(target, control, p));
            return true;
        };

        if (target == CaptureTarget.Mapping && _bindButtons.TryGetValue(control, out var b))
        {
            b.Text = "⌨ / 🖱  waiting for input…";
            b.ForeColor = DarkTheme.Accent;
        }
        ShowMessage(keysOnly
            ? "Press the new key… (Pause cancels)"
            : "Press a key, mouse button or scroll… (Pause cancels)", DarkTheme.Accent);
        _captureTimer.Stop();
        _captureTimer.Start();
    }

    private void EndCapture()
    {
        _engine.Hook.Capture = null;
        _captureTimer.Stop();
        _captureTarget = CaptureTarget.None;
        _captureControl = Ds4Control.None;
        RefreshMapping();
    }

    private void OnCaptured(CaptureTarget target, Ds4Control control, PhysicalInput p)
    {
        if (_captureTarget != target) return;
        EndCapture();

        switch (target)
        {
            case CaptureTarget.Mapping:
                ApplyBind(control, p);
                break;

            case CaptureTarget.ToggleKey:
            case CaptureTarget.EmergencyKey:
                bool isToggle = target == CaptureTarget.ToggleKey;
                if (_validator.IsBound(p, out var bound))
                {
                    ShowMessage($"✖ {p.DisplayName} already drives {Ds4ControlInfo.DisplayName(bound)}. Clear that slot before using it as a shortcut.", DarkTheme.Error);
                    Flash(bound);
                    return;
                }
                int other = isToggle ? _profile.EmergencyVk : _profile.ToggleVk;
                if (p.Code == other)
                {
                    ShowMessage("✖ Toggle and emergency must be different keys.", DarkTheme.Error);
                    return;
                }
                if (isToggle) _profile.ToggleVk = p.Code;
                else _profile.EmergencyVk = p.Code;
                ApplyAll();
                ShowMessage($"✔ {(isToggle ? "Toggle" : "Emergency")}: {p.DisplayName}", DarkTheme.Ok);
                break;
        }
    }

    // ================================================================== perfis / estado

    private void ApplyAll()
    {
        _suppressEvents = true;
        try
        {
            foreach (var refresh in _settingRefreshers) refresh();
        }
        finally
        {
            _suppressEvents = false;
        }
        _validator.IsReservedKey = IsReservedKey;
        _lblToggle.Text = "Toggle: " + PhysicalInput.KeyDisplayName(_profile.ToggleVk);
        _lblEmergency.Text = "Emergency: " + PhysicalInput.KeyDisplayName(_profile.EmergencyVk);
        _engine.ApplyProfile(_profile);
        RefreshMapping();
    }

    private void PushSettings() => _engine.ApplyProfile(_profile);

    /// <summary>Liga/desliga o HidHide conforme o perfil, fora da thread da GUI.</summary>
    private void ApplyHidHide()
    {
        if (!_hidHide.Available)
        {
            if (_profile.HideRealControllers)
                ShowMessage("HidHide not found: install HidHide to hide physical controllers.", DarkTheme.Warn);
            return;
        }

        bool want = _profile.HideRealControllers;
        if (want == _hidHide.Enabled) return;
        _chkHidHide.Enabled = false;
        Task.Run(() =>
        {
            string msg;
            try
            {
                msg = want ? _hidHide.Enable() : _hidHide.Disable();
            }
            catch (Exception ex)
            {
                msg = "HidHide: error (" + ex.Message + "). Run the app as administrator if this persists.";
            }
            RunOnUi(() =>
            {
                _chkHidHide.Enabled = true;
                ShowMessage(msg, msg.Contains("error") ? DarkTheme.Error : DarkTheme.Ok);
            });
        });
    }

    private void SaveProfile()
    {
        using var dlg = new SaveFileDialog
        {
            InitialDirectory = _config.ProfilesDir,
            Filter = "JSON profile (*.json)|*.json",
            FileName = "profile.json",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            _profile.Name = Path.GetFileNameWithoutExtension(dlg.FileName);
            _profile.Mapping = _validator.ToDictionary();
            _config.Save(dlg.FileName, _profile);
            ShowMessage("✔ Profile saved: " + dlg.FileName, DarkTheme.Ok);
        }
        catch (Exception ex)
        {
            ShowMessage("✖ Error while saving: " + ex.Message, DarkTheme.Error);
        }
    }

    private void LoadProfile()
    {
        using var dlg = new OpenFileDialog
        {
            InitialDirectory = _config.ProfilesDir,
            Filter = "JSON profile (*.json)|*.json",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var loaded = _config.Load(dlg.FileName);
            _engine.SetActive(false);
            _profile = loaded;
            var warnings = new List<string>();
            _validator = MappingValidator.FromDictionary(_profile.Mapping, IsReservedKey, warnings);
            ApplyAll();
            ApplyHidHide();
            ShowMessage(warnings.Count == 0
                ? "✔ Profile loaded: " + _profile.Name
                : "Profile loaded with warnings: " + string.Join(" | ", warnings),
                warnings.Count == 0 ? DarkTheme.Ok : DarkTheme.Warn);
        }
        catch (Exception ex)
        {
            ShowMessage("✖ Invalid profile: " + ex.Message, DarkTheme.Error);
        }
    }

    private void UpdateStatus(bool active)
    {
        _lblStatus.Text = active ? "● ACTIVE" : "● INACTIVE";
        _lblStatus.ForeColor = active ? DarkTheme.Ok : DarkTheme.Muted;
        _btnActivate.Text = active ? "Disable (Desktop)" : "Enable Controller Mode";
        Text = active ? "● ACTIVE — KBM → DualShock 4" : "KBM → DualShock 4 (ViGEm)";
    }

    private void ShowMessage(string text, Color color)
    {
        _lblMsg.Text = text;
        _lblMsg.ForeColor = color;
    }

    private void RunOnUi(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke(action);
        }
        catch (InvalidOperationException)
        {
            // janela fechando
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _uiTimer.Stop();
        try
        {
            _profile.Mapping = _validator.ToDictionary();
            _config.SaveLast(_profile);
        }
        catch
        {
            // não impede o fechamento
        }
        _engine.Dispose();
        try
        {
            if (_hidHide.Enabled) _hidHide.Disable(); // devolve os controles físicos ao sistema
        }
        catch
        {
            // não impede o fechamento
        }
        base.OnFormClosing(e);
    }
}
