namespace Ayumu_Yumeji.Lcf;

public static class Workers
{
    public static int Threads { get; set; }

    public static long Memory { get; set; } = 8L << 30;

    public static int Count => Threads > 0 ? Threads : Math.Max(1, Environment.ProcessorCount - 1);

    public static ParallelOptions Options(CancellationToken cancel = default) =>
        new() { CancellationToken = cancel, MaxDegreeOfParallelism = Count };

    private static int _running;
    private static long _collected;

    public static void Enter(CancellationToken cancel = default)
    {
        while (Memory > 0 && Volatile.Read(ref _running) > 0 && !cancel.IsCancellationRequested && GC.GetTotalMemory(false) > Memory)
        {
            long now = Environment.TickCount64, last = Interlocked.Read(ref _collected);
            if (now - last >= 1000 && Interlocked.CompareExchange(ref _collected, now, last) == last) GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: false);
            else Thread.Sleep(20);
        }
        Interlocked.Increment(ref _running);
    }

    public static void Leave() => Interlocked.Decrement(ref _running);
}
