using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using Wpf.Ui.Controls;
using ZeroStart.Core.Settings;
using ZeroStart.Platform.Windowing;

namespace ZeroStart.App.Onboarding;

/// <summary>
/// Primer arranque. "Empezar" y la X hacen lo mismo: guardan (tecla Win, iniciar con Windows, OnboardingDone) y cierran.
/// Quien la crea la suelta en Closed.
/// </summary>
public partial class OnboardingWindow : FluentWindow
{
    private readonly SettingsStore _store;
    private bool _committed;

    public OnboardingWindow(SettingsStore store)
    {
        _store = store;
        InitializeComponent();
        Icon = AppIcon.Load(32);
        Logo.Source = AppIcon.Load(48);
        WinKey.IsChecked = store.Current.General.WinKeyEnabled;
        Startup.IsChecked = store.Current.General.LaunchAtStartup;
        nint hwnd = new WindowInteropHelper(this).EnsureHandle();
        WindowCentering.CenterOnCursorMonitor(hwnd, Width, Height);
    }

    public IntPtr Handle => new WindowInteropHelper(this).Handle;

    private void Start_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_committed) return;
        _committed = true;
        bool win = WinKey.IsChecked == true, startup = Startup.IsChecked == true;
        _store.Update(s => s with { General = s.General with { WinKeyEnabled = win, LaunchAtStartup = startup, OnboardingDone = true } });
    }
}
