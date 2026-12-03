using Microsoft.Data.Sqlite;
using ZeroStart.Core.Clipboard;
using ZeroStart.Core.Settings;
using ZeroStart.Core.Storage;

namespace ZeroStart.Core.Tests.Clipboard;

/// <summary>Base temporal (nunca AppData\ZeroStart) con reloj controlable.</summary>
public abstract class ClipboardTestBase : IDisposable
{
    protected string Tmp { get; } = Path.Combine(Path.GetTempPath(), "zs-clip-" + Guid.NewGuid().ToString("N"));
    protected Database Db { get; }
    protected ClipboardSettings Settings { get; } = new();
    protected DateTimeOffset Now { get; set; } = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
    protected ClipboardStore Store { get; }

    protected ClipboardTestBase()
    {
        Directory.CreateDirectory(Tmp);
        Db = new Database(Path.Combine(Tmp, "test.db"));
        Store = new ClipboardStore(Db, () => Settings, Path.Combine(Tmp, "img"), () => Now);
        Directory.CreateDirectory(Store.ImagesDir);
    }

    protected ClipboardEntry AddText(string text, string? app = "notepad.exe") =>
        Store.Add(NewClipboardEntry.ForText(text, "h:" + text, app));

    protected ClipboardEntry AddImage(string hash, int w = 10, int h = 20)
    {
        string path = Store.ImagePathFor(hash);
        File.WriteAllBytes(path, [1, 2, 3]);
        return Store.Add(NewClipboardEntry.ForImage(path, w, h, hash, "snip.exe"));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        for (int i = 0; i < 5; i++)
        {
            try { Directory.Delete(Tmp, true); break; } catch { Thread.Sleep(100); }
        }
    }
}
