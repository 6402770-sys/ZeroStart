using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.Shell.Common;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ZeroStart.Platform.Shell;

/// <summary>
/// El menú contextual REAL de Windows para un elemento (con las extensiones de terceros, por ejemplo NanaZip): se obtiene con
/// IShellFolder.GetUIObjectOf → IContextMenu, se arma con CreatePopupMenu + QueryContextMenu(CMF_NORMAL) y se muestra con
/// TrackPopupMenuEx(TPM_RETURNCMD). Todo en el hilo UI (STA), y las extensiones del shell recién se cargan acá, cuando el
/// usuario lo pide. El dueño del menú es la ventana que se pasa: su WndProc debe reenviar los mensajes a
/// <see cref="TryHandleMessage"/> mientras dure <see cref="Show"/> (submenús de dueño dibujado: IContextMenu2/3).
/// </summary>
public static unsafe class ShellContextMenu
{
    private const uint IdFirst = 1, IdLast = 0x7FFF;
    private const uint TpmLeftAlign = 0x0, TpmRightButton = 0x2, TpmBottomAlign = 0x20, TpmReturnCmd = 0x100;
    private const uint CmicMaskUnicode = 0x4000, CmicMaskPtInvoke = 0x20000000;

    // Solo hay un menú a la vez y siempre en el hilo UI.
    private static IContextMenu2* _cm2;
    private static IContextMenu3* _cm3;

    /// <summary>Hay un menú abierto.</summary>
    public static bool IsOpen => _cm2 is not null;

    /// <summary>
    /// Muestra el menú de <paramref name="path"/> con su esquina inferior izquierda en (x, y) de pantalla (px). Bloquea con el
    /// bucle modal del menú. Devuelve true si el usuario eligió un comando (y se ejecutó); false si lo cerró sin elegir.
    /// </summary>
    public static bool Show(nint owner, string path, int x, int y)
    {
        ITEMIDLIST* full = null;
        IShellFolder* folder = null;
        IContextMenu* cm = null;
        HMENU menu = default;
        try
        {
            PInvoke.SHParseDisplayName(path, null, out full, 0, out _).ThrowOnFailure();
            ITEMIDLIST* child = null;
            Guid iidFolder = IShellFolder.IID_Guid;
            void* pFolder = null;
            PInvoke.SHBindToParent(full, &iidFolder, &pFolder, &child).ThrowOnFailure();
            folder = (IShellFolder*)pFolder;

            Guid iidCm = IContextMenu.IID_Guid;
            void* pCm = null;
            folder->GetUIObjectOf(new HWND(owner), 1, &child, &iidCm, null, &pCm);
            cm = (IContextMenu*)pCm;

            menu = PInvoke.CreatePopupMenu();
            if (menu.IsNull) return false;
            cm->QueryContextMenu(menu, 0, IdFirst, IdLast, 0 /* CMF_NORMAL */);

            IContextMenu2* cm2 = null;
            IContextMenu3* cm3 = null;
            cm->QueryInterface(out cm3);
            cm->QueryInterface(out cm2);
            _cm2 = cm2;
            _cm3 = cm3;
            int cmd;
            try
            {
                PInvoke.SetForegroundWindow(new HWND(owner));
                cmd = PInvoke.TrackPopupMenuEx(menu,
                    TpmReturnCmd | TpmRightButton | TpmLeftAlign | TpmBottomAlign,
                    x, y, new HWND(owner), null).Value;
            }
            finally
            {
                _cm2 = null;
                _cm3 = null;
                if (cm3 is not null) cm3->Release();
                if (cm2 is not null) cm2->Release();
            }
            if (cmd < (int)IdFirst) return false;

            var info = new CMINVOKECOMMANDINFOEX
            {
                cbSize = (uint)sizeof(CMINVOKECOMMANDINFOEX),
                fMask = CmicMaskUnicode | CmicMaskPtInvoke,
                hwnd = new HWND(owner),
                lpVerb = (PCSTR)(byte*)(nint)(cmd - (int)IdFirst),
                lpVerbW = (PCWSTR)(char*)(nint)(cmd - (int)IdFirst),
                nShow = 1, // SW_SHOWNORMAL
                ptInvoke = new System.Drawing.Point(x, y),
            };
            cm->InvokeCommand((CMINVOKECOMMANDINFO*)&info);
            return true;
        }
        catch (COMException ex)
        {
            System.Diagnostics.Debug.WriteLine("ShellContextMenu: " + ex.Message);
            return false;
        }
        finally
        {
            if (!menu.IsNull) PInvoke.DestroyMenu(menu);
            if (cm is not null) cm->Release();
            if (folder is not null) folder->Release();
            if (full is not null) PInvoke.CoTaskMemFree(full);
        }
    }

    /// <summary>Reenvía a las extensiones los mensajes de los submenús de dueño dibujado. true = lo manejó (usar <paramref name="result"/>).</summary>
    public static bool TryHandleMessage(uint msg, nint wParam, nint lParam, out nint result)
    {
        result = 0;
        if (_cm2 is null) return false;
        switch (msg)
        {
            case PInvoke.WM_INITMENUPOPUP:
            case PInvoke.WM_DRAWITEM:
            case PInvoke.WM_MEASUREITEM:
            case PInvoke.WM_MENUCHAR:
                break;
            default:
                return false;
        }
        try
        {
            LRESULT lr = default;
            if (_cm3 is not null) _cm3->HandleMenuMsg2(msg, new WPARAM((nuint)wParam), new LPARAM(lParam), &lr);
            else if (msg != PInvoke.WM_MENUCHAR) _cm2->HandleMenuMsg(msg, new WPARAM((nuint)wParam), new LPARAM(lParam));
            else return false;
            result = msg is PInvoke.WM_DRAWITEM or PInvoke.WM_MEASUREITEM ? 1 : lr.Value;
            return true;
        }
        catch (COMException) { return false; }
    }
}
