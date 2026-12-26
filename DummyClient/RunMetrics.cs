using System.Collections.Concurrent;
using System.Diagnostics;

namespace DummyClient;

internal sealed class OperationMetrics
{
    public ConcurrentQueue<double> Latencies { get; } = new();
    public ConcurrentDictionary<int, long> Statuses { get; } = new();
    public ConcurrentDictionary<string, long> Errors { get; } = new();
    public long Count => Latencies.Count;
    public long Failed => Errors.Values.Sum();
}

internal sealed class RunMetrics
{
    public ConcurrentDictionary<string, OperationMetrics> Operations { get; } = new();
    public ConcurrentDictionary<string, long> ScenarioErrors { get; } = new();
    private long activeRequests, peakRequests, activeClients, peakClients, startedClients, completed, failed;
    public long Completed => Interlocked.Read(ref completed);
    public long Failed => Interlocked.Read(ref failed);
    public long Started => Interlocked.Read(ref startedClients);
    public long Active => Interlocked.Read(ref activeClients);
    public long PeakClients => Interlocked.Read(ref peakClients);
    public long PeakRequests => Interlocked.Read(ref peakRequests);
    public long RequestCount => Operations.Values.Sum(x => x.Count);
    public long RequestFailures => Operations.Values.Sum(x => x.Failed);
    public TimeSpan Elapsed { get; set; }

    public void EnterRequest() => Peak(ref peakRequests, Interlocked.Increment(ref activeRequests));
    public void ExitRequest() => Interlocked.Decrement(ref activeRequests);
    public void StartClient()
    {
        Interlocked.Increment(ref startedClients);
        Peak(ref peakClients, Interlocked.Increment(ref activeClients));
    }
    public void FinishClient(Exception? error)
    {
        if (error is null) Interlocked.Increment(ref completed);
        else
        {
            Interlocked.Increment(ref failed);
            var reason = error is ApiFailure or InvariantFailure ? error.Message : error.GetType().Name;
            ScenarioErrors.AddOrUpdate(reason, 1, (_, count) => count + 1);
        }
        Interlocked.Decrement(ref activeClients);
    }
    public void Record(string operation, double milliseconds, int status, string? error)
    {
        var metric = Operations.GetOrAdd(operation, _ => new OperationMetrics());
        metric.Latencies.Enqueue(milliseconds);
        metric.Statuses.AddOrUpdate(status, 1, (_, count) => count + 1);
        if (error is not null) metric.Errors.AddOrUpdate(error, 1, (_, count) => count + 1);
    }
    private static void Peak(ref long peak, long current)
    {
        long previous;
        do { previous = Interlocked.Read(ref peak); if (current <= previous) return; }
        while (Interlocked.CompareExchange(ref peak, current, previous) != previous);
    }
    public static double Percentile(double[] sorted, double percentile) => sorted.Length == 0
        ? 0 : sorted[Math.Clamp((int)Math.Ceiling(sorted.Length * percentile) - 1, 0, sorted.Length - 1)];
}

internal sealed class ResourceMonitor(Process? database)
{
    public long PeakCombinedWorkingSet { get; private set; }
    public long PeakDatabaseWorkingSet { get; private set; }
    public long PeakManagedBytes { get; private set; }
    public double CombinedCpuPercent { get; private set; }
    public double DatabaseCpuPercent { get; private set; }
    public async Task RunAsync(CancellationToken ct)
    {
        using var current = Process.GetCurrentProcess();
        var started = Stopwatch.StartNew();
        var initialCpu = current.TotalProcessorTime;
        var initialDatabaseCpu = database?.TotalProcessorTime ?? TimeSpan.Zero;
        try
        {
            do
            {
                current.Refresh();
                database?.Refresh();
                PeakCombinedWorkingSet = Math.Max(PeakCombinedWorkingSet, current.WorkingSet64);
                PeakDatabaseWorkingSet = Math.Max(PeakDatabaseWorkingSet, database?.WorkingSet64 ?? 0);
                PeakManagedBytes = Math.Max(PeakManagedBytes, GC.GetTotalMemory(false));
                await Task.Delay(1000, ct);
            } while (true);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        current.Refresh();
        database?.Refresh();
        var divisor = Math.Max(started.Elapsed.TotalMilliseconds * Environment.ProcessorCount, 1);
        CombinedCpuPercent = (current.TotalProcessorTime - initialCpu).TotalMilliseconds / divisor * 100;
        DatabaseCpuPercent = ((database?.TotalProcessorTime ?? TimeSpan.Zero) - initialDatabaseCpu).TotalMilliseconds / divisor * 100;
    }
}
