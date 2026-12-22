using KbmToDs4.Core;

namespace KbmToDs4.Mapping;

public enum BindStatus
{
    Ok,
    /// <summary>A entrada física já aciona outro comando do DS4.</summary>
    InputAlreadyUsed,
    /// <summary>O comando do DS4 já tem uma entrada física: precisa ser limpo antes.</summary>
    ControlOccupied,
    /// <summary>A tecla é o atalho de toggle ou de emergência.</summary>
    ReservedKey,
    /// <summary>Par inválido (ex.: movimento do mouse num botão).</summary>
    Invalid,
}

public readonly record struct BindResult(BindStatus Status, Ds4Control Conflict, string Message)
{
    public bool Ok => Status == BindStatus.Ok;
}

/// <summary>
/// Garante a regra estrita 1:1: cada entrada física aciona no máximo UM comando do DS4
/// e cada comando do DS4 é ocupado por no máximo UMA entrada física. Sem macros.
/// Implementado como bijeção parcial (dois dicionários espelhados).
/// </summary>
public sealed class MappingValidator
{
    private readonly Dictionary<Ds4Control, PhysicalInput> _byControl = new();
    private readonly Dictionary<PhysicalInput, Ds4Control> _byInput = new();

    public MappingValidator(Func<int, bool>? isReservedKey = null)
    {
        IsReservedKey = isReservedKey ?? (_ => false);
    }

    /// <summary>Teclas que não podem ser mapeadas (toggle e emergência).</summary>
    public Func<int, bool> IsReservedKey { get; set; }

    public IReadOnlyDictionary<Ds4Control, PhysicalInput> Bindings => _byControl;

    public bool TryGet(Ds4Control control, out PhysicalInput input) => _byControl.TryGetValue(control, out input);

    public bool IsBound(PhysicalInput input, out Ds4Control control) => _byInput.TryGetValue(input, out control);

    public BindResult TryBind(Ds4Control control, PhysicalInput input)
    {
        if (control == Ds4Control.None || input.IsNone)
            return new(BindStatus.Invalid, Ds4Control.None, "Invalid input.");

        bool isMove = input.Kind == PhysicalKind.MouseMove;
        bool isStick = control == Ds4Control.RightStickMouse;
        if (isMove != isStick)
            return new(BindStatus.Invalid, Ds4Control.None,
                "Mouse movement can only drive the Right Stick, and the Right Stick only accepts mouse movement.");

        if (input.Kind == PhysicalKind.Key && IsReservedKey(input.Code))
            return new(BindStatus.ReservedKey, Ds4Control.None,
                $"{input.DisplayName} is reserved (toggle/emergency shortcut).");

        if (_byInput.TryGetValue(input, out var other))
        {
            if (other == control) return new(BindStatus.Ok, Ds4Control.None, "Already assigned.");
            return new(BindStatus.InputAlreadyUsed, other,
                $"1:1 conflict: {input.DisplayName} already drives {Ds4ControlInfo.DisplayName(other)}. Clear that slot before reusing this input.");
        }

        if (_byControl.TryGetValue(control, out var current))
            return new(BindStatus.ControlOccupied, control,
                $"{Ds4ControlInfo.DisplayName(control)} is already taken by {current.DisplayName}. Clear the slot before reassigning it.");

        _byControl[control] = input;
        _byInput[input] = control;
        return new(BindStatus.Ok, Ds4Control.None,
            $"{input.DisplayName} → {Ds4ControlInfo.DisplayName(control)}");
    }

    public bool Clear(Ds4Control control)
    {
        if (!_byControl.Remove(control, out var input)) return false;
        _byInput.Remove(input);
        return true;
    }

    public void ClearAll()
    {
        _byControl.Clear();
        _byInput.Clear();
    }

    public MappingTable BuildTable()
    {
        var t = new MappingTable();
        foreach (var (control, input) in _byControl)
        {
            switch (input.Kind)
            {
                case PhysicalKind.Key: t.KeyMap[input.Code] = control; break;
                case PhysicalKind.MouseButton: t.MouseButtonMap[input.Code] = control; break;
                case PhysicalKind.Wheel: t.WheelMap[input.Code] = control; break;
                case PhysicalKind.MouseMove: t.MouseMoveToRightStick = true; break;
            }
        }
        return t;
    }

    public Dictionary<string, string> ToDictionary() =>
        Ds4ControlInfo.All
            .Where(_byControl.ContainsKey)
            .ToDictionary(c => c.ToString(), c => _byControl[c].ToId());

    /// <summary>Carrega um mapeamento salvo, descartando (com aviso) entradas inválidas ou duplicadas.</summary>
    public static MappingValidator FromDictionary(Dictionary<string, string>? map, Func<int, bool> isReservedKey, List<string> warnings)
    {
        var v = new MappingValidator(isReservedKey);
        if (map == null) return v;
        foreach (var (controlName, inputId) in map)
        {
            if (!Enum.TryParse<Ds4Control>(controlName, true, out var control) || control == Ds4Control.None)
            {
                warnings.Add($"Unknown DS4 control ignored: '{controlName}'.");
                continue;
            }
            if (string.IsNullOrWhiteSpace(inputId)) continue;
            if (!PhysicalInput.TryParse(inputId, out var input))
            {
                warnings.Add($"Unknown input ignored for {control}: '{inputId}'.");
                continue;
            }
            var res = v.TryBind(control, input);
            if (!res.Ok) warnings.Add("Ignored: " + res.Message);
        }
        return v;
    }

    /// <summary>Mapeamento padrão estrito 1:1.</summary>
    public static IEnumerable<(Ds4Control Control, PhysicalInput Input)> DefaultBindings()
    {
        yield return (Ds4Control.LeftStickUp, PhysicalInput.FromKey((int)Keys.W));
        yield return (Ds4Control.LeftStickLeft, PhysicalInput.FromKey((int)Keys.A));
        yield return (Ds4Control.LeftStickDown, PhysicalInput.FromKey((int)Keys.S));
        yield return (Ds4Control.LeftStickRight, PhysicalInput.FromKey((int)Keys.D));
        yield return (Ds4Control.RightStickMouse, PhysicalInput.MouseMove);
        yield return (Ds4Control.L3, PhysicalInput.FromKey((int)Keys.LShiftKey));
        yield return (Ds4Control.R3, PhysicalInput.FromKey((int)Keys.LControlKey));

        yield return (Ds4Control.R2, PhysicalInput.FromMouseButton(PhysicalInput.MouseLeft));
        yield return (Ds4Control.L2, PhysicalInput.FromMouseButton(PhysicalInput.MouseRight));
        yield return (Ds4Control.R1, PhysicalInput.FromWheel(PhysicalInput.WheelUp));
        yield return (Ds4Control.L1, PhysicalInput.FromWheel(PhysicalInput.WheelDown));

        yield return (Ds4Control.Cross, PhysicalInput.FromKey((int)Keys.Space));
        yield return (Ds4Control.Square, PhysicalInput.FromKey((int)Keys.F));
        yield return (Ds4Control.Triangle, PhysicalInput.FromMouseButton(PhysicalInput.MouseX1));
        yield return (Ds4Control.Circle, PhysicalInput.FromMouseButton(PhysicalInput.MouseX2));

        yield return (Ds4Control.DpadLeft, PhysicalInput.FromKey((int)Keys.Q));
        yield return (Ds4Control.DpadRight, PhysicalInput.FromKey((int)Keys.E));
        yield return (Ds4Control.DpadUp, PhysicalInput.FromKey((int)Keys.Tab));
        yield return (Ds4Control.DpadDown, PhysicalInput.FromKey((int)Keys.B));

        yield return (Ds4Control.Share, PhysicalInput.FromKey((int)Keys.D1));
        yield return (Ds4Control.TouchpadClick, PhysicalInput.FromKey((int)Keys.M));
        yield return (Ds4Control.Options, PhysicalInput.FromKey((int)Keys.Escape));
        yield return (Ds4Control.PS, PhysicalInput.FromMouseButton(PhysicalInput.MouseMiddle));
        // R, 2, X, Z, C, G, V: propositalmente sem atribuição (livres para remapeamento manual).
    }

    public static MappingValidator CreateDefault(Func<int, bool>? isReservedKey = null)
    {
        var v = new MappingValidator(isReservedKey);
        foreach (var (c, p) in DefaultBindings())
        {
            var res = v.TryBind(c, p);
            if (!res.Ok) throw new InvalidOperationException("Invalid default mapping: " + res.Message);
        }
        return v;
    }
}
