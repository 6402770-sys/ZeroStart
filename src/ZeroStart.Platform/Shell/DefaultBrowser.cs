using Microsoft.Win32;

namespace ZeroStart.Platform.Shell;

public static class DefaultBrowser
{
    private static string? _progId;
    private static bool _read;

    /// <summary>ProgId del navegador predeterminado para http (HKCU\...\UrlAssociations\http\UserChoice). Se lee una vez; null si no hay.</summary>
    public static string? GetProgId()
    {
        if (_read) return _progId;
        _read = true;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\http\UserChoice");
            _progId = key?.GetValue("ProgId") as string;
        }
        catch { _progId = null; }
        return _progId;
    }
}
