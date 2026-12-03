using Microsoft.Win32;
using ZeroStart.Core.Startup;

namespace ZeroStart.Platform.Startup;

/// <summary>Sincroniza HKCU\Software\Microsoft\Windows\CurrentVersion\Run\ZeroStart con el setting (decide StartupEntry).</summary>
public static class RunKey
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static StartupAction Sync(string exePath, bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath, writable: true);
        if (key is null) return StartupAction.None;
        var current = key.GetValue(StartupEntry.ValueName) as string;
        var action = StartupEntry.Decide(current, exePath, enabled);
        if (action == StartupAction.Write)
            key.SetValue(StartupEntry.ValueName, StartupEntry.BuildCommand(exePath), RegistryValueKind.String);
        else if (action == StartupAction.Delete)
            key.DeleteValue(StartupEntry.ValueName, throwOnMissingValue: false);
        return action;
    }
}
