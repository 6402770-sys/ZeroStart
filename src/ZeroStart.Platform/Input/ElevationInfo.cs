using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Security;

namespace ZeroStart.Platform.Input;

/// <summary>Estado de elevación (UAC) del token del proceso actual.</summary>
public static class ElevationInfo
{
    /// <summary>true si el proceso corre elevado (token completo de administrador).</summary>
    public static unsafe bool IsElevated()
    {
        try
        {
            if (!PInvoke.OpenProcessToken(Process.GetCurrentProcess().SafeHandle, TOKEN_ACCESS_MASK.TOKEN_QUERY, out var token)) return false;
            using (token)
            {
                TOKEN_ELEVATION e = default;
                uint len;
                if (!PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenElevation, &e, (uint)sizeof(TOKEN_ELEVATION), out len)) return false;
                return e.TokenIsElevated != 0;
            }
        }
        catch { return false; }
    }

    /// <summary>
    /// true si el usuario es administrador con token dividido y este proceso corre con el token limitado
    /// (TokenElevationTypeLimited): el único caso en que pedir elevación una vez tiene sentido. Usuario estándar o UAC apagado: false.
    /// </summary>
    public static unsafe bool IsLimitedAdministrator()
    {
        try
        {
            if (!PInvoke.OpenProcessToken(Process.GetCurrentProcess().SafeHandle, TOKEN_ACCESS_MASK.TOKEN_QUERY, out var token)) return false;
            using (token)
            {
                TOKEN_ELEVATION_TYPE t = default;
                uint len;
                if (!PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenElevationType, &t, (uint)sizeof(TOKEN_ELEVATION_TYPE), out len)) return false;
                return t == TOKEN_ELEVATION_TYPE.TokenElevationTypeLimited;
            }
        }
        catch { return false; }
    }
}
