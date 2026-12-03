using System.ComponentModel;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.Power;
using Windows.Win32.System.Shutdown;
using ZeroStart.Core.Commands;

namespace ZeroStart.Platform.Power;

/// <summary>Implementación Win32 de <see cref="IPowerCommands"/>.</summary>
public sealed class PowerCommands : IPowerCommands
{
    public bool CanHibernate
    {
        get
        {
            try
            {
                return PInvoke.GetPwrCapabilities(out SYSTEM_POWER_CAPABILITIES caps) && caps.HiberFilePresent;
            }
            catch
            {
                return false;
            }
        }
    }

    public void Lock() => PInvoke.LockWorkStation();

    public void Sleep() => PInvoke.SetSuspendState(false, false, false);

    public void Hibernate()
    {
        if (!CanHibernate) return;
        PInvoke.SetSuspendState(true, false, false);
    }

    public void SignOut() => PInvoke.ExitWindowsEx(EXIT_WINDOWS_FLAGS.EWX_LOGOFF, 0);

    public void Restart()
    {
        EnableShutdownPrivilege();
        PInvoke.ExitWindowsEx(EXIT_WINDOWS_FLAGS.EWX_REBOOT, SHUTDOWN_REASON.SHTDN_REASON_FLAG_PLANNED);
    }

    public void Shutdown()
    {
        EnableShutdownPrivilege();
        PInvoke.ExitWindowsEx(EXIT_WINDOWS_FLAGS.EWX_POWEROFF, SHUTDOWN_REASON.SHTDN_REASON_FLAG_PLANNED);
    }

    public void EmptyRecycleBin()
    {
        // Devuelve S_FALSE/error si la papelera ya está vacía; no es un fallo que interese.
        PInvoke.SHEmptyRecycleBin(HWND.Null, null,
            PInvoke.SHERB_NOCONFIRMATION | PInvoke.SHERB_NOPROGRESSUI | PInvoke.SHERB_NOSOUND);
    }

    private static unsafe void EnableShutdownPrivilege()
    {
        if (!PInvoke.OpenProcessToken(System.Diagnostics.Process.GetCurrentProcess().SafeHandle,
                TOKEN_ACCESS_MASK.TOKEN_ADJUST_PRIVILEGES | TOKEN_ACCESS_MASK.TOKEN_QUERY, out var token))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        using (token)
        {
            if (!PInvoke.LookupPrivilegeValue(null, PInvoke.SE_SHUTDOWN_NAME, out LUID luid))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            var tp = new TOKEN_PRIVILEGES { PrivilegeCount = 1 };
            tp.Privileges[0] = new LUID_AND_ATTRIBUTES { Luid = luid, Attributes = TOKEN_PRIVILEGES_ATTRIBUTES.SE_PRIVILEGE_ENABLED };
            if (!PInvoke.AdjustTokenPrivileges((HANDLE)token.DangerousGetHandle(), false, &tp, 0, null, null))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }
}
