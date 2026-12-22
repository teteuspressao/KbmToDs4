using KbmToDs4.Aim;
using KbmToDs4.Config;
using KbmToDs4.Core;
using KbmToDs4.Mapping;
using KbmToDs4.Engine;

namespace KbmToDs4.Gui;

// Window layout: top bar, page tabs, the pages (Controller, Aim, Perfis, Settings) and the status line.
public sealed partial class MainForm
{
    private readonly List<(PillButton Tab, Control Page)> _pages = new();

    private Label _lblStatus = null!, _lblToggle = null!, _lblEmergency = null!, _lblPad = null!, _lblMsg = null!;
    private Label _lblEditName = null!, _lblEditBind = null!;
    private Label _lblActiveProfile = null!, _lblDefaultSummary = null!;
    private ListBox _lstProfiles = null!;
    private List<ProfileEntry> _profileEntries = new();
    private PillButton _btnActivate = null!, _btnAssign = null!, _btnClear = null!;
    private ControllerView _view = null!;
    private AimPreview _preview = null!;
    private SwitchBox _chkHidHide = null!;

    private void BuildUi()
    {
        SuspendLayout();
        DarkTheme.UseDarkFrame(this);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "KBM → DualShock 4 v2 (3D + Precision)";
        BackColor = DarkTheme.Background;
        ForeColor = DarkTheme.Text;
        Font = DarkTheme.Base;
        ClientSize = new Size(1240, 800);
        MinimumSize = new Size(1000, 680);
        StartPosition = FormStartPosition.CenterScreen;
        try
        {
            Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath);
        }
        catch
        {
            // mantém o ícone padrão
        }

        var host = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.Background, Padding = new Padding(12, 6, 12, 6) };
        var bar = BuildTopBar(host);

        var footer = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 34, ColumnCount = 2, RowCount = 1, BackColor = DarkTheme.Surface };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _lblMsg = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(8, 0, 0, 0),
            ForeColor = DarkTheme.Muted,
            Text = "Click any button on the controller to set it up.",
            AutoEllipsis = true,
        };
        _lblPad = DarkTheme.MakeLabel("", DarkTheme.Small, DarkTheme.Muted);
        _lblPad.Margin = new Padding(8, 9, 12, 0);
        footer.Controls.Add(_lblMsg, 0, 0);
        footer.Controls.Add(_lblPad, 1, 0);

        Controls.Add(host);
        Controls.Add(footer);
        Controls.Add(bar);
        ShowPage(0);
        ResumeLayout(true);

        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        MinimumSize = new Size(Math.Min(MinimumSize.Width, area.Width), Math.Min(MinimumSize.Height, area.Height));
        Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
    }

    private Control BuildTopBar(Panel host)
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 60,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = DarkTheme.Surface,
            Padding = new Padding(12, 10, 12, 6),
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var brand = DarkTheme.MakeLabel("KbmToDs4", DarkTheme.Title);
        brand.Margin = new Padding(3, 3, 24, 3);
        var tabs = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty, BackColor = DarkTheme.Surface };
        foreach (var (name, page) in new[]
                 {
                     ("Controller", BuildControllerPage()),
                     ("Aim", BuildAimPage()),
                     ("Perfis", BuildProfilesPage()),
                     ("Settings", BuildSettingsPage()),
                 })
        {
            int index = _pages.Count;
            var tab = new PillButton(name, 104, 36) { Fill = DarkTheme.Surface };
            tab.Click += (_, _) =>
            {
                if (name == "Perfis") RefreshProfilesPage();
                ShowPage(index);
            };
            tabs.Controls.Add(tab);
            page.Dock = DockStyle.Fill;
            host.Controls.Add(page);
            _pages.Add((tab, page));
        }

        _lblStatus = DarkTheme.MakeLabel("● INACTIVE", DarkTheme.Bold, DarkTheme.Muted);
        _lblStatus.Margin = new Padding(3, 11, 12, 3);
        _btnActivate = new PillButton("Enable Controller Mode", 200, 38) { Fill = DarkTheme.Accent, ForeColor = Color.White };
        _btnActivate.Click += (_, _) => _engine.SetActive(!_engine.IsActive);

        bar.Controls.Add(brand, 0, 0);
        bar.Controls.Add(tabs, 1, 0);
        bar.Controls.Add(_lblStatus, 2, 0);
        bar.Controls.Add(_btnActivate, 3, 0);
        return bar;
    }

    private void ShowPage(int index)
    {
        if (_captureTarget != CaptureTarget.None) return;
        for (int i = 0; i < _pages.Count; i++)
        {
            _pages[i].Tab.Checked = i == index;
            _pages[i].Page.Visible = i == index;
        }
    }

    // ------------------------------------------------------------------ Controller (3D)

    private Control BuildControllerPage()
    {
        var page = new Panel { BackColor = DarkTheme.Background };
        _view = new ControllerView { Dock = DockStyle.Fill };
        _view.ControlClicked += OnControlClick;
        _view.AssignRequested += AssignSelected;
        _view.ClearRequested += c => { Select(c); OnClearClick(c); };

        var editor = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 62,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = DarkTheme.Surface,
            Padding = new Padding(12, 11, 12, 8),
        };
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        editor.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _lblEditName = DarkTheme.MakeLabel("", DarkTheme.Title);
        _lblEditName.Margin = new Padding(3, 4, 16, 3);
        _lblEditBind = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = DarkTheme.Muted, AutoEllipsis = true };
        _btnAssign = new PillButton("Change", 150, 38) { Fill = DarkTheme.Accent, ForeColor = Color.White };
        _btnAssign.Click += (_, _) => AssignSelected();
        _btnClear = new PillButton("Clear", 90, 38);
        _btnClear.Click += (_, _) => OnClearClick(_view.Selected);
        editor.Controls.Add(_lblEditName, 0, 0);
        editor.Controls.Add(_lblEditBind, 1, 0);
        editor.Controls.Add(_btnAssign, 2, 0);
        editor.Controls.Add(_btnClear, 3, 0);

        page.Controls.Add(_view);
        page.Controls.Add(editor);
        return page;
    }

    private void RefreshEditor()
    {
        var c = _view.Selected;
        bool any = c != Ds4Control.None;
        _btnAssign.Visible = _btnClear.Visible = any;
        if (!any)
        {
            _lblEditName.Text = "Pick a button";
            _lblEditBind.Text = "Click it on the controller or in the list. Drag the controller to turn it.";
            return;
        }
        bool bound = _validator.TryGet(c, out var p);
        bool aim = c == Ds4Control.RightStickMouse;
        _lblEditName.Text = ControllerView.Title(c);
        _lblEditBind.Text = _view.Capturing == c ? "Press a key, mouse button or scroll… (Pause cancels)"
            : bound ? "Set to " + p.DisplayName : "Not set";
        _lblEditBind.ForeColor = _view.Capturing == c ? DarkTheme.Warn : DarkTheme.Muted;
        _btnAssign.Text = aim && bound ? "Aim settings" : aim ? "Use mouse" : bound ? "Change" : "Assign";
        _btnClear.Enabled = bound;
    }

    // ------------------------------------------------------------------ Aim (v2 precision engine)

    private Control BuildAimPage()
    {
        var page = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, BackColor = DarkTheme.Background };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var card = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = DarkTheme.Surface, Padding = new Padding(18, 12, 18, 12), Margin = new Padding(0, 4, 6, 4) };
        var t = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, BackColor = DarkTheme.Surface };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));

        void Section(string text)
        {
            var l = DarkTheme.MakeLabel(text, DarkTheme.Title);
            l.Margin = new Padding(3, 10, 3, 6);
            t.Controls.Add(l);
            t.SetColumnSpan(l, 4);
        }

        Section("Sensitivity");
        AddSlider(t, "Sensitivity X", "x", 0, 2000, 100, p => (int)Math.Round(p.SensX * 100), (p, v) => p.SensX = v / 100.0);
        AddSlider(t, "Sensitivity Y", "x", 0, 2000, 100, p => (int)Math.Round(p.SensY * 100), (p, v) => p.SensY = v / 100.0);
        AddSlider(t, "Speed for 100%", "c/s", 200, 50000, 1, p => (int)Math.Round(p.FullScaleSpeed), (p, v) => p.FullScaleSpeed = v);
        AddSlider(t, "Anti-Deadzone", "%", 0, 100, 1, p => (int)Math.Round(p.AntiDeadzone * 100), (p, v) => p.AntiDeadzone = v / 100.0);

        Section("Response");
        t.Controls.Add(DarkTheme.MakeLabel("Response curve"));
        var curves = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, BackColor = DarkTheme.Surface };
        var names = new[] { "Linear", "Exponential", "S-Curve" };
        var options = new PillButton[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            int index = i;
            options[i] = new PillButton(names[i], 108, 32);
            options[i].Click += (_, _) =>
            {
                _profile.Curve = (ResponseCurve)index;
                for (int k = 0; k < options.Length; k++) options[k].Checked = k == index;
                PushSettings();
            };
            curves.Controls.Add(options[i]);
        }
        _settingRefreshers.Add(() => { for (int k = 0; k < options.Length; k++) options[k].Checked = k == (int)_profile.Curve; });
        t.Controls.Add(curves);
        t.SetColumnSpan(curves, 3);
        AddSlider(t, "Exponent (<1 cancels game curve)", "", 1, 100, 10, p => (int)Math.Round(p.CurveExponent * 10), (p, v) => p.CurveExponent = v / 10.0);

        Section("Timing");
        AddSlider(t, "Smoothing", "%", 0, 98, 1, p => (int)Math.Round(p.Smoothing * 100), (p, v) => p.Smoothing = v / 100.0);
        AddSlider(t, "Window (≈1000/game FPS)", "ms", 0, 100, 1, p => p.DirectionWindowMs, (p, v) => p.DirectionWindowMs = v);
        AddSlider(t, "Overflow carry", "ms", 0, 500, 1, p => p.OverflowCarryMs, (p, v) => p.OverflowCarryMs = v);
        AddSlider(t, "Poll rate (loop)", "Hz", 60, 1000, 1, p => p.PollHz, (p, v) => p.PollHz = v);

        var opts = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 12, 0, 0), BackColor = DarkTheme.Surface };
        opts.Controls.Add(MakeSwitch("Sub-step precision", p => p.SubLsbPrecision, (p, v) => p.SubLsbPrecision = v));
        opts.Controls.Add(MakeSwitch("Invert Y", p => p.InvertY, (p, v) => p.InvertY = v));
        opts.Controls.Add(MakeSwitch("Lock cursor", p => p.LockCursor, (p, v) => p.LockCursor = v));
        opts.Controls.Add(MakeSwitch("Hide cursor", p => p.HideCursor, (p, v) => p.HideCursor = v));
        opts.Controls.Add(MakeSwitch("Normalize WASD diagonal", p => p.NormalizeDiagonal, (p, v) => p.NormalizeDiagonal = v));
        t.Controls.Add(opts);
        t.SetColumnSpan(opts, 4);

        DarkTheme.UseDarkFrame(card);
        card.Controls.Add(t);
        _preview = new AimPreview { Dock = DockStyle.Fill, Margin = new Padding(6, 4, 0, 4) };
        page.Controls.Add(card, 0, 0);
        page.Controls.Add(_preview, 1, 0);
        return page;
    }

    /// <summary>
    /// A slider plus a box to type the exact value. Values are integers; the box shows value / divisor.
    /// Wide ranges use a logarithmic slider so small values stay easy to pick.
    /// </summary>
    private void AddSlider(TableLayoutPanel t, string label, string unit, int min, int max, int divisor,
        Func<Profile, int> get, Action<Profile, int> set)
    {
        const int LogSteps = 1000;
        bool log = max - min >= 10000;
        double range = Math.Log(1.0 + (max - min));
        int ToBar(int v) => log ? (int)Math.Round(LogSteps * Math.Log(1.0 + Math.Max(0, v - min)) / range) : v;
        int FromBar(int b) => log ? Math.Clamp(min + (int)Math.Round(Math.Exp(range * b / LogSteps) - 1.0), min, max) : b;

        var bar = new FlatSlider(log ? 0 : min, log ? LogSteps : max) { Dock = DockStyle.Fill, AccessibleName = label };
        var box = new NumberBox(min, max, divisor) { Dock = DockStyle.Fill, AccessibleName = label };

        bool syncing = false;
        void Show(int v, object? source)
        {
            syncing = true;
            if (source != bar) bar.Value = ToBar(v);
            if (source != box) box.Value = v;
            syncing = false;
        }
        void Changed(int v, object source)
        {
            if (syncing) return;
            Show(v, source);
            if (_suppressEvents) return;
            set(_profile, v);
            PushSettings();
        }
        bar.ValueChanged += (_, _) => Changed(FromBar(bar.Value), bar);
        box.ValueChanged += (_, _) => Changed(box.Value, box);
        _settingRefreshers.Add(() => Show(Math.Clamp(get(_profile), min, max), null));

        t.Controls.Add(DarkTheme.MakeLabel(label));
        t.Controls.Add(bar);
        t.Controls.Add(box);
        t.Controls.Add(DarkTheme.MakeLabel(unit, DarkTheme.Base, DarkTheme.Muted));
    }

    private SwitchBox MakeSwitch(string text, Func<Profile, bool> get, Action<Profile, bool> set)
    {
        var cb = new SwitchBox(text);
        cb.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            set(_profile, cb.Checked);
            PushSettings();
        };
        _settingRefreshers.Add(() => cb.Checked = get(_profile));
        return cb;
    }

    // ------------------------------------------------------------------ Perfis

    private Control BuildProfilesPage()
    {
        var page = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 2,
            BackColor = DarkTheme.Background,
            Padding = new Padding(0, 4, 0, 4),
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Card 1: Perfil Perfeito (Padrão)
        var defCard = new TableLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            BackColor = DarkTheme.Surface,
            Padding = new Padding(16, 12, 16, 14),
            Margin = new Padding(0, 0, 0, 10),
        };
        defCard.Controls.Add(DarkTheme.MakeLabel("★ Perfil Perfeito (Padrão)", DarkTheme.Title));
        _lblDefaultSummary = DarkTheme.MakeLabel("", DarkTheme.Base, DarkTheme.Muted);
        _lblDefaultSummary.Margin = new Padding(3, 4, 3, 2);
        defCard.Controls.Add(_lblDefaultSummary);

        _lblActiveProfile = DarkTheme.MakeLabel("", DarkTheme.Small, DarkTheme.Ok);
        _lblActiveProfile.Margin = new Padding(3, 2, 3, 8);
        defCard.Controls.Add(_lblActiveProfile);

        var defRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = DarkTheme.Surface };
        var btnApplyDef = new PillButton("Aplicar Perfil Perfeito", 190, 36) { Fill = DarkTheme.Accent, ForeColor = Color.White };
        btnApplyDef.Click += (_, _) => ApplyDefaultPerfectProfile();
        var btnUpdateDef = new PillButton("Salvar atual como Padrão", 190, 36);
        btnUpdateDef.Click += (_, _) => SaveCurrentAsDefaultProfile();
        defRow.Controls.AddRange(new Control[] { btnApplyDef, btnUpdateDef });
        defCard.Controls.Add(defRow);

        // Card 2: Lista de perfis na pasta profiles/
        var listCard = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = DarkTheme.Surface,
            Padding = new Padding(16, 12, 16, 14),
            Margin = Padding.Empty,
        };
        listCard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        listCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        listCard.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        listCard.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var hdr = DarkTheme.MakeLabel("Perfis salvos (clique duplo para carregar)", DarkTheme.Title);
        hdr.Margin = new Padding(3, 0, 3, 8);
        listCard.Controls.Add(hdr, 0, 0);

        _lstProfiles = new ListBox
        {
            Dock = DockStyle.Fill,
            BackColor = DarkTheme.Background,
            ForeColor = DarkTheme.Text,
            BorderStyle = BorderStyle.FixedSingle,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 52,
            IntegralHeight = false,
            Margin = new Padding(3, 0, 3, 10),
        };
        DarkTheme.UseDarkFrame(_lstProfiles);
        _lstProfiles.DrawItem += DrawProfileItem;
        _lstProfiles.DoubleClick += (_, _) => LoadSelectedProfile();
        listCard.Controls.Add(_lstProfiles, 0, 1);

        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = DarkTheme.Surface };
        var btnLoadSel = new PillButton("Carregar selecionado", 165, 36) { Fill = DarkTheme.Accent, ForeColor = Color.White };
        btnLoadSel.Click += (_, _) => LoadSelectedProfile();
        var btnSaveNew = new PillButton("Salvar atual como novo…", 185, 36);
        btnSaveNew.Click += (_, _) => SaveProfile();
        var btnImport = new PillButton("Importar arquivo…", 150, 36);
        btnImport.Click += (_, _) => LoadProfile();
        var btnDelete = new PillButton("Excluir", 95, 36) { ForeColor = DarkTheme.Warn };
        btnDelete.Click += (_, _) => DeleteSelectedProfile();
        var btnRefresh = new PillButton("Atualizar", 100, 36);
        btnRefresh.Click += (_, _) => RefreshProfilesPage();
        actions.Controls.AddRange(new Control[] { btnLoadSel, btnSaveNew, btnImport, btnDelete, btnRefresh });
        listCard.Controls.Add(actions, 0, 2);

        page.Controls.Add(defCard, 0, 0);
        page.Controls.Add(listCard, 0, 1);
        return page;
    }

    private void DrawProfileItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _profileEntries.Count) return;
        var entry = _profileEntries[e.Index];
        bool selected = (e.State & DrawItemState.Selected) != 0;

        using var bg = new SolidBrush(selected ? DarkTheme.SurfaceAlt : DarkTheme.Background);
        e.Graphics.FillRectangle(bg, e.Bounds);

        using var sep = new Pen(DarkTheme.Border);
        e.Graphics.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);

        string title = (entry.IsDefault ? "★ PADRÃO  ·  " : "") + entry.Profile.Name + $"   ({entry.FileName})";
        var titleRect = new Rectangle(e.Bounds.Left + 12, e.Bounds.Top + 7, e.Bounds.Width - 24, 20);
        var subRect = new Rectangle(e.Bounds.Left + 12, e.Bounds.Top + 28, e.Bounds.Width - 24, 18);

        TextRenderer.DrawText(e.Graphics, title, DarkTheme.Bold, titleRect,
            entry.IsDefault ? DarkTheme.Accent : DarkTheme.Text, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(e.Graphics, entry.Profile.AimSummary(), DarkTheme.Small, subRect,
            DarkTheme.Muted, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }

    private void UpdateCurrentProfileBadge()
    {
        if (_lblActiveProfile == null) return;
        _lblActiveProfile.Text = $"Ativo agora: {_profile.Name}  —  {_profile.AimSummary()}";
    }

    private void RefreshProfilesPage()
    {
        if (_lstProfiles == null) return;
        var def = _config.LoadDefaultOrBuiltIn();
        _lblDefaultSummary.Text = def.AimSummary();
        UpdateCurrentProfileBadge();

        _profileEntries = _config.ListProfiles();
        _lstProfiles.BeginUpdate();
        _lstProfiles.Items.Clear();
        foreach (var entry in _profileEntries)
            _lstProfiles.Items.Add(entry.Profile.Name);
        if (_profileEntries.Count > 0) _lstProfiles.SelectedIndex = 0;
        _lstProfiles.EndUpdate();
    }

    private void LoadSelectedProfile()
    {
        int idx = _lstProfiles.SelectedIndex;
        if (idx < 0 || idx >= _profileEntries.Count)
        {
            ShowMessage("Selecione um perfil na lista.", DarkTheme.Warn);
            return;
        }
        LoadProfileFromPath(_profileEntries[idx].Path);
    }

    private void DeleteSelectedProfile()
    {
        int idx = _lstProfiles.SelectedIndex;
        if (idx < 0 || idx >= _profileEntries.Count) return;
        var entry = _profileEntries[idx];
        if (entry.IsDefault)
        {
            ShowMessage("O Perfil Perfeito (Padrão) não pode ser excluído.", DarkTheme.Warn);
            return;
        }
        if (MessageBox.Show(this, $"Excluir o perfil \"{entry.Profile.Name}\" ({entry.FileName})?", "Excluir perfil",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try
        {
            File.Delete(entry.Path);
            RefreshProfilesPage();
            ShowMessage("✔ Perfil excluído: " + entry.FileName, DarkTheme.Muted);
        }
        catch (Exception ex)
        {
            ShowMessage("✖ Erro ao excluir: " + ex.Message, DarkTheme.Error);
        }
    }

    // ------------------------------------------------------------------ Settings

    private Control BuildSettingsPage()
    {
        var page = new Panel { AutoScroll = true, BackColor = DarkTheme.Background, Padding = new Padding(0, 4, 0, 4) };
        var stack = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, BackColor = DarkTheme.Background };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        void Card(string title, string help, params Control[] controls)
        {
            var card = new TableLayoutPanel
            {
                AutoSize = true, Dock = DockStyle.Fill, ColumnCount = 1, BackColor = DarkTheme.Surface,
                Padding = new Padding(16, 10, 16, 14), Margin = new Padding(0, 0, 0, 10),
            };
            card.Controls.Add(DarkTheme.MakeLabel(title, DarkTheme.Title));
            card.Controls.Add(DarkTheme.MakeLabel(help, DarkTheme.Base, DarkTheme.Muted));
            var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 8, 0, 0), BackColor = DarkTheme.Surface };
            row.Controls.AddRange(controls);
            card.Controls.Add(row);
            stack.Controls.Add(card);
        }

        _lblToggle = DarkTheme.MakeLabel("", DarkTheme.Bold);
        _lblEmergency = DarkTheme.MakeLabel("", DarkTheme.Bold);
        _lblToggle.Margin = new Padding(3, 11, 8, 3);
        _lblEmergency.Margin = new Padding(32, 11, 8, 3);
        var toggle = new PillButton("Change", 90);
        toggle.Click += (_, _) => BeginCapture(CaptureTarget.ToggleKey, Ds4Control.None);
        var emergency = new PillButton("Change", 90);
        emergency.Click += (_, _) => BeginCapture(CaptureTarget.EmergencyKey, Ds4Control.None);
        Card("Shortcuts", "Toggle turns Controller Mode on and off. Emergency always turns it off and frees the cursor.",
            _lblToggle, toggle, _lblEmergency, emergency);

        var save = new PillButton("Save profile…", 130);
        var load = new PillButton("Load profile…", 130);
        var reset = new PillButton("Restaurar Perfil Perfeito", 185);
        save.Click += (_, _) => SaveProfile();
        load.Click += (_, _) => LoadProfile();
        reset.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "Restaurar mapeamento e mira para o Perfil Perfeito (Padrão)?", "Restaurar",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            ApplyDefaultPerfectProfile();
        };
        Card("Profiles", "Gerencie todos os perfis na aba Perfis ou use os atalhos abaixo.", save, load, reset);

        _chkHidHide = new SwitchBox("Hide physical controllers (HidHide)" + (_hidHide.Available ? "" : ", HidHide not installed"))
            { Enabled = _hidHide.Available };
        _chkHidHide.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            _profile.HideRealControllers = _chkHidHide.Checked;
            ApplyHidHide();
        };
        _settingRefreshers.Add(() => _chkHidHide.Checked = _profile.HideRealControllers && _hidHide.Available);
        Card("Physical controllers", "Stops a controller plugged into this PC from sending input at the same time.", _chkHidHide);

        var restore = new PillButton("Release cursor", 140) { ForeColor = DarkTheme.Warn };
        restore.Click += (_, _) =>
        {
            _engine.SetActive(false);
            CursorLock.ForceRestore();
            ShowMessage("Cursor released and Controller Mode turned off.", DarkTheme.Ok);
        };
        Card("Cursor stuck or invisible?", "Turns Controller Mode off and gives the cursor back.", restore);

        Card("Credits", "KbmToDs4 by teteuspressao (MIT) + Precision Engine v2. 3D model based on \"Playstation 5 Dualsense\" by AHarmlessPotato, CC BY 4.0, modified.",
            OpenLink("3D model", "https://sketchfab.com/3d-models/playstation-5-dualsense-878c1f882808477ab81c2fe86d5a3936"),
            OpenLink("Model license", "https://creativecommons.org/licenses/by/4.0/"));

        DarkTheme.UseDarkFrame(page);
        page.Controls.Add(stack);
        return page;
    }

    private static PillButton OpenLink(string text, string url)
    {
        var b = new PillButton(text, 130);
        b.Click += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        return b;
    }
}
