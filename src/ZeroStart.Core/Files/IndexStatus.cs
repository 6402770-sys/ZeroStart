namespace ZeroStart.Core.Files;

public enum IndexerState { Idle, Scanning, Paused }

/// <summary>Estado del indexador para la ventana de Settings. Durante un escaneo, IndexedCount es aproximado.</summary>
public readonly record struct IndexStatus(IndexerState State, long IndexedCount);
