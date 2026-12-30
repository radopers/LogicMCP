using System.Diagnostics;
namespace LogicMCP.Language;

public sealed class LimitException(string reason) : Exception(reason);

// One synchronous worker per request. Count cumulative managed allocations on
// this thread so the memory guard is independent of the timing of collections.
public sealed class Budget(int milliseconds = 10000, int memoryMiB = 256, CancellationToken token = default)
{
    readonly long start = Stopwatch.GetTimestamp();
    readonly long baseline = GC.GetAllocatedBytesForCurrentThread();
    readonly long bytes = Math.Min(memoryMiB, 1024) * 1048576L;
    public int TimeLimitMs { get; } = Math.Min(milliseconds, 300000);
    int steps;
    public void Tick()
    {
        if ((++steps & 255) == 0) Check();
    }
    public void Check(long reserve = 0)
    {
        token.ThrowIfCancellationRequested();
        if (Stopwatch.GetElapsedTime(start).TotalMilliseconds >= TimeLimitMs)
            throw new LimitException("time");
        if (GC.GetAllocatedBytesForCurrentThread() - baseline + reserve > bytes)
            throw new LimitException("memory");
    }
    public static int Bound(long size)
    {
        if (size is < 0 or > 2_000_000) throw new LimitException("expansion");
        return (int)size;
    }
}
