using Microsoft.Extensions.DependencyInjection;
using ZeroStart.Core.Search;
using ZeroStart.Core.Storage;

namespace ZeroStart.App;

public sealed record Backend(FrecencyStore Frecency, ISearchEngine Engine);

/// <summary>Crea FrecencyStore (carga SQLite) y SearchEngine en un hilo del pool al arrancar; la UI espera <see cref="Ready"/> perezosamente.</summary>
public sealed class BackendLoader
{
    public Task<Backend> Ready { get; }

    public BackendLoader(IServiceProvider sp)
    {
        Ready = Task.Run(() =>
        {
            var frecency = new FrecencyStore(sp.GetRequiredService<Database>(),
                onError: ex => System.Diagnostics.Debug.WriteLine("Frecency: " + ex));
            var engine = new SearchEngine(sp.GetServices<ISearchProvider>(), frecency,
                (p, ex) => System.Diagnostics.Debug.WriteLine($"Provider {p}: {ex}"));
            return new Backend(frecency, engine);
        });
    }
}
