using System.Diagnostics;

namespace Pulse;

internal interface ISensorSource : IDisposable
{
    void Open();
    void Resume();
    HardwareTuning? Tuning { get; }
    object Read(bool safetyOnly = false);
}

// Single owner of the sensors and tuning session. UI callbacks receive
// snapshots only; all native reads, writes and resets run serially here.
internal sealed class MonitoringService(Action<object> snapshot, Action<TuningState> publish, Func<ISensorSource> create)
{
    readonly SemaphoreSlim wake = new(0,1);
    volatile bool paused, hidden;
    volatile int interval = 1000;
    string? requested;
    int refresh = 1;

    internal string? ExitWarning { get; private set; }
    internal bool Visible => !paused && !hidden;

    internal void Pause(bool value) { paused = value; Refresh(); }
    internal void Hide(bool value) { hidden = value; Refresh(); }
    internal void SetRate(int value) { interval = value; Refresh(); }
    internal void Refresh()
    {
        Interlocked.Exchange(ref refresh,1);
        Signal();
    }

    internal void Submit(string command)
    {
        Interlocked.Exchange(ref requested,command);
        Signal();
    }

    // One UI producer; signals can coalesce while a native read is in progress.
    void Signal()
    {
        if (wake.CurrentCount == 0) wake.Release();
    }

    internal async Task Run(CancellationToken token)
    {
        try
        {
            using var sensors = create();
            sensors.Open();
            try { await ReadLoop(sensors,token).ConfigureAwait(false); }
            finally
            {
                if (sensors.Tuning is {Active:true} session)
                {
                    var reset = session.Reset();
                    if (!reset.success) ExitWarning = reset.message;
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            if (token.IsCancellationRequested) return;
            string error = ExitWarning ?? "Не удалось запустить мониторинг. Перезапустите Pulse.";
            snapshot(new { error });
            publish(new([],new(),error,false));
        }
    }

    async Task ReadLoop(ISensorSource sensors,CancellationToken token)
    {
        long nextFull = 0, nextGuard = 0;
        bool discovered = false, previousVisible = Visible;
        while (!token.IsCancellationRequested)
        {
            long start = Environment.TickCount64;
            var command = Interlocked.Exchange(ref requested,null);
            bool visible = Visible;
            if (Interlocked.Exchange(ref refresh,0) != 0) nextFull = 0;
            if (visible && !previousVisible) sensors.Resume();
            previousVisible = visible;
            bool full = !discovered || (visible && start >= nextFull) ||
                command is not (null or "verify" or "reset");
            bool guard = sensors.Tuning?.NeedsProtection == true && start >= nextGuard;
            bool failed = false;
            if ((full || guard) && command != "reset")
            {
                try
                {
                    var data = sensors.Read(safetyOnly:!full);
                    if (full && visible && Visible) snapshot(data);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                    failed = true;
                    if (Visible) snapshot(new { error = "Ошибка чтения датчиков. Повторяем опрос…" });
                }
                if (full) nextFull = start + interval;
                nextGuard = start + 1000;
            }

            if (sensors.Tuning is { } tuning && !token.IsCancellationRequested)
            {
                if (!discovered) { publish(tuning.State()); discovered = true; }
                if (command == "reset") publish(tuning.Reset());
                else if ((full || guard) && tuning.Protect(failed) is { } alert) publish(alert);
                else if (command == "voltage-probe")
                    publish(failed || !Visible ? tuning.State("Нужен работающий мониторинг.",false) : tuning.ConnectVoltage());
                else if (command == "verify") publish(tuning.Verify());
                else if (command != null)
                    publish(failed ? tuning.State("Ошибка датчиков. Запрос отменён.",false) : tuning.Apply(command));
            }
            // No timer wakes a paused or hidden monitor without protected settings.
            long due = !discovered || visible ? nextFull : long.MaxValue;
            if (sensors.Tuning?.NeedsProtection == true) due = Math.Min(due,nextGuard);
            int delay = due == long.MaxValue ? Timeout.Infinite :
                (int)Math.Clamp(due-Environment.TickCount64,50,5000);
            await wake.WaitAsync(delay,token).ConfigureAwait(false);
        }
    }
}
