using ZeroStart.Core.Search;
using ZeroStart.Core.Shell;

namespace ZeroStart.Core.Tests.Files;

/// <summary>IShellItemActions de mentira: anota lo que se le pide.</summary>
internal sealed class FakeShell : IShellItemActions
{
    public bool TerminalAvailable { get; set; } = true;
    public List<string> Calls { get; } = [];
    public Exception? RecycleFails { get; set; }
    public string? StartMenuLink { get; set; }
    public string? LinkTarget { get; set; }

    public Task CopyToClipboardAsync(string path, bool cut) { Calls.Add((cut ? "cut:" : "copy:") + path); return Task.CompletedTask; }

    public Task<string> CreateDesktopShortcutAsync(string targetPath, string displayName)
    {
        Calls.Add($"shortcut:{targetPath}|{displayName}");
        return Task.FromResult(@"C:\Users\x\Desktop\" + displayName + " - Acceso directo.lnk");
    }

    public Task RecycleAsync(string path)
    {
        Calls.Add("recycle:" + path);
        return RecycleFails is null ? Task.CompletedTask : Task.FromException(RecycleFails);
    }

    public Task ShowPropertiesAsync(string path) { Calls.Add("props:" + path); return Task.CompletedTask; }
    public Task PinToQuickAccessAsync(string path) { Calls.Add("pinhome:" + path); return Task.CompletedTask; }
    public string? ResolveLinkTarget(string lnkPath) => LinkTarget;
    public string? FindStartMenuLink(string appName) => StartMenuLink;
}

internal sealed class FakeHost : IActionHost
{
    public List<string> Notices { get; } = [];
    public List<string> Menus { get; } = [];
    public bool MenuResult { get; set; }
    public void Notify(string message) => Notices.Add(message);
    public Task<bool> ShowShellMenuAsync(string path) { Menus.Add(path); return Task.FromResult(MenuResult); }
    public List<string> Explored { get; } = [];
    public void ExploreFolder(string folder) => Explored.Add(folder);
}
