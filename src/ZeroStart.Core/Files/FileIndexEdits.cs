using Microsoft.Data.Sqlite;

namespace ZeroStart.Core.Files;

/// <summary>
/// Ediciones puntuales del índice (files.db) tras renombrar o eliminar desde el panel, sin esperar al watcher: las raíces de
/// Programas y del modo Completo no tienen watcher. Todo es mejor esfuerzo: si el índice no está o falla, se ignora.
/// </summary>
public static class FileIndexEdits
{
    /// <summary>Cambia la ruta (y el nombre) de la fila y, si es carpeta, la de todo lo que cuelga de ella.</summary>
    public static void Rename(FilesDatabase db, string oldPath, string newPath, bool isDir)
    {
        try
        {
            using var conn = db.Open();
            using var tx = conn.BeginTransaction();
            string newName = Path.GetFileName(newPath);
            string newDir = Path.GetDirectoryName(newPath) ?? "";

            if (isDir)
            {
                // Hijos primero (la ruta vieja del padre sigue sirviendo para el rango). dir de los hijos = prefijo nuevo + resto.
                using var kids = conn.CreateCommand();
                kids.Transaction = tx;
                kids.CommandText =
                    "UPDATE files SET path = $np || substr(path, $len), " +
                    "dir = CASE WHEN dir = $op COLLATE NOCASE THEN $np ELSE $np || substr(dir, $len) END " +
                    "WHERE path > $lo AND path < $hi";
                kids.Parameters.AddWithValue("$np", newPath);
                kids.Parameters.AddWithValue("$op", oldPath);
                kids.Parameters.AddWithValue("$len", oldPath.Length + 1);
                kids.Parameters.AddWithValue("$lo", oldPath + "\\");
                kids.Parameters.AddWithValue("$hi", oldPath + "]"); // ']' viene justo después de '\' (como en FileIndexer)
                kids.ExecuteNonQuery();
            }

            using var self = conn.CreateCommand();
            self.Transaction = tx;
            self.CommandText = "UPDATE files SET path = $np, name = $nn, dir = $nd WHERE path = $op";
            self.Parameters.AddWithValue("$np", newPath);
            self.Parameters.AddWithValue("$nn", newName);
            self.Parameters.AddWithValue("$nd", newDir);
            self.Parameters.AddWithValue("$op", oldPath);
            self.ExecuteNonQuery();
            tx.Commit();
        }
        catch (Exception ex) when (ex is SqliteException or IndexUnavailableException)
        {
            System.Diagnostics.Debug.WriteLine("FileIndexEdits.Rename: " + ex.Message);
        }
    }

    /// <summary>Saca la ruta (y, si es carpeta, todo lo que cuelga de ella) del índice.</summary>
    public static void Remove(FilesDatabase db, string path)
    {
        try
        {
            using var conn = db.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM files WHERE path = $p OR (path > $lo AND path < $hi)";
            cmd.Parameters.AddWithValue("$p", path);
            cmd.Parameters.AddWithValue("$lo", path + "\\");
            cmd.Parameters.AddWithValue("$hi", path + "]");
            cmd.ExecuteNonQuery();
        }
        catch (Exception ex) when (ex is SqliteException or IndexUnavailableException)
        {
            System.Diagnostics.Debug.WriteLine("FileIndexEdits.Remove: " + ex.Message);
        }
    }
}
