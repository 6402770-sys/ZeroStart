using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;
using ZeroStart.Core.Commands;

namespace ZeroStart.Platform.Accessibility;

/// <summary>ISystemAnimations sobre SPI_GETCLIENTAREAANIMATION (0x1042) / SPI_SETCLIENTAREAANIMATION (0x1043).</summary>
public sealed class SystemAnimations : ISystemAnimations
{
    public bool Enabled
    {
        get
        {
            unsafe
            {
                int on = 1; // si la consulta falla, se asume activado (no molestar)
                bool ok = PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETCLIENTAREAANIMATION, 0, &on, 0);
                return !ok || on != 0;
            }
        }
    }

    public bool TryEnable()
    {
        try
        {
            unsafe
            {
                // pvParam lleva el valor (TRUE) directamente, no un puntero.
                return PInvoke.SystemParametersInfo(SYSTEM_PARAMETERS_INFO_ACTION.SPI_SETCLIENTAREAANIMATION, 0, (void*)1,
                    SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS.SPIF_UPDATEINIFILE | SYSTEM_PARAMETERS_INFO_UPDATE_FLAGS.SPIF_SENDCHANGE) && Enabled;
            }
        }
        catch { return false; }
    }
}
