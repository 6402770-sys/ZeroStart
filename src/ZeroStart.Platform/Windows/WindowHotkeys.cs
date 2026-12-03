using System.Diagnostics;
using Windows.Win32;
using ZeroStart.Core.Input;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Windows;
using ZeroStart.Platform.Input;

namespace ZeroStart.Platform.WindowManagement;

/// <summary>
/// Atajos globales de los comandos de ventana (<see cref="WindowsSettings.Hotkeys"/>). Actúan sobre la ventana en
/// primer plano en ese momento, salvo las del propio proceso. Ids a partir de <see cref="BaseId"/>.
/// </summary>
public sealed unsafe class WindowHotkeys
{
    public const int BaseId = 100;

    private readonly GlobalHotkeyService _hotkeys;
    private readonly IWindowService _windows;
    private readonly List<int> _registered = [];
    private readonly object _gate = new();

    public WindowHotkeys(GlobalHotkeyService hotkeys, IWindowService windows)
    {
        _hotkeys = hotkeys;
        _windows = windows;
    }

    /// <summary>(Re)registra los atajos: quita los anteriores y registra los válidos. Los inválidos o tomados se ignoran.</summary>
    public void Apply(WindowsSettings settings)
    {
        lock (_gate)
        {
            foreach (int id in _registered) _hotkeys.Unregister(id);
            _registered.Clear();
            foreach (var (commandId, text) in settings.Hotkeys)
            {
                int index = IndexOf(commandId);
                if (index < 0 || !Hotkey.TryParse(text, out var hk))
                {
                    Debug.WriteLine($"WindowHotkeys: atajo inválido '{commandId}' = '{text}'");
                    continue;
                }
                var cmd = WindowCommandCatalog.All[index];
                int id = BaseId + index;
                // El callback corre en el hilo del hook: solo despacha al pool y vuelve.
                if (_hotkeys.Register(id, hk, () => _ = Task.Run(() => RunOnForeground(cmd)))) _registered.Add(id);
                else Debug.WriteLine($"WindowHotkeys: '{text}' ya está en uso");
            }
        }
    }

    private static int IndexOf(string commandId)
    {
        for (int i = 0; i < WindowCommandCatalog.All.Count; i++)
            if (WindowCommandCatalog.All[i].Id == commandId) return i;
        return -1;
    }

    private void RunOnForeground(WindowCommand cmd)
    {
        try
        {
            var fg = PInvoke.GetForegroundWindow();
            if (fg.IsNull) return;
            uint pid = 0;
            PInvoke.GetWindowThreadProcessId(fg, &pid);
            if (pid == (uint)Environment.ProcessId) return;
            cmd.Run(_windows, (nint)fg.Value);
        }
        catch (Exception ex) { Debug.WriteLine("WindowHotkeys: " + ex.Message); }
    }
}
