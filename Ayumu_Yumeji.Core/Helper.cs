namespace Ayumu_Yumeji.Core;

internal static class Helper
{
    private static int _reclaimAsked;

    public static void ReclaimMemory() => Volatile.Write(ref _reclaimAsked, 1);

    public static void ReclaimWhenIdle(double rested)
    {
        if (rested < 1.5 || Interlocked.Exchange(ref _reclaimAsked, 0) == 0) return;
        System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
    }
}
