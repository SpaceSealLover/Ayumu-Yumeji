using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Hexa.NET.SDL3;

namespace Ayumu_Yumeji.GUI;

internal sealed unsafe partial class DisplayVBlank : IDisposable
{
    private const uint MonitorDefaultToNearest = 2;

    private static readonly long RetryTicks = Stopwatch.Frequency * 2;

    private static int _running;

    private Waiter? _waiter;
    private string _device = "";
    private SDLWindowPtr _window;
    private long _retryAt;

    private string _failed = "";
    private double _failedHz;

    private long _handOverAt;

    public long ShowAt { get; private set; }

    public string Device => _device;
    public double RefreshHz { get; private set; }
    public int Top { get; private set; }
    public int Height { get; private set; }

    public double CutOffMs => _waiter?.CutOffMs ?? double.NaN;

    public int Divider => _waiter?.Divider ?? 1;
    public double FrameCostMs { get; private set; }

    private readonly long[] _costs = new long[64], _ordered = new long[64];
    private int _costCount, _costNext;
    private const int Spikes = 15;

    public void Drawn(long ticks)
    {
        var ordered = _ordered.AsSpan(0, _costCount);
        if (_costCount == _costs.Length)
        {
            int gone = ordered.BinarySearch(_costs[_costNext]);
            ordered[(gone + 1)..].CopyTo(ordered[gone..]);
            ordered = ordered[..^1];
        }
        _costs[_costNext] = ticks;
        _costNext = (_costNext + 1) % _costs.Length;
        int at = ordered.BinarySearch(ticks);
        if (at < 0) at = ~at;
        _costCount = ordered.Length + 1;
        ordered = _ordered.AsSpan(0, _costCount);
        ordered[at..^1].CopyTo(ordered[(at + 1)..]);
        ordered[at] = ticks;
        if (_costCount <= Spikes) return;
        double seconds = ordered[_costCount - 1 - Spikes] / (double)Stopwatch.Frequency;
        FrameCostMs = seconds * 1000;
        _waiter?.NoteCost(seconds);
    }

    // Follows the display holding most of the window, as Windows decides it. SDL only switches at 80%, so while the window
    // straddles two displays it can report either one. Returns false when the display has no vblank, as over Remote Desktop.
    public bool Follow(SDLWindowPtr window)
    {
        _window = window;
        if (!OperatingSystem.IsWindows())
        {
            uint display = SDL.GetDisplayForWindow(window);
            SDLRect bounds = default;
            if (display != 0 && SDL.GetDisplayBounds(display, &bounds))
                (Top, Height) = (bounds.Y, bounds.H);
            SDLDisplayMode* mode = display != 0 ? SDL.GetCurrentDisplayMode(display) : null;
            double rate = mode != null ? mode->RefreshRate : 0;
            RefreshHz = rate is >= 1 and <= 100_000 ? rate : 60;
            _device = display != 0 ? SDL.GetDisplayNameS(display) ?? "" : "";
            return false;
        }
        long now = Stopwatch.GetTimestamp();
        nint hwnd = (nint)SDL.GetPointerProperty(SDL.GetWindowProperties(window),
                                                 SDL.SDL_PROP_WINDOW_WIN32_HWND_POINTER, null);
        var info = new MonitorInfoEx { Size = (uint)sizeof(MonitorInfoEx) };
        if (hwnd == 0 || !GetMonitorInfoW(MonitorFromWindow(hwnd, MonitorDefaultToNearest), &info))
        {
            Stop();
            _retryAt = now + RetryTicks;
            return false;
        }
        (Top, Height) = (info.MonitorTop, info.MonitorBottom - info.MonitorTop);
        double hz = ModeHz(info);
        var name = new ReadOnlySpan<char>(info.Device, 32);
        if (name.IndexOf('\0') is int end and >= 0) name = name[..end];
        if (name.SequenceEqual(_device) && hz == RefreshHz)
        {
            if (_waiter is { Failed: false }) return true;
            (_failed, _failedHz) = (_device, hz);
        }
        if (name.SequenceEqual(_failed) && hz == _failedHz && now < _retryAt) return false;
        _retryAt = now + RetryTicks;
        Stop();
        RefreshHz = hz;
        nint dc = CreateDCW(info.Device, info.Device, null, 0);
        int status = -1;
        var open = new OpenAdapterFromHdc { Dc = dc };
        if (dc != 0)
        {
            status = D3DKMTOpenAdapterFromHdc(&open);
            DeleteDC(dc);
        }
        if (status != 0)
        {
            if (!name.SequenceEqual(_failed)) _failed = name.ToString();
            _failedHz = hz;
            return false;
        }
        _waiter = new Waiter(open.Adapter, open.LuidLow, open.LuidHigh, open.Source, hz);
        _device = name.ToString();
        return true;
    }

    private static double ModeHz(in MonitorInfoEx info)
    {
        var middle = new SDLPoint { X = (info.MonitorLeft + info.MonitorRight) / 2, Y = (info.MonitorTop + info.MonitorBottom) / 2 };
        SDLDisplayMode* mode = SDL.GetCurrentDisplayMode(SDL.GetDisplayForPoint(in middle));
        double hz = mode != null ? mode->RefreshRate : 0;
        return hz is >= 1 and <= 100_000 ? hz : 60;
    }

    public static double CompositorHz() =>
        OperatingSystem.IsWindows() && CompositorTiming(out var timing) ? Stopwatch.Frequency / (double)timing.RefreshPeriod : 0;

    private static bool CompositorTiming(out DwmTimingInfo timing)
    {
        var info = new DwmTimingInfo { Size = (uint)sizeof(DwmTimingInfo) };
        bool known = DwmGetCompositionTimingInfo(0, &info) == 0 && info.RefreshPeriod != 0;
        timing = info;
        return known;
    }

    public bool Wait(int timeoutMs)
    {
        _handOverAt = 0;
        ShowAt = 0;
        if (!OperatingSystem.IsWindows()) return false;
        if (_waiter is { Failed: false } waiter)
        {
            for (int divider = waiter.Divider, waited = 0; ; divider = waiter.Divider)
            {
                int timeout = RefreshHz >= 1 ? (int)Math.Max(timeoutMs, Math.Min(3000.0 * divider / RefreshHz, 60_000)) : timeoutMs;
                if (waiter.Blank.WaitOne(timeout - waited))
                {
                    if (waiter.Failed) return false;
                    (_handOverAt, ShowAt) = waiter.Planned;
                    return true;
                }
                if (waiter.Divider <= divider) break;
                waited = timeout;
            }
            if (Volatile.Read(ref _running) <= 1)
            {
                _device = "";
                Follow(_window);
            }
            return false;
        }
        if (_window.Handle != null && Stopwatch.GetTimestamp() >= _retryAt)
            Follow(_window);
        return false;
    }

    public ulong UntilHandOver()
    {
        long left = _handOverAt - Stopwatch.GetTimestamp();
        _handOverAt = 0;
        return left > 0 ? (ulong)(left * (1e9 / Stopwatch.Frequency)) : 0;
    }

    public void Dispose() => Stop();

    private void Stop()
    {
        _waiter?.Stop();
        _waiter = null;
        _device = "";
    }


    private sealed class Waiter
    {
        public readonly AutoResetEvent Blank = new(false);
        public volatile bool Failed;
        private volatile bool _stopped;

        private readonly Lock _plan = new();
        private long _handOverAt, _showAt;

        public (long HandOverAt, long ShowAt) Planned
        {
            get
            {
                lock (_plan) return (_handOverAt, _showAt);
            }
        }

        private int _released;

        private double _cutOffMs = double.NaN;
        public double CutOffMs => Volatile.Read(ref _cutOffMs);

        private volatile int _divider = 1;
        private double _cost;
        public int Divider => _divider;
        public void NoteCost(double seconds) => Volatile.Write(ref _cost, seconds);

        public Waiter(uint adapter, uint luidLow, int luidHigh, uint source, double refreshHz)
        {
            Interlocked.Increment(ref _running);
            new Thread(() => Run(adapter, luidLow, luidHigh, source, 1.0 / refreshHz))
            {
                IsBackground = true,
                Name = "Display blank",
                Priority = ThreadPriority.Highest,
            }.Start();
        }

        public void Stop()
        {
            _stopped = true;
            Release();
        }

        private void Release()
        {
            if (Interlocked.Increment(ref _released) == 2) Blank.Dispose();
        }

        private void Run(uint adapter, uint luidLow, int luidHigh, uint source, double period)
        {
            try
            {
                var wait = new WaitForVerticalBlankEvent { Adapter = adapter, Source = source };
                var grid = new BlankGrid(period * Stopwatch.Frequency);
                var stats = OperatingSystem.IsWindows() ? CompositionStats.Open(luidLow, luidHigh, source) : null;
                Span<Frame> frames = stackalloc Frame[MaxFrames];
                long lastTick = long.MinValue, planned = -1, changedAt = 0;
                double freq = Stopwatch.Frequency;
                while (!_stopped)
                {
                    if (!OperatingSystem.IsWindows()) break;
                    if (D3DKMTWaitForVerticalBlankEvent(&wait) != 0)
                    {
                        Failed = true;
                        Blank.Set();
                        break;
                    }
                    long blank = grid.Add(Stopwatch.GetTimestamp());
                    bool known = CompositorTiming(out var timing);
                    double tick = known ? timing.RefreshPeriod / freq : period;
                    bool band = known && EveryTickBand(period, tick);
                    double cutOff = band ? stats?.CutOff ?? double.NaN : double.NaN;
                    if (!(cutOff >= 0 && cutOff <= period + tick)) cutOff = DefaultCutOff * tick;
                    int divider = Divide(_divider, Volatile.Read(ref _cost), period, tick, cutOff, (blank - changedAt) / freq);
                    if (divider != _divider) (_divider, changedAt) = (divider, blank);
                    if (divider > 1 && (grid.Number % divider != 0 || grid.Number == planned)) continue;
                    planned = grid.Number;
                    int count = Plan(blank, period, divider, known, band, timing, cutOff, frames);
                    long sameTick = (long)(tick * freq / 2);
                    for (int i = 0; i < count; i++)
                    {
                        var frame = frames[i];
                        if (frame.Tick != 0)
                        {
                            if (frame.Tick <= lastTick + sameTick) continue;
                            lastTick = frame.Tick;
                        }
                        long left = frame.Start - Stopwatch.GetTimestamp();
                        if (left > 0) SDL.DelayNS((ulong)(left * (1e9 / Stopwatch.Frequency)));
                        lock (_plan) (_handOverAt, _showAt) = (frame.HandOver, frame.Show);
                        Blank.Set();
                    }
                    if (stats != null && band)
                    {
                        if (divider == 1 && blank - changedAt >= Settled * period * freq)
                        {
                            stats.Read((long)timing.VBlank, timing.RefreshPeriod);
                            Volatile.Write(ref _cutOffMs, stats.CutOff * 1000);
                        }
                        else stats.Skip();
                    }
                }
                var close = new CloseAdapter { Adapter = adapter };
                if (OperatingSystem.IsWindows()) D3DKMTCloseAdapter(&close);
                Release();
            }
            finally
            {
                // SDL only frees the per-thread timer DelayNS creates on threads SDL started itself.
                SDL.CleanupTLS();
                Interlocked.Decrement(ref _running);
            }
        }

        private static int Plan(long blank, double period, int divider, bool known, bool band, in DwmTimingInfo timing, double cutOff,
                                Span<Frame> frames)
        {
            double freq = Stopwatch.Frequency;
            if (!known)
            {
                period *= divider;
                frames[0] = new Frame(0, blank + (long)(AfterTick(period) * freq), 0, blank + (long)(2 * period * freq));
                return 1;
            }
            double tick = timing.RefreshPeriod / freq, last = ((long)timing.VBlank - blank) / freq;
            if (!band || divider > 1)
            {
                var (start, handOver, show) = band ? ScheduleInBand(period, tick, last, divider, cutOff) : Schedule(period, tick, last, divider);
                frames[0] = new Frame(0, blank + (long)(start * freq), blank + (long)(handOver * freq), blank + (long)(show * freq));
                return 1;
            }
            Span<(double Tick, double Start, double HandOver, double Show)> planned = stackalloc (double, double, double, double)[MaxFrames];
            int count = EveryTick(period, tick, last, cutOff, planned);
            for (int i = 0; i < count; i++)
                frames[i] = new Frame(blank + (long)(planned[i].Tick * freq), blank + (long)(planned[i].Start * freq),
                                      blank + (long)(planned[i].HandOver * freq), blank + (long)(planned[i].Show * freq));
            return count;
        }
    }

    private readonly record struct Frame(long Tick, long Start, long HandOver, long Show);

    private const int MaxFrames = 4;

    private const int Settled = 8;


    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfoEx
    {
        public uint Size;
        public int MonitorLeft, MonitorTop, MonitorRight, MonitorBottom;
        public int WorkLeft, WorkTop, WorkRight, WorkBottom;
        public uint Flags;
        public fixed char Device[32];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct OpenAdapterFromHdc
    {
        public nint Dc;
        public uint Adapter;
        public uint LuidLow;
        public int LuidHigh;
        public uint Source;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaitForVerticalBlankEvent
    {
        public uint Adapter, Device, Source;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CloseAdapter
    {
        public uint Adapter;
    }

    // DWM_TIMING_INFO, packed, 292 bytes. Only the refresh period and the last vblank are read.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct DwmTimingInfo
    {
        public uint Size;
        public ulong RefreshRate;
        public ulong RefreshPeriod;
        public ulong ComposeRate;
        public ulong VBlank;
        public fixed byte Rest[256];
    }

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfoW(nint monitor, MonitorInfoEx* info);

    [DllImport("gdi32.dll")]
    private static extern nint CreateDCW(char* driver, char* device, char* output, nint mode);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint dc);

    [DllImport("gdi32.dll")]
    private static extern int D3DKMTOpenAdapterFromHdc(OpenAdapterFromHdc* open);

    [DllImport("gdi32.dll")]
    private static extern int D3DKMTWaitForVerticalBlankEvent(WaitForVerticalBlankEvent* wait);

    [DllImport("gdi32.dll")]
    private static extern int D3DKMTCloseAdapter(CloseAdapter* close);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetCompositionTimingInfo(nint hwnd, DwmTimingInfo* info);
}
