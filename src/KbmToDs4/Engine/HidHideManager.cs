using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KbmToDs4.Engine;

/// <summary>
/// Integração com o HidHide (Nefarius), no mesmo modelo do DS4Windows: enquanto ativo, os controles
/// FÍSICOS de jogo ficam ocultos para os outros programas, e os jogos enxergam só o DS4 virtual.
/// Isso evita entrada duplicada. O controle virtual nunca é ocultado.
///
/// Tudo que o app oculta é anotado em profiles/hidhide_state.json e desfeito ao desligar,
/// ao fechar o app ou, se ele tiver caído, na próxima abertura.
/// </summary>
public sealed partial class HidHideManager
{
    private static readonly string[] CliCandidates =
    {
        @"C:\Program Files\Nefarius Software Solutions\HidHide\x64\HidHideCLI.exe",
        @"C:\Program Files\Nefarius Software Solutions\HidHide\x86\HidHideCLI.exe",
    };

    private readonly string _stateFile;
    private readonly object _gate = new();

    public HidHideManager(string stateDirectory)
    {
        _stateFile = Path.Combine(stateDirectory, "hidhide_state.json");
        CliPath = FindCli();
    }

    public static string? FindCli() => CliCandidates.FirstOrDefault(File.Exists);

    public string? CliPath { get; }
    public bool Available => CliPath != null;
    public bool Enabled { get; private set; }

    private sealed class State
    {
        public List<string> HiddenByApp { get; set; } = new();
        public bool CloakTurnedOnByApp { get; set; }
    }

    /// <summary>Oculta os controles físicos de jogo presentes. Retorna uma mensagem para a GUI.</summary>
    public string Enable()
    {
        lock (_gate)
        {
            if (!Available) return "HidHide not found. Install HidHide (Nefarius) to use this option.";
            RestoreLocked();

            var alreadyHidden = new HashSet<string>(ListHidden(), StringComparer.OrdinalIgnoreCase);
            var state = new State();
            var names = new List<string>();

            foreach (var (name, path) in ListPresentGamingDevices())
            {
                if (IsViGEmVirtual(path)) continue;       // nunca oculta o DS4 virtual
                if (alreadyHidden.Contains(path)) continue; // já estava oculto pelo usuário: não mexe
                RunCli("--dev-hide", path);
                state.HiddenByApp.Add(path);
                if (!names.Contains(name)) names.Add(name);
            }

            if (!CloakIsOn())
            {
                RunCli("--cloak-on");
                state.CloakTurnedOnByApp = true;
            }

            SaveState(state);
            Enabled = true;
            return names.Count == 0
                ? "HidHide on. No physical controller is connected right now (turn it on again after connecting one)."
                : "HidHide on. Hidden from games: " + string.Join(", ", names);
        }
    }

    /// <summary>Desfaz tudo que o app ocultou.</summary>
    public string Disable()
    {
        lock (_gate)
        {
            Enabled = false;
            if (!Available) return "HidHide not found.";
            RestoreLocked();
            return "HidHide: physical controllers are visible again.";
        }
    }

    /// <summary>Chamado ao abrir o app: desfaz um estado deixado por uma execução que caiu.</summary>
    public void RecoverFromCrash()
    {
        lock (_gate)
        {
            if (Available) RestoreLocked();
        }
    }

    private void RestoreLocked()
    {
        var state = LoadState();
        if (state == null) return;
        foreach (var path in state.HiddenByApp) RunCli("--dev-unhide", path);
        if (state.CloakTurnedOnByApp) RunCli("--cloak-off");
        try { File.Delete(_stateFile); } catch { }
    }

    // ------------------------------------------------------------------ CLI

    private string RunCli(params string[] args)
    {
        if (CliPath == null) return string.Empty;
        var psi = new ProcessStartInfo(CliPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi);
        if (p == null) return string.Empty;
        string output = p.StandardOutput.ReadToEnd();
        p.WaitForExit(5000);
        return output;
    }

    private bool CloakIsOn() => RunCli("--cloak-state").Contains("--cloak-on", StringComparison.OrdinalIgnoreCase);

    private IEnumerable<string> ListHidden() =>
        QuotedRegex().Matches(RunCli("--dev-list")).Select(m => m.Groups[1].Value);

    private List<(string Name, string Path)> ListPresentGamingDevices()
    {
        var result = new List<(string, string)>();
        string json = RunCli("--dev-gaming");
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true });
            foreach (var group in doc.RootElement.EnumerateArray())
            {
                string name = group.TryGetProperty("friendlyName", out var fn) ? fn.GetString() ?? "Controller" : "Controller";
                if (!group.TryGetProperty("devices", out var devices)) continue;
                foreach (var d in devices.EnumerateArray())
                {
                    bool present = d.TryGetProperty("present", out var pr) && pr.ValueKind == JsonValueKind.True;
                    string? path = d.TryGetProperty("deviceInstancePath", out var ip) ? ip.GetString() : null;
                    if (present && !string.IsNullOrWhiteSpace(path)) result.Add((name, path));
                }
            }
        }
        catch (JsonException)
        {
            // saída inesperada da CLI: não oculta nada
        }
        return result;
    }

    // ------------------------------------------------------------------ estado

    private State? LoadState()
    {
        try
        {
            return File.Exists(_stateFile) ? JsonSerializer.Deserialize<State>(File.ReadAllText(_stateFile)) : null;
        }
        catch
        {
            return null;
        }
    }

    private void SaveState(State s)
    {
        try { File.WriteAllText(_stateFile, JsonSerializer.Serialize(s)); } catch { }
    }

    // ------------------------------------------------------------------ detecção do DS4 virtual

    /// <summary>True se algum ancestral do dispositivo for o barramento ViGEmBus.</summary>
    public static bool IsViGEmVirtual(string instancePath)
    {
        if (CM_Locate_DevNodeW(out uint node, instancePath, 0) != 0) return false;
        for (int depth = 0; depth < 8; depth++)
        {
            if (CM_Get_Parent(out uint parent, node, 0) != 0) return false;
            node = parent;
            string ids = HardwareIds(node);
            if (ids.Contains("ViGEmBus", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static string HardwareIds(uint node)
    {
        uint len = 0;
        CM_Get_DevNode_Registry_PropertyW(node, CM_DRP_HARDWAREID, out _, null, ref len, 0);
        if (len == 0) return string.Empty;
        var buf = new byte[len];
        if (CM_Get_DevNode_Registry_PropertyW(node, CM_DRP_HARDWAREID, out _, buf, ref len, 0) != 0) return string.Empty;
        return Encoding.Unicode.GetString(buf, 0, (int)len).Replace('\0', ';');
    }

    private const uint CM_DRP_HARDWAREID = 0x00000002;

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Locate_DevNodeW(out uint pdnDevInst, string pDeviceID, uint ulFlags);

    [DllImport("cfgmgr32.dll")]
    private static extern int CM_Get_Parent(out uint pdnDevInst, uint dnDevInst, uint ulFlags);

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
    private static extern int CM_Get_DevNode_Registry_PropertyW(uint dnDevInst, uint ulProperty, out uint pulRegDataType,
        byte[]? buffer, ref uint pulLength, uint ulFlags);

    [GeneratedRegex("\"([^\"]+)\"")]
    private static partial Regex QuotedRegex();
}
