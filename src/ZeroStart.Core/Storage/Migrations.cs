namespace ZeroStart.Core.Storage;

public sealed record Migration(int Version, string Sql);

/// <summary>Migraciones de esquema en orden de versión. Las tareas posteriores agregan entradas al final.</summary>
public static class Migrations
{
    /// <summary>
    /// Tablas de archivos que vivían en zerostart.db hasta F4c (migración 4). Es también el SQL del mantenimiento:
    /// <see cref="UserDatabaseMaintenance"/> lo aplica en segundo plano y después hace VACUUM.
    /// </summary>
    public const string DropFilesTablesSql = """
        DROP TRIGGER IF EXISTS files_ai;
        DROP TRIGGER IF EXISTS files_ad;
        DROP TRIGGER IF EXISTS files_au;
        DROP TABLE IF EXISTS files_fts;
        DROP TABLE IF EXISTS files;
        DELETE FROM meta WHERE key IN ('gen', 'last_full_scan', 'signature');
        """;

    /// <summary>Migraciones de zerostart.db (datos del usuario: launches, clipboard).</summary>
    public static IReadOnlyList<Migration> All { get; } =
    [
        new(1, """
            CREATE TABLE launches (
                item_id TEXT NOT NULL,
                ts      INTEGER NOT NULL
            );
            CREATE INDEX idx_launches_item_ts ON launches(item_id, ts);
            CREATE INDEX idx_launches_ts ON launches(ts);
            """),

        // F7: índice de archivos. files_fts es una tabla FTS5 "external content" (trigram sin diacríticos: requiere
        // SQLite >= 3.45; el e_sqlite3 empaquetado es 3.53) mantenida con triggers. El UPDATE solo toca el FTS si
        // cambia el nombre (los UPSERT de un rescan no pagan reindexado). gen = generación de escaneo para el
        // mark-and-sweep. meta = pares clave/valor del indexador (último escaneo, firma de carpetas, generación).
        new(2, """
            CREATE TABLE files (
                id     INTEGER PRIMARY KEY,
                path   TEXT NOT NULL UNIQUE COLLATE NOCASE,
                name   TEXT NOT NULL,
                dir    TEXT NOT NULL,
                is_dir INTEGER NOT NULL,
                size   INTEGER,
                mtime  INTEGER,
                root   TEXT NOT NULL,
                gen    INTEGER NOT NULL DEFAULT 0
            );
            CREATE INDEX idx_files_root ON files(root, gen);
            CREATE VIRTUAL TABLE files_fts USING fts5(
                name, content='files', content_rowid='id', tokenize='trigram remove_diacritics 1');
            CREATE TRIGGER files_ai AFTER INSERT ON files BEGIN
                INSERT INTO files_fts(rowid, name) VALUES (new.id, new.name);
            END;
            CREATE TRIGGER files_ad AFTER DELETE ON files BEGIN
                INSERT INTO files_fts(files_fts, rowid, name) VALUES ('delete', old.id, old.name);
            END;
            CREATE TRIGGER files_au AFTER UPDATE ON files WHEN old.name IS NOT new.name BEGIN
                INSERT INTO files_fts(files_fts, rowid, name) VALUES ('delete', old.id, old.name);
                INSERT INTO files_fts(rowid, name) VALUES (new.id, new.name);
            END;
            CREATE TABLE meta (
                key   TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
            """),

        // F8: historial del portapapeles. text = texto, o las rutas separadas por \n en listas de archivos
        // (también es el destino de la búsqueda). hash UNIQUE = dedupe. Fechas en ms Unix UTC.
        new(3, """
            CREATE TABLE clipboard (
                id          INTEGER PRIMARY KEY,
                kind        INTEGER NOT NULL,
                text        TEXT,
                image_path  TEXT,
                width       INTEGER NOT NULL DEFAULT 0,
                height      INTEGER NOT NULL DEFAULT 0,
                hash        TEXT NOT NULL UNIQUE,
                source_app  TEXT,
                created     INTEGER NOT NULL,
                last_used   INTEGER NOT NULL,
                pinned      INTEGER NOT NULL DEFAULT 0
            );
            CREATE INDEX idx_clipboard_order ON clipboard(pinned DESC, last_used DESC);
            """),

        // F4c: el índice de archivos pasa a su propia base descartable (files.db, ver Files). Las tablas de la 2 se
        // quitan de zerostart.db. En una base nueva se crean y se borran al instante; en la real, el mantenimiento de
        // arranque ya la aplicó en segundo plano (con VACUUM) antes de que nadie abra conexiones.
        new(4, DropFilesTablesSql),
    ];

    /// <summary>Migraciones de files.db (índice de archivos, descartable).</summary>
    public static IReadOnlyList<Migration> Files { get; } =
    [
        // Mismo esquema que la migración 2 de zerostart.db: files + files_fts (FTS5 external content, trigram sin
        // diacríticos, requiere SQLite >= 3.45) con triggers, y meta = pares clave/valor del indexador (último
        // escaneo, firma, modo, generación). El UPDATE solo toca el FTS si cambia el nombre.
        new(1, """
            CREATE TABLE files (
                id     INTEGER PRIMARY KEY,
                path   TEXT NOT NULL UNIQUE COLLATE NOCASE,
                name   TEXT NOT NULL,
                dir    TEXT NOT NULL,
                is_dir INTEGER NOT NULL,
                size   INTEGER,
                mtime  INTEGER,
                root   TEXT NOT NULL,
                gen    INTEGER NOT NULL DEFAULT 0
            );
            CREATE INDEX idx_files_root ON files(root, gen);
            CREATE VIRTUAL TABLE files_fts USING fts5(
                name, content='files', content_rowid='id', tokenize='trigram remove_diacritics 1');
            CREATE TRIGGER files_ai AFTER INSERT ON files BEGIN
                INSERT INTO files_fts(rowid, name) VALUES (new.id, new.name);
            END;
            CREATE TRIGGER files_ad AFTER DELETE ON files BEGIN
                INSERT INTO files_fts(files_fts, rowid, name) VALUES ('delete', old.id, old.name);
            END;
            CREATE TRIGGER files_au AFTER UPDATE ON files WHEN old.name IS NOT new.name BEGIN
                INSERT INTO files_fts(files_fts, rowid, name) VALUES ('delete', old.id, old.name);
                INSERT INTO files_fts(rowid, name) VALUES (new.id, new.name);
            END;
            CREATE TABLE meta (
                key   TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
            """),
    ];
}
