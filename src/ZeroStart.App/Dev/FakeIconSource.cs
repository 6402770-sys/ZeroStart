using ZeroStart.Core.Icons;
using ZeroStart.Core.Search;

namespace ZeroStart.App.Dev;

// TEMPORAL (T3): sin íconos reales hasta que T5 implemente IIconSource en Platform.
public sealed class FakeIconSource : IIconSource
{
    public ValueTask<string?> GetPngPathAsync(IconRef icon, int sizePx, CancellationToken ct) => new((string?)null);
}
