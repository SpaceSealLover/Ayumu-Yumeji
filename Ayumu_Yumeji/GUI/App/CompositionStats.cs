using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Ayumu_Yumeji.GUI;

// Wraps DCompositionGetStatistics, which only Windows 11 has. Open returns null elsewhere.
[SupportedOSPlatform("windows")]
internal sealed unsafe class CompositionStats
{
    private const int CompletedFrame = 2, Lag = 4, MaxTargets = 16;

    private const ulong MaxBehind = 64;

    private static readonly delegate* unmanaged[Stdcall]<int, ulong*, int> GetFrameId;
    private static readonly delegate* unmanaged[Stdcall]<ulong, FrameStats*, uint, TargetId*, uint*, int> GetStatistics;
    private static readonly delegate* unmanaged[Stdcall]<ulong, TargetId*, TargetStats*, int> GetTargetStatistics;

    static CompositionStats()
    {
        if (!NativeLibrary.TryLoad("dcomp.dll", out nint dll)) return;
        if (!NativeLibrary.TryGetExport(dll, "DCompositionGetFrameId", out nint frameId) ||
            !NativeLibrary.TryGetExport(dll, "DCompositionGetStatistics", out nint statistics) ||
            !NativeLibrary.TryGetExport(dll, "DCompositionGetTargetStatistics", out nint target))
            return;
        GetFrameId = (delegate* unmanaged[Stdcall]<int, ulong*, int>)frameId;
        GetStatistics = (delegate* unmanaged[Stdcall]<ulong, FrameStats*, uint, TargetId*, uint*, int>)statistics;
        GetTargetStatistics = (delegate* unmanaged[Stdcall]<ulong, TargetId*, TargetStats*, int>)target;
    }

    private readonly uint _luidLow, _source;
    private readonly int _luidHigh;
    private readonly CutOffFit _fit = new();
    private ulong _read;

    private CompositionStats(uint luidLow, int luidHigh, uint source) => (_luidLow, _luidHigh, _source) = (luidLow, luidHigh, source);

    public static CompositionStats? Open(uint luidLow, int luidHigh, uint source) =>
        GetFrameId == null ? null : new CompositionStats(luidLow, luidHigh, source);

    public double CutOff => _fit.CutOff / Stopwatch.Frequency;

    public void Read(long lastTick, double tickPeriod)
    {
        ulong newest;
        if (tickPeriod <= 0 || GetFrameId(CompletedFrame, &newest) != 0 || newest <= Lag) return;
        ulong upTo = newest - Lag;
        if (_read == 0 || upTo - _read > MaxBehind) _read = upTo - Math.Min(upTo, MaxBehind);
        var ids = stackalloc TargetId[MaxTargets];
        for (ulong f = _read + 1; f <= upTo; f++)
        {
            FrameStats frame;
            uint count = 0;
            if (GetStatistics(f, &frame, MaxTargets, ids, &count) != 0) continue;
            TargetId* target = null;
            for (uint i = 0; target == null && i < Math.Min(count, MaxTargets); i++)
                if (ids[i].DisplayAdapterLow == _luidLow && ids[i].DisplayAdapterHigh == _luidHigh && ids[i].Source == _source)
                    target = &ids[i];
            if (target == null) continue;
            TargetStats shown;
            if (GetTargetStatistics(f, target, &shown) != 0) continue;
            if (shown.PresentTime != 0 && shown.CompletedTime == 0) continue;
            long start = (long)frame.StartTime;
            long tick = lastTick + (long)(Math.Floor((start - lastTick) / tickPeriod + 0.25) * tickPeriod);
            _fit.Add(tick, shown.PresentTime != 0 ? (long)shown.CompletedTime : 0);
        }
        _read = upTo;
    }

    public void Skip()
    {
        ulong newest;
        if (GetFrameId(CompletedFrame, &newest) == 0 && newest > Lag) _read = newest - Lag;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TargetId
    {
        public uint DisplayAdapterLow;
        public int DisplayAdapterHigh;
        public uint RenderAdapterLow;
        public int RenderAdapterHigh;
        public uint Source, Target, UniqueId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FrameStats
    {
        public ulong StartTime, TargetTime, FramePeriod;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TargetStats
    {
        public uint OutstandingPresents;
        public ulong PresentTime, VBlankDuration;
        public uint PresentedCount, PresentedRefreshCount, PresentedVirtualRefreshCount;
        public ulong PresentedTime;
        public uint CompletedCount, CompletedRefreshCount, CompletedVirtualRefreshCount;
        public ulong CompletedTime;
    }
}
