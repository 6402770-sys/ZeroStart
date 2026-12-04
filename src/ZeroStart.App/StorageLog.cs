using System.Globalization;
using System.IO;
using ZeroStart.Core;

namespace ZeroStart.App;

/// <summary>
/// Una línea por evento de almacenamiento (corrupción, rescate, migración) en %LOCALAPPDATA%\ZeroStart\storage.log.
/// Escribe solo cuando pasa algo (nunca en reposo); si pasa de 64 KB conserva la mitad final.
/// </summary>
internal static class StorageLog
{
    private const long MaxBytes = 64 * 1024;
    private static readonly object Gate = new();

    public static void Write(string line)
    {
        System.Diagnostics.Debug.WriteLine("[storage] " + line);
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.Root);
                var fi = new FileInfo(AppPaths.StorageLogFile);
                if (fi.Exists && fi.Length > MaxBytes)
                {
                    var keep = File.ReadAllLines(AppPaths.StorageLogFile).TakeLast(100);
                    File.WriteAllLines(AppPaths.StorageLogFile, keep);
                }
                File.AppendAllText(AppPaths.StorageLogFile,
                    $"{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} {line}{Environment.NewLine}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // el log nunca rompe la app
        }
    }
}
