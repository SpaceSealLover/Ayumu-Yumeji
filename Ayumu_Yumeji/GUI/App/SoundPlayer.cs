#if WINDOWS
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Playback;
using Windows.Media.Transcoding;
using Windows.Storage.Streams;

namespace Ayumu_Yumeji.GUI;

internal sealed class SoundPlayer : IDisposable
{
    private static int _made;
    private readonly string _alias = $"ayumu_yumeji_preview{Interlocked.Increment(ref _made)}";

    private MediaPlayer? _media;
    private MidiPlayer? _midi;
    private bool _device;
    private double _asked;
    private Answer? _answer;
    private Signals? _signals;
    private (int Volume, int Tempo, int Balance) _how;
    private bool _loop;
    private double _fadeIn, _fadeFrom = double.NaN;
    private Start? _starting;

    public string Path { get; private set; } = "";

    public bool Playing => Path.Length > 0;

    public (int Volume, int Tempo, int Balance) Playback => _how;

    public (TimeSpan At, TimeSpan Length) Time { get; private set; }

    internal static int LetGo;

    public static int Master { get; set; } = 100;

    private int Heard => _how.Volume * Math.Clamp(Master, 0, 100) / 100;
    private int _given = -1;

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int mciSendString(string command, StringBuilder? answer, int size, nint callback);

    private sealed class Signals
    {
        public volatile bool Ended;
        public volatile string? Failed;
    }

    private sealed class Answer
    {
        public volatile string? Mode;
        public volatile int At, Length;
    }

    private enum Kind { Normal, Unpack, Winmm, Sequencer }

    private sealed class Start
    {
        public volatile bool Cancelled;
        public bool Opened;
        public Task<Started> Task = null!;
    }

    private sealed record Started(MediaPlayer? Media, MidiPlayer? Midi, bool Device, bool Unpacked, string? Why, Signals Signals);

    private static class Mci
    {
        private static readonly BlockingCollection<Action> Queue = [];

        static Mci() => new Thread(() =>
        {
            foreach (var work in Queue.GetConsumingEnumerable()) work();
        }) { IsBackground = true, Name = "winmm" }.Start();

        public static void Post(Action work) => Queue.Add(work);

        public static Task<T> Run<T>(Func<T> work)
        {
            var done = new TaskCompletionSource<T>();
            Post(() => done.SetResult(work()));
            return done.Task;
        }

        public static int Send(string command) => mciSendString(command, null, 0, 0);
    }

    public string? Play(string path, int volume = 100, int tempo = 100, int balance = 50, int fadeIn = 0, bool loop = false)
    {
        Stop();
        _how = (Math.Clamp(volume, 0, 100), Math.Clamp(tempo, Lcf.PlayerLimits.LeastTempo, Lcf.PlayerLimits.MostTempo), Math.Clamp(balance, 0, 100));
        (_fadeIn, _fadeFrom, _loop) = (Math.Max(0, fadeIn), double.NaN, loop);
        Begin(path, Kind.Normal, "", fadeIn);
        return null;
    }

    private void Begin(string path, Kind kind, string why, int midiFadeIn = 0)
    {
        Path = path;
        _given = Heard;
        var signals = new Signals();
        var (how, heard, fade, loop) = (_how, Heard, _fadeIn, _loop);
        var start = _starting = new Start();
        start.Task = Task.Run(() =>
        {
            try { return Make(start, path, kind, why, how, heard, fade, midiFadeIn, loop, signals); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UriFormatException or COMException or InvalidOperationException)
            {
                return new Started(null, null, false, false, ex.Message, signals);
            }
        });
    }

    private Started Make(Start start, string path, Kind kind, string why, (int Volume, int Tempo, int Balance) how, int heard,
                                double fade, int midiFadeIn, bool loop, Signals signals)
    {
        if (kind == Kind.Normal)
        {
            Span<byte> head = stackalloc byte[4];
            using (var file = File.OpenRead(path))
                if (file.Read(head) < 4) return new Started(null, null, false, false, "The file is empty.", signals);
            if (head[0] == 'M' && head[1] == 'T' && head[2] == 'h' && head[3] == 'd')
            {
                if (start.Cancelled) return new Started(null, null, false, false, null, signals);
                var midi = MidiPlayer.Start(path, heard, how.Tempo, how.Balance, midiFadeIn);
                if (midi != null)
                {
                    midi.Loop = loop;
                    return new Started(null, midi, false, false, null, signals);
                }
                return Open(start, path, "sequencer", heard, "Windows could not play it as a MIDI file.", signals);
            }
            if (how.Tempo != 100 && Retimed(path, how.Tempo) is { } retimed)
            {
                if (start.Cancelled) return new Started(null, null, false, false, null, signals);
                return new Started(Media(FromWave(retimed), how, heard, fade, loop, signals), null, false, false, null, signals);
            }
            return new Started(Media(MediaSource.CreateFromUri(new Uri(path)), how, heard, fade, loop, signals), null, false, false, null, signals);
        }
        if (kind == Kind.Unpack && path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) && Unpacked(path) is { } wave)
        {
            if (start.Cancelled) return new Started(null, null, false, false, null, signals);
            try
            {
                byte[] played = how.Tempo != 100 ? WaveUnpacker.Retimed(wave, how.Tempo) ?? wave : wave;
                return new Started(Media(FromWave(played), how, heard, fade, loop, signals), null, false, true, null, signals);
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException)
            {
            }
        }
        return Open(start, path, kind == Kind.Sequencer ? "sequencer" : "", heard, why, signals);
    }

    private static MediaPlayer Media(MediaSource source, (int Volume, int Tempo, int Balance) how, int heard, double fade, bool loop, Signals signals)
    {
        var media = new MediaPlayer { Volume = fade > 0 ? 0 : heard / 100.0, AudioBalance = (how.Balance - 50) / 50.0, IsLoopingEnabled = loop };
        // Keeps previews off Windows' media keys and media overlay.
        media.CommandManager.IsEnabled = false;
        media.MediaEnded += (_, _) => signals.Ended = true;
        media.MediaFailed += (_, args) => signals.Failed = args.ErrorMessage is { Length: > 0 } message ? message : args.Error.ToString();
        media.Source = source;
        media.Play();
        return media;
    }

    private static MediaSource FromWave(byte[] wave) =>
        MediaSource.CreateFromStream(new MemoryStream(wave, writable: false).AsRandomAccessStream(), "audio/wav");

    private static byte[]? Retimed(string path, int tempo)
    {
        byte[] file = File.ReadAllBytes(path);
        return WaveUnpacker.Retimed(file, tempo)
            ?? (WaveUnpacker.Unpack(path) is { } unpacked ? WaveUnpacker.Retimed(unpacked, tempo) : null)
            ?? (Decoded(path) is { } decoded ? WaveUnpacker.Retimed(decoded, tempo) : null);
    }

    private static byte[]? Decoded(string path)
    {
        try
        {
            using var input = File.OpenRead(path).AsRandomAccessStream();
            using var output = new InMemoryRandomAccessStream();
            var prepared = new MediaTranscoder().PrepareStreamTranscodeAsync(input, output, MediaEncodingProfile.CreateWav(AudioEncodingQuality.High)).AsTask().GetAwaiter().GetResult();
            if (!prepared.CanTranscode) return null;
            prepared.TranscodeAsync().AsTask().GetAwaiter().GetResult();
            var wave = new byte[output.Size];
            using var read = output.GetInputStreamAt(0).AsStreamForRead();
            read.ReadExactly(wave);
            return wave;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static (string Path, DateTime Written, byte[] Wave) _unpacked = ("", default, []);
    private static readonly Lock UnpackedLock = new();

    private static byte[]? Unpacked(string path)
    {
        DateTime written = File.GetLastWriteTimeUtc(path);
        lock (UnpackedLock)
        {
            if (_unpacked.Path != path || _unpacked.Written != written)
            {
                if (WaveUnpacker.Unpack(path) is not { } wave) return null;
                _unpacked = (path, written, wave);
            }
            return _unpacked.Wave;
        }
    }

    private Started Open(Start start, string path, string kind, int heard, string why, Signals signals)
    {
        string type = kind.Length > 0 ? $" type {kind}" : "";
        bool opened = Mci.Run(() =>
        {
            if (start.Cancelled) return false;
            if (Mci.Send($"open \"{path}\"{type} alias {_alias}") != 0) return false;
            Mci.Send($"set {_alias} time format milliseconds");
            Mci.Send($"setaudio {_alias} volume to {heard * 10}");
            if (Mci.Send($"play {_alias}") != 0)
            {
                Mci.Send($"close {_alias}");
                return false;
            }
            return start.Opened = true;
        }).Result;
        return new Started(null, null, opened, false, opened ? null : why, signals);
    }

    private string? Adopt(Start start)
    {
        _starting = null;
        var made = start.Task.Result;
        if (made.Why != null)
        {
            Stop();
            return made.Why;
        }
        (_media, _midi, _device, _signals) = (made.Media, made.Midi, made.Device, made.Signals);
        SetLoop(_loop);
        if (made.Unpacked) _unpackedFrom = Path;
        if (_device) _answer = new Answer();
        return null;
    }

    private string _unpackedFrom = "";

    public string? Update(double now)
    {
        if (_starting != null)
        {
            if (!_starting.Task.IsCompleted) return null;
            if (Adopt(_starting) is { } why) return why;
        }
        if (_signals is { Failed: { } failed })
        {
            string path = Path, unpackedFrom = _unpackedFrom;
            Stop();
            if (path.Length == 0) return failed;
            (_fadeIn, _fadeFrom) = (0, double.NaN);
            Begin(path, unpackedFrom != path ? Kind.Unpack : Kind.Winmm, failed);
            return null;
        }
        if (_midi is { Failed: true })
        {
            string path = Path;
            Stop();
            Begin(path, Kind.Sequencer, "Windows could not play it as a MIDI file.");
            return null;
        }
        if (_signals is { Ended: true } || _midi is { Ended: true }) Stop();
        if (Playing) Give();
        if (_fadeIn > 0 && _media is { } fading)
        {
            if (double.IsNaN(_fadeFrom)) _fadeFrom = now;
            double part = Math.Min(1, (now - _fadeFrom) / _fadeIn);
            try { fading.Volume = Heard / 100.0 * part; }
            catch (COMException) { part = 1; }
            if (part >= 1) _fadeIn = 0;
        }
        if (_device && _answer is { } answer && now - _asked > 0.25)
        {
            _asked = now;
            if (answer.Mode is { } mode && mode is not ("playing" or "seeking"))
            {
                if (_loop)
                {
                    answer.Mode = null;
                    Mci.Post(() => Mci.Send($"play {_alias} from 0"));
                }
                else Stop();
            }
            else
            {
                Mci.Post(() =>
                {
                    var reply = new StringBuilder(32);
                    mciSendString($"status {_alias} mode", reply, reply.Capacity, 0);
                    answer.Mode = reply.ToString();
                    answer.At = Status("position");
                    answer.Length = Status("length");
                });
            }
        }
        Time = _midi is { } midi ? (midi.Position, midi.Length)
            : _media is { } media ? Timed(media)
            : _device && _answer is { } asked ? (TimeSpan.FromMilliseconds(asked.At), TimeSpan.FromMilliseconds(asked.Length))
            : default;
        return null;
    }

    private int Status(string item)
    {
        var reply = new StringBuilder(32);
        return mciSendString($"status {_alias} {item}", reply, reply.Capacity, 0) == 0 && int.TryParse(reply.ToString(), out int value) ? value : 0;
    }

    private (TimeSpan, TimeSpan) Timed(MediaPlayer media)
    {
        try
        {
            var session = media.PlaybackSession;
            return (session.Position, session.NaturalDuration);
        }
        catch (COMException)
        {
            return Time;
        }
    }

    public void SetVolume(int volume) => _how.Volume = Math.Clamp(volume, 0, 100);

    public void SetLoop(bool loop)
    {
        _loop = loop;
        if (_midi is { } midi) midi.Loop = loop;
        if (_media is { } media)
            try { media.IsLoopingEnabled = loop; }
            catch (COMException) { }
    }

    private void Give()
    {
        int heard = Heard;
        if (heard == _given || _starting != null) return;
        _given = heard;
        if (_midi is { } midi) midi.Volume = heard;
        if (_device) Mci.Post(() => Mci.Send($"setaudio {_alias} volume to {heard * 10}"));
        if (_media is { } media && _fadeIn <= 0)
            try { media.Volume = heard / 100.0; }
            catch (COMException) { }
    }

    public void Stop()
    {
        if (_starting is { } start)
        {
            _starting = null;
            start.Cancelled = true;
            start.Task.ContinueWith(done =>
            {
                if (done.IsCompletedSuccessfully) Discard(done.Result);
            }, TaskScheduler.Default);
            Mci.Post(() =>
            {
                if (!start.Opened) return;
                start.Opened = false;
                Mci.Send($"close {_alias}");
            });
        }
        if (_media is { } media)
        {
            _media = null;
            Discard(media);
        }
        if (_midi is { } midi)
        {
            _midi = null;
            midi.Stop();
        }
        if (_device)
        {
            Mci.Post(() => Mci.Send($"close {_alias}"));
            _device = false;
        }
        (_signals, _answer, Path, _fadeIn, _unpackedFrom, Time) = (null, null, "", 0, "", default);
    }

    private static void Discard(Started made)
    {
        made.Midi?.Stop();
        if (made.Media != null) Discard(made.Media);
    }

    private static void Discard(MediaPlayer media)
    {
        Interlocked.Increment(ref LetGo);
        _ = Task.Run(() =>
        {
            try
            {
                media.Pause();
                media.Source = null;
                media.Dispose();
            }
            catch (COMException) { }
        });
    }

    public void Dispose() => Stop();
}
#else
using System.Runtime.InteropServices;

namespace Ayumu_Yumeji.GUI;

internal sealed class SoundPlayer : IDisposable
{
    private MidiPlayer? _midi;
    private nint _avPlayer;
    private (int Volume, int Tempo, int Balance) _how;
    private bool _loop;
    private double _fadeIn, _fadeFrom = double.NaN;
    private int _given = -1;

    public string Path { get; private set; } = "";

    public bool Playing => Path.Length > 0;

    public (int Volume, int Tempo, int Balance) Playback => _how;

    public (TimeSpan At, TimeSpan Length) Time { get; private set; }

    internal static int LetGo;

    public static int Master { get; set; } = 100;

    private int Heard => _how.Volume * Math.Clamp(Master, 0, 100) / 100;

    private static readonly bool AvAudioLoaded = OperatingSystem.IsMacOS() &&
        NativeLibrary.TryLoad("/System/Library/Frameworks/AVFAudio.framework/AVFAudio", out _);

    public string? Play(string path, int volume = 100, int tempo = 100, int balance = 50, int fadeIn = 0, bool loop = false)
    {
        Stop();
        _how = (Math.Clamp(volume, 0, 100), Math.Clamp(tempo, Lcf.PlayerLimits.LeastTempo, Lcf.PlayerLimits.MostTempo), Math.Clamp(balance, 0, 100));
        (_fadeIn, _fadeFrom, _loop, _given) = (Math.Max(0, fadeIn), double.NaN, loop, Heard);

        Span<byte> head = stackalloc byte[4];
        try
        {
            using var file = File.OpenRead(path);
            if (file.Read(head) < 4) return "The file is empty.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ex.Message;
        }

        if (head[0] == 'M' && head[1] == 'T' && head[2] == 'h' && head[3] == 'd')
        {
            var midi = MidiPlayer.Start(path, Heard, _how.Tempo, _how.Balance, fadeIn);
            if (midi == null) return "Could not read the MIDI file.";
            midi.Loop = loop;
            _midi = midi;
            Path = path;
            return null;
        }

        if (!OperatingSystem.IsMacOS() || !AvAudioLoaded)
            return "Audio preview is not supported on this platform.";

        byte[]? retimed = null;
        if (_how.Tempo != 100 && path.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
        {
            try { retimed = WaveUnpacker.Retimed(File.ReadAllBytes(path), _how.Tempo); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        nint pool = objc_autoreleasePoolPush();
        try
        {
            nint allocated = MsgSendNint(Cls("AVAudioPlayer"), Sel("alloc"));
            if (allocated == 0) return "Could not create AVAudioPlayer.";
            nint error = 0;
            nint player;
            if (retimed != null)
            {
                nint data = NsData(retimed);
                player = MsgSendNintNintOut(allocated, Sel("initWithData:error:"), data, out error);
            }
            else
            {
                nint url = MsgSendNintNint(Cls("NSURL"), Sel("fileURLWithPath:"), NsString(path));
                player = MsgSendNintNintOut(allocated, Sel("initWithContentsOfURL:error:"), url, out error);
            }
            if (player == 0)
            {
                string message = NsErrorMessage(error) ?? "macOS could not play this audio format.";
                return message;
            }
            if (retimed == null && _how.Tempo != 100)
            {
                MsgSendVoidBool(player, Sel("setEnableRate:"), true);
                MsgSendVoidFloat(player, Sel("setRate:"), (float)Math.Clamp(_how.Tempo / 100.0, 0.5, 2.0));
            }
            MsgSendVoidFloat(player, Sel("setPan:"), (float)((_how.Balance - 50) / 50.0));
            MsgSendVoidFloat(player, Sel("setVolume:"), _fadeIn > 0 ? 0f : Heard / 100f);
            MsgSendVoidNint(player, Sel("setNumberOfLoops:"), _loop ? -1 : 0);
            MsgSendBool(player, Sel("prepareToPlay"));
            if (!MsgSendBool(player, Sel("play")))
            {
                MsgSendVoid(player, Sel("release"));
                return "macOS could not start playback.";
            }
            _avPlayer = player;
            Path = path;
            return null;
        }
        finally
        {
            objc_autoreleasePoolPop(pool);
        }
    }

    public string? Update(double now)
    {
        if (_midi != null)
        {
            if (_midi.Failed)
            {
                Stop();
                return "macOS could not play this MIDI file.";
            }
            if (_midi.Ended)
            {
                Stop();
                return null;
            }
            Give();
            Time = (_midi.Position, _midi.Length);
            return null;
        }
        if (_avPlayer == 0) return null;

        nint pool = objc_autoreleasePoolPush();
        try
        {
            if (!MsgSendBool(_avPlayer, Sel("isPlaying")))
            {
                Stop();
                return null;
            }
            Give();
            if (_fadeIn > 0)
            {
                if (double.IsNaN(_fadeFrom)) _fadeFrom = now;
                double part = Math.Min(1.0, (now - _fadeFrom) / _fadeIn);
                MsgSendVoidFloat(_avPlayer, Sel("setVolume:"), (float)(Heard / 100.0 * part));
                if (part >= 1.0) _fadeIn = 0;
            }
            double at = MsgSendDouble(_avPlayer, Sel("currentTime"));
            double length = MsgSendDouble(_avPlayer, Sel("duration"));
            Time = (TimeSpan.FromSeconds(Math.Max(0, at)), TimeSpan.FromSeconds(Math.Max(0, length)));
            return null;
        }
        finally
        {
            objc_autoreleasePoolPop(pool);
        }
    }

    public void SetVolume(int volume) => _how.Volume = Math.Clamp(volume, 0, 100);

    public void SetLoop(bool loop)
    {
        _loop = loop;
        if (_midi != null) _midi.Loop = loop;
        if (_avPlayer != 0) MsgSendVoidNint(_avPlayer, Sel("setNumberOfLoops:"), loop ? -1 : 0);
    }

    private void Give()
    {
        int heard = Heard;
        if (heard == _given) return;
        _given = heard;
        if (_midi != null) _midi.Volume = heard;
        if (_avPlayer != 0 && _fadeIn <= 0)
            MsgSendVoidFloat(_avPlayer, Sel("setVolume:"), heard / 100f);
    }

    public void Stop()
    {
        if (_midi != null)
        {
            _midi.Stop();
            _midi = null;
        }
        if (_avPlayer != 0)
        {
            nint player = _avPlayer;
            _avPlayer = 0;
            nint pool = objc_autoreleasePoolPush();
            try
            {
                MsgSendVoid(player, Sel("stop"));
                MsgSendVoid(player, Sel("release"));
            }
            finally
            {
                objc_autoreleasePoolPop(pool);
            }
        }
        (Path, _fadeIn, _fadeFrom, Time) = ("", 0, double.NaN, default);
    }

    public void Dispose() => Stop();

    private static nint NsString(string text)
    {
        byte[] utf8 = System.Text.Encoding.UTF8.GetBytes(text + "\0");
        unsafe
        {
            fixed (byte* ptr = utf8)
                return MsgSendNintPtr(Cls("NSString"), Sel("stringWithUTF8String:"), (nint)ptr);
        }
    }

    private static nint NsData(byte[] bytes)
    {
        unsafe
        {
            fixed (byte* ptr = bytes)
                return MsgSendNintPtrNint(Cls("NSData"), Sel("dataWithBytes:length:"), (nint)ptr, bytes.Length);
        }
    }

    private static string? NsErrorMessage(nint error)
    {
        if (error == 0) return null;
        nint desc = MsgSendNint(error, Sel("localizedDescription"));
        if (desc == 0) return null;
        nint utf8 = MsgSendNint(desc, Sel("UTF8String"));
        return utf8 != 0 ? Marshal.PtrToStringUTF8(utf8) : null;
    }

    private static nint Cls(string name) => objc_getClass(name);
    private static nint Sel(string name) => sel_registerName(name);

    [DllImport("/usr/lib/libobjc.dylib")]
    private static extern nint objc_autoreleasePoolPush();

    [DllImport("/usr/lib/libobjc.dylib")]
    private static extern void objc_autoreleasePoolPop(nint pool);

    [DllImport("/usr/lib/libobjc.dylib")]
    private static extern nint objc_getClass(string name);

    [DllImport("/usr/lib/libobjc.dylib")]
    private static extern nint sel_registerName(string name);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern void MsgSendVoid(nint receiver, nint selector);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern void MsgSendVoidBool(nint receiver, nint selector, [MarshalAs(UnmanagedType.I1)] bool arg1);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern void MsgSendVoidFloat(nint receiver, nint selector, float arg1);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern void MsgSendVoidNint(nint receiver, nint selector, nint arg1);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool MsgSendBool(nint receiver, nint selector);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern double MsgSendDouble(nint receiver, nint selector);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern nint MsgSendNint(nint receiver, nint selector);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern nint MsgSendNintPtr(nint receiver, nint selector, nint arg1);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern nint MsgSendNintPtrNint(nint receiver, nint selector, nint arg1, nint arg2);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern nint MsgSendNintNint(nint receiver, nint selector, nint arg1);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern nint MsgSendNintNintOut(nint receiver, nint selector, nint arg1, out nint error);
}
#endif
