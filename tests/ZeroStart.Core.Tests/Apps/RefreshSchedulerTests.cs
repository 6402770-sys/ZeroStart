using FluentAssertions;
using ZeroStart.Core.Apps;

namespace ZeroStart.Core.Tests.Apps;

public class RefreshSchedulerTests
{
    private sealed class FakeTimer(Action callback) : IOneShotTimer
    {
        public TimeSpan? Due { get; private set; }
        public int ArmCount { get; private set; }
        public bool Disposed { get; private set; }
        public void Arm(TimeSpan due) { Due = due; ArmCount++; }
        public void Dispose() => Disposed = true;
        /// <summary>Simula que venció el temporizador (consume el disparo programado).</summary>
        public void Fire() { Due = null; callback(); }
    }

    /// <summary>Refresco controlable: cada llamada espera a que el test lo libere.</summary>
    private sealed class FakeRefresh
    {
        private readonly List<TaskCompletionSource> _gates = [];
        private int _running;
        public int Calls { get; private set; }
        public int MaxParallel { get; private set; }
        public bool AutoComplete { get; set; }
        public Exception? ThrowNext { get; set; }

        public Task Run()
        {
            Calls++;
            MaxParallel = Math.Max(MaxParallel, Interlocked.Increment(ref _running));
            if (ThrowNext is { } ex) { ThrowNext = null; Interlocked.Decrement(ref _running); throw ex; }
            if (AutoComplete) { Interlocked.Decrement(ref _running); return Task.CompletedTask; }
            var g = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _gates.Add(g);
            return g.Task.ContinueWith(_ => Interlocked.Decrement(ref _running), TaskScheduler.Default);
        }

        public void CompleteOne() { var g = _gates[0]; _gates.RemoveAt(0); g.SetResult(); }
        public int Waiting => _gates.Count;
    }

    private long _now;
    private FakeTimer _timer = null!;

    private RefreshScheduler Make(FakeRefresh refresh, Action<Exception>? onError = null) =>
        new(refresh.Run, onError, timerFactory: cb => _timer = new FakeTimer(cb), nowMs: () => _now);

    private static async Task Eventually(Func<bool> cond)
    {
        for (int i = 0; i < 200 && !cond(); i++) await Task.Delay(10);
        cond().Should().BeTrue();
    }

    [Fact]
    public async Task RefreshNow_RunsOnceAndFinishes()
    {
        var r = new FakeRefresh { AutoComplete = true };
        using var s = Make(r);
        await s.RefreshNow();
        r.Calls.Should().Be(1);
        s.IsRunning.Should().BeFalse();
        await s.RefreshNow();
        r.Calls.Should().Be(2);
    }

    [Fact]
    public async Task RefreshDuringRefresh_IsNotLost_AndNeverRunsInParallel()
    {
        var r = new FakeRefresh();
        using var s = Make(r);
        var first = s.RefreshNow();
        r.Calls.Should().Be(1);

        var second = s.RefreshNow(); // llega con otro en curso
        s.HasPending.Should().BeTrue();
        r.Calls.Should().Be(1, "no corre en paralelo");

        r.CompleteOne();
        await Eventually(() => r.Calls == 2);
        second.IsCompleted.Should().BeFalse("el pedido se cubre con el refresco que sigue, no con el actual");
        s.HasPending.Should().BeFalse();

        r.CompleteOne();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5));
        r.Calls.Should().Be(2);
        r.MaxParallel.Should().Be(1);
        s.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task ManyRequestsDuringOneRefresh_CollapseIntoOneExtraRun()
    {
        var r = new FakeRefresh();
        using var s = Make(r);
        var first = s.RefreshNow();
        var extra = Enumerable.Range(0, 5).Select(_ => s.RefreshNow()).ToArray();

        r.CompleteOne();
        await Eventually(() => r.Calls == 2);
        r.CompleteOne();
        await Task.WhenAll(extra.Append(first)).WaitAsync(TimeSpan.FromSeconds(5));
        r.Calls.Should().Be(2);
        r.MaxParallel.Should().Be(1);
    }

    [Fact]
    public async Task RequestMadeDuringTheFollowUpRun_GetsAnotherRun()
    {
        var r = new FakeRefresh();
        using var s = Make(r);
        _ = s.RefreshNow();
        _ = s.RefreshNow();
        r.CompleteOne();
        await Eventually(() => r.Calls == 2);
        _ = s.RefreshNow(); // durante el refresco de seguimiento
        r.CompleteOne();
        await Eventually(() => r.Calls == 3);
        r.CompleteOne();
        await Eventually(() => !s.IsRunning);
        r.Calls.Should().Be(3);
    }

    [Fact]
    public void NoEvents_NoTimerIsArmed()
    {
        var r = new FakeRefresh { AutoComplete = true };
        using var s = Make(r);
        s.RefreshNow();
        _timer.ArmCount.Should().Be(0, "en reposo no hay temporizador");
        _timer.Due.Should().BeNull();
    }

    [Fact]
    public async Task Notify_RefreshesAt2s_Then5s_Then15s_FromTheLastEvent()
    {
        var r = new FakeRefresh { AutoComplete = true };
        using var s = Make(r);

        _now = 1_000;
        s.Notify();
        _timer.Due.Should().Be(TimeSpan.FromSeconds(2));

        _now = 3_000; // vence el primero
        _timer.Fire();
        await Eventually(() => r.Calls == 1);
        _timer.Due.Should().Be(TimeSpan.FromSeconds(3), "5 s desde el evento = 3 s más");

        _now = 6_000;
        _timer.Fire();
        await Eventually(() => r.Calls == 2);
        _timer.Due.Should().Be(TimeSpan.FromSeconds(10), "15 s desde el evento = 10 s más");

        _now = 16_000;
        _timer.Fire();
        await Eventually(() => r.Calls == 3);
        _timer.Due.Should().BeNull("terminó la secuencia: sin más disparos");
    }

    [Fact]
    public async Task NewEvent_RestartsTheSequence_AndDebouncesBursts()
    {
        var r = new FakeRefresh { AutoComplete = true };
        using var s = Make(r);
        for (long t = 0; t < 1_000; t += 100) { _now = t; s.Notify(); }
        _timer.Due.Should().Be(TimeSpan.FromSeconds(2), "cada evento re-arma 2 s desde sí mismo");
        r.Calls.Should().Be(0);

        _now = 2_900; _timer.Fire();                 // 2 s tras el último evento (900 ms)
        await Eventually(() => r.Calls == 1);
        _timer.Due.Should().Be(TimeSpan.FromMilliseconds(5_000 - 2_000), "5 s desde el último evento (900 ms)");

        _now = 3_500; s.Notify();                    // evento tardío: reinicia
        _timer.Due.Should().Be(TimeSpan.FromSeconds(2));
        _now = 5_500; _timer.Fire();
        await Eventually(() => r.Calls == 2);
        _timer.Due.Should().Be(TimeSpan.FromSeconds(3));
    }

    [Fact]
    public async Task TimerFiringWhileRefreshing_IsNotLost()
    {
        var r = new FakeRefresh();
        using var s = Make(r);
        var running = s.RefreshNow();
        s.Notify();
        _timer.Fire(); // el refresco del temporizador llega mientras corre el inicial
        s.HasPending.Should().BeTrue();

        r.CompleteOne();
        await Eventually(() => r.Calls == 2);
        r.CompleteOne();
        await running.WaitAsync(TimeSpan.FromSeconds(5));
        r.Calls.Should().Be(2);
        r.MaxParallel.Should().Be(1);
    }

    [Fact]
    public async Task FailingRefresh_IsReported_AndSchedulerKeepsWorking()
    {
        var r = new FakeRefresh { AutoComplete = true, ThrowNext = new InvalidOperationException("boom") };
        var errors = new List<Exception>();
        using var s = Make(r, errors.Add);

        await s.RefreshNow();
        errors.Should().ContainSingle().Which.Message.Should().Be("boom");
        s.IsRunning.Should().BeFalse();

        await s.RefreshNow();
        r.Calls.Should().Be(2);
    }

    [Fact]
    public async Task Dispose_StopsEverything_AndReleasesWaiters()
    {
        var r = new FakeRefresh();
        var s = Make(r);
        var first = s.RefreshNow();
        var waiter = s.RefreshNow();

        s.Dispose();
        _timer.Disposed.Should().BeTrue();
        await waiter.WaitAsync(TimeSpan.FromSeconds(5));

        s.Notify();
        _timer.ArmCount.Should().Be(0);
        await s.RefreshNow();
        r.CompleteOne();
        await first.WaitAsync(TimeSpan.FromSeconds(5));
        r.Calls.Should().Be(1, "tras Dispose no se encolan ni arrancan refrescos");
    }

    [Fact]
    public void RealTimer_Notify_FiresARefresh()
    {
        // Integración mínima con System.Threading.Timer real y offsets cortos.
        var done = new ManualResetEventSlim();
        int calls = 0;
        using var s = new RefreshScheduler(() => { Interlocked.Increment(ref calls); done.Set(); return Task.CompletedTask; },
            offsets: [TimeSpan.FromMilliseconds(50)]);
        s.Notify();
        done.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
        calls.Should().Be(1);
    }
}
