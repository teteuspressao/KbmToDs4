using KbmToDs4.Core;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.DualShock4;

namespace KbmToDs4.Virtual;

public interface IVirtualDs4 : IDisposable
{
    bool IsConnected { get; }
    string Description { get; }
    void Submit(in Ds4Report report);
}

/// <summary>DualShock 4 virtual via ViGEmBus (VID 054C / PID 05C4).</summary>
public sealed class ViGEmDs4 : IVirtualDs4
{
    private static readonly (Ds4Control Control, DualShock4Button Button)[] ButtonMap =
    {
        (Ds4Control.Cross, DualShock4Button.Cross),
        (Ds4Control.Square, DualShock4Button.Square),
        (Ds4Control.Triangle, DualShock4Button.Triangle),
        (Ds4Control.Circle, DualShock4Button.Circle),
        (Ds4Control.L1, DualShock4Button.ShoulderLeft),
        (Ds4Control.R1, DualShock4Button.ShoulderRight),
        (Ds4Control.L2, DualShock4Button.TriggerLeft),
        (Ds4Control.R2, DualShock4Button.TriggerRight),
        (Ds4Control.L3, DualShock4Button.ThumbLeft),
        (Ds4Control.R3, DualShock4Button.ThumbRight),
        (Ds4Control.Share, DualShock4Button.Share),
        (Ds4Control.Options, DualShock4Button.Options),
        (Ds4Control.PS, DualShock4SpecialButton.Ps),
        (Ds4Control.TouchpadClick, DualShock4SpecialButton.Touchpad),
    };

    private readonly ViGEmClient _client;
    private readonly IDualShock4Controller _pad;
    private bool _disposed;

    public ViGEmDs4()
    {
        _client = new ViGEmClient(); // lança se o ViGEmBus não estiver instalado
        _pad = _client.CreateDualShock4Controller();
        _pad.AutoSubmitReport = false; // enviamos 1 relatório por tick, com tudo atualizado
        _pad.Connect();
        IsConnected = true;
    }

    public bool IsConnected { get; private set; }

    public string Description => IsConnected ? "Virtual DS4 connected (ViGEmBus)" : "Virtual DS4 disconnected";

    public void Submit(in Ds4Report r)
    {
        if (!IsConnected) return;

        foreach (var (control, button) in ButtonMap)
            _pad.SetButtonState(button, r.IsPressed(control));

        _pad.SetDPadDirection(ToDpad(r.Buttons));
        _pad.SetAxisValue(DualShock4Axis.LeftThumbX, r.LX);
        _pad.SetAxisValue(DualShock4Axis.LeftThumbY, r.LY);
        _pad.SetAxisValue(DualShock4Axis.RightThumbX, r.RX);
        _pad.SetAxisValue(DualShock4Axis.RightThumbY, r.RY);
        _pad.SetSliderValue(DualShock4Slider.LeftTrigger, r.L2);
        _pad.SetSliderValue(DualShock4Slider.RightTrigger, r.R2);
        _pad.SubmitReport();
    }

    private static DualShock4DPadDirection ToDpad(int mask)
    {
        int x = (Ds4ControlInfo.IsSet(mask, Ds4Control.DpadRight) ? 1 : 0) - (Ds4ControlInfo.IsSet(mask, Ds4Control.DpadLeft) ? 1 : 0);
        int y = (Ds4ControlInfo.IsSet(mask, Ds4Control.DpadDown) ? 1 : 0) - (Ds4ControlInfo.IsSet(mask, Ds4Control.DpadUp) ? 1 : 0);
        return (x, y) switch
        {
            (0, -1) => DualShock4DPadDirection.North,
            (1, -1) => DualShock4DPadDirection.Northeast,
            (1, 0) => DualShock4DPadDirection.East,
            (1, 1) => DualShock4DPadDirection.Southeast,
            (0, 1) => DualShock4DPadDirection.South,
            (-1, 1) => DualShock4DPadDirection.Southwest,
            (-1, 0) => DualShock4DPadDirection.West,
            (-1, -1) => DualShock4DPadDirection.Northwest,
            _ => DualShock4DPadDirection.None,
        };
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            if (IsConnected)
            {
                Submit(Ds4Report.Neutral);
                _pad.Disconnect();
            }
        }
        catch { /* driver pode já ter sumido */ }
        IsConnected = false;
        _client.Dispose();
    }
}

/// <summary>Usado quando o ViGEmBus não está disponível: o app abre normalmente (diagnóstico funciona).</summary>
public sealed class NullDs4 : IVirtualDs4
{
    public NullDs4(string reason) => Description = reason;
    public bool IsConnected => false;
    public string Description { get; }
    public void Submit(in Ds4Report report) { }
    public void Dispose() { }
}
