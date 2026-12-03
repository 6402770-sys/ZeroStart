namespace ZeroStart.Core.Storage;

public sealed record Migration(int Version, string Sql);

/// <summary>Migraciones de esquema en orden de versión. Las tareas posteriores agregan entradas al final.</summary>
public static class Migrations
{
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
    ];
}
