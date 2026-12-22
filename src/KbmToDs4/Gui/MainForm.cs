using KbmToDs4.Aim;
using KbmToDs4.Config;
using KbmToDs4.Core;
using KbmToDs4.Engine;
using KbmToDs4.Mapping;

namespace KbmToDs4.Gui;

public sealed partial class MainForm : Form
{
    private enum CaptureTarget { None, Mapping, ToggleKey, EmergencyKey }

    private readonly ControllerEngine _engine;
    private readonly ConfigManager _config = new();
    private readonly HidHideManager _hidHide;
    private Profile _profile;
    private MappingValidator _validator;

    private readonly List<Action> _settingRefreshers = new();

    private readonly System.Windows.Forms.Timer _uiTimer = new() { Interval = 33 };
    private readonly System.Windows.Forms.Timer _captureTimer = new() { Interval = 10_000 };
    private readonly System.Windows.Forms.Timer _flashTimer = new() { Interval = 1600 };

    private CaptureTarget _captureTarget = CaptureTarget.None;
    private bool _suppressEvents;
    private int _liveTick;

    public MainForm()
    {
        _profile = _config.LoadLastOrDefault();
        var warnings = new List<string>();
        _validator = MappingValidator.FromDictionary(_profile.Mapping, IsReservedKey, warnings);
        _engine = new ControllerEngine();
        _hidHide = new HidHideManager(_config.ProfilesDir);

        BuildUi();
        ApplyAll();
        RefreshProfilesPage();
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

        UpdateLive();

        if (warnings.Count > 0)
            ShowMessage("Profile loaded with warnings: " + string.Join(" | ", warnings), DarkTheme.Warn);

        _hidHide.RecoverFromCrash();
        Shown += (_, _) => ApplyHidHide(); // só depois do handle existir (o resultado volta via BeginInvoke)

        _uiTimer.Tick += (_, _) => UpdateLive();
        _uiTimer.Start();
        _captureTimer.Tick += (_, _) =>
        {
            EndCapture();
            ShowMessage("Capture timed out (10 s).", DarkTheme.Muted);
        };
        _flashTimer.Tick += (_, _) =>
        {
            _flashTimer.Stop();
            _view.Flashing = Ds4Control.None;
        };
    }

    private bool IsReservedKey(int vk) => vk == (_profile?.ToggleVk ?? KeyboardLayout.ApostropheVk) || vk == (_profile?.EmergencyVk ?? 0x13);

    // ================================================================== mapeamento

    private void UpdateLive()
    {
        if (WindowState == FormWindowState.Minimized) return;
        if (ActiveForm == null && ++_liveTick % 3 != 0) return; // another window (the game) is in front: 10 fps is enough
        var s = _engine.GetSnapshot();
        _view.UpdateSnapshot(s);
        _preview.UpdateSnapshot(s);
        string text = _engine.Pad.Description + (s.LoopHz > 0 ? $"   ·   {s.LoopHz:0} Hz" : "");
        if (_lblPad.Text != text) _lblPad.Text = text;
        _lblPad.ForeColor = _engine.Pad.IsConnected ? DarkTheme.Ok : DarkTheme.Error;
    }

    private void Select(Ds4Control c)
    {
        if (_captureTarget != CaptureTarget.None) return;
        _view.Selected = c;
        RefreshEditor();
    }

    /// <summary>First click selects; an empty control, or a second click, goes straight to capture.</summary>
    private void OnControlClick(Ds4Control c)
    {
        if (_captureTarget != CaptureTarget.None) return;
        bool again = _view.Selected == c;
        Select(c);
        if (c == Ds4Control.None) return;
        if (_engine.IsActive)
        {
            ShowMessage("Turn off Controller Mode to edit the mapping.", DarkTheme.Warn);
            return;
        }
        if (!_validator.TryGet(c, out _) || (again && c != Ds4Control.RightStickMouse)) AssignSelected();
    }

    private void AssignSelected()
    {
        var c = _view.Selected;
        if (c == Ds4Control.None) return;
        if (c == Ds4Control.RightStickMouse)
        {
            if (_validator.TryGet(c, out _)) ShowPage(1);
            else if (_engine.IsActive) ShowMessage("Turn off Controller Mode to edit the mapping.", DarkTheme.Warn);
            else ApplyBind(c, PhysicalInput.MouseMove);
            return;
        }
        BeginCapture(CaptureTarget.Mapping, c);
    }

    private void OnClearClick(Ds4Control c)
    {
        if (_captureTarget != CaptureTarget.None) return;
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
        // Changing a control replaces its own input; it is put back if the new one is refused.
        bool had = _validator.TryGet(c, out var old);
        if (had) _validator.Clear(c);
        var result = _validator.TryBind(c, p);
        if (!result.Ok && had) _validator.TryBind(c, old);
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
        _view.SetBindings(_validator.Bindings);
        RefreshEditor();
        _profile.Mapping = _validator.ToDictionary();
        _engine.SetMapping(_validator.BuildTable());
    }

    private void Flash(Ds4Control c)
    {
        _view.Flashing = c;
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
        bool keysOnly = target != CaptureTarget.Mapping;

        // Executa na thread do hook: apenas filtra e agenda o resultado na GUI.
        _engine.Hook.Capture = p =>
        {
            if (p.Kind == PhysicalKind.MouseMove) return false;
            if (keysOnly && p.Kind != PhysicalKind.Key) return false;
            RunOnUi(() => OnCaptured(target, control, p));
            return true;
        };

        if (target == CaptureTarget.Mapping)
        {
            _view.Capturing = control;
            RefreshEditor();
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
        _view.Capturing = Ds4Control.None;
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
        PushSettings();
        RefreshMapping();
        UpdateCurrentProfileBadge();
    }

    private void PushSettings()
    {
        _engine.ApplyProfile(_profile);
        _preview.SetAim(_profile.ToAimSettings());
        UpdateCurrentProfileBadge();
    }

    private void ApplyLoadedProfile(Profile loaded)
    {
        _engine.SetActive(false);
        _profile = loaded;
        var warnings = new List<string>();
        _validator = MappingValidator.FromDictionary(_profile.Mapping, IsReservedKey, warnings);
        ApplyAll();
        ApplyHidHide();
        RefreshProfilesPage();
        ShowMessage(warnings.Count == 0
            ? "✔ Profile loaded: " + _profile.Name
            : "Profile loaded with warnings: " + string.Join(" | ", warnings),
            warnings.Count == 0 ? DarkTheme.Ok : DarkTheme.Warn);
    }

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
            FileName = "my_profile.json",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            _profile.Name = Path.GetFileNameWithoutExtension(dlg.FileName);
            _profile.Mapping = _validator.ToDictionary();
            _config.Save(dlg.FileName, _profile);
            RefreshProfilesPage();
            ShowMessage("✔ Profile saved: " + Path.GetFileName(dlg.FileName), DarkTheme.Ok);
        }
        catch (Exception ex)
        {
            ShowMessage("✖ Error while saving: " + ex.Message, DarkTheme.Error);
        }
    }

    private void SaveCurrentAsDefaultProfile()
    {
        try
        {
            _profile.Name = "Perfect Profile (Default)";
            _profile.Mapping = _validator.ToDictionary();
            _config.Save(_config.DefaultProfilePath, _profile);
            _config.SaveLast(_profile);
            RefreshProfilesPage();
            ShowMessage("✔ The default profile now uses the current settings.", DarkTheme.Ok);
        }
        catch (Exception ex)
        {
            ShowMessage("✖ Error while updating the default: " + ex.Message, DarkTheme.Error);
        }
    }

    private void ApplyDefaultPerfectProfile()
    {
        try
        {
            var def = _config.LoadDefaultOrBuiltIn();
            ApplyLoadedProfile(def);
        }
        catch (Exception ex)
        {
            ShowMessage("✖ Error while applying the default profile: " + ex.Message, DarkTheme.Error);
        }
    }

    private void LoadProfileFromPath(string path)
    {
        try
        {
            var loaded = _config.Load(path);
            ApplyLoadedProfile(loaded);
        }
        catch (Exception ex)
        {
            ShowMessage("✖ Invalid profile: " + ex.Message, DarkTheme.Error);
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
        LoadProfileFromPath(dlg.FileName);
    }

    private void UpdateStatus(bool active)
    {
        _lblStatus.Text = active ? "● ACTIVE" : "● INACTIVE";
        _lblStatus.ForeColor = active ? DarkTheme.Ok : DarkTheme.Muted;
        _btnActivate.Text = active ? "Disable Controller Mode" : "Enable Controller Mode";
        _btnActivate.Fill = active ? DarkTheme.SurfaceAlt : DarkTheme.Accent;
        _btnActivate.Invalidate();
        Text = active ? "● ACTIVE — KBM → DualShock 4 v2 (3D + Precision)" : "KBM → DualShock 4 v2 (3D + Precision)";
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
