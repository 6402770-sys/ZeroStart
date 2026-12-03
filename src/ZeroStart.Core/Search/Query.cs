namespace ZeroStart.Core.Search;

/// <summary>Consulta parseada. Prefix es null si no hay prefijo (">", "/", "=", "cb ", "w ", "!").</summary>
public sealed record Query(string Text, string? Prefix = null);
