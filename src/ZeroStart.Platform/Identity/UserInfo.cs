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
}
