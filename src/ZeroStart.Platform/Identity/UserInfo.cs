using Windows.Win32;
using Windows.Win32.Security.Authentication.Identity;

namespace ZeroStart.Platform.Identity;

public static class UserInfo
{
    /// <summary>Nombre para mostrar (GetUserNameEx NameDisplay); si no hay, <see cref="Environment.UserName"/>.</summary>
    public static string GetDisplayName()
    {
        try
        {
            uint size = 0;
            PInvoke.GetUserNameEx(EXTENDED_NAME_FORMAT.NameDisplay, default, ref size);
            if (size > 1)
            {
                var buf = new char[size];
                if (PInvoke.GetUserNameEx(EXTENDED_NAME_FORMAT.NameDisplay, buf, ref size))
                {
                    var name = new string(buf, 0, (int)Math.Min(size, (uint)buf.Length)).TrimEnd('\0');
                    if (!string.IsNullOrWhiteSpace(name)) return name;
                }
            }
        }
        catch { /* cae al usuario de Windows */ }
        return Environment.UserName;
    }

    /// <summary>
    /// Ruta de la imagen de la cuenta de Windows (HKLM\...\AccountPicture\Users\{SID}, valores Image32..Image96): el tamaño
    /// más chico que cubre <paramref name="avatarDip"/> × DPI del sistema. null si no hay clave, archivo o falla la lectura.
    /// </summary>
    public static string? GetAccountPicturePath(double avatarDip)
    {
        try
        {
            string? sid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value;
            if (sid is null) return null;
            uint dpi = PInvoke.GetDpiForSystem();
            int need = (int)Math.Ceiling(avatarDip * (dpi == 0 ? 96 : dpi) / 96.0);
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\" + sid);
            if (key is null) return null;
            int[] sizes = [32, 40, 48, 64, 96];
            string? best = null, largest = null;
            foreach (int s in sizes)
            {
                if (key.GetValue("Image" + s) is not string p || p.Length == 0 || !File.Exists(p)) continue;
                largest = p;
                if (s >= need) { best = p; break; }
            }
            return best ?? largest;
        }
        catch { return null; }
    }
}
