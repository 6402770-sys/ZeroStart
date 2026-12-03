#if DEBUG
using ZeroStart.Core.Commands;

namespace ZeroStart.App;

/// <summary>Solo Debug: con la variable de entorno ZS_NOPOWER=1 los comandos de energía no hacen nada (pruebas en vivo seguras).</summary>
internal sealed class NoPowerCommands : IPowerCommands
{
    public bool CanHibernate => true;
    public void Lock() { }
    public void Sleep() { }
    public void Hibernate() { }
    public void SignOut() { }
    public void Restart() { System.Diagnostics.Debug.WriteLine("NoPower: Restart"); System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "zs-nopower.log"), "Restart\n"); }
    public void Shutdown() { }
    public void EmptyRecycleBin() { }
}
#endif
