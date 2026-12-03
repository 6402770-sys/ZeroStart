using ZeroStart.Core.Apps;
using ZeroStart.Core.Commands;

namespace ZeroStart.App.Dev;

// TEMPORAL (T3): stubs sin efecto. T5 implementa IAppLauncher y T7 IPowerCommands.
public sealed class NoopPowerCommands : IPowerCommands
{
    public void Lock() { }
    public void Sleep() { }
    public void SignOut() { }
    public void Restart() { }
    public void Shutdown() { }
}

public sealed class NoopAppLauncher : IAppLauncher
{
    public Task LaunchAsync(AppEntry app, bool runAsAdmin = false) => Task.CompletedTask;
}
