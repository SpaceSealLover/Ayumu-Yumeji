using System.Diagnostics;
using System.Runtime.InteropServices;

using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal sealed class MidiPlayer
{
    private const int Channels = 16, DefaultVolume = 100, Middle = 64;
    private const int ChannelVolume = 7, Pan = 10, AllSoundOff = 120, ResetControllers = 121, AllNotesOff = 123;
    private const uint Mapper = uint.MaxValue, HeaderDone = 1, StillPlaying = 65;

    [DllImport("winmm.dll")] private static extern uint midiOutOpen(out nint device, uint id, nint callback, nint instance, uint flags);
    [DllImport("winmm.dll")] private static extern uint midiOutShortMsg(nint device, uint message);
    [DllImport("winmm.dll")] private static extern uint midiOutPrepareHeader(nint device, nint header, uint size);
    [DllImport("winmm.dll")] private static extern uint midiOutLongMsg(nint device, nint header, uint size);
    [DllImport("winmm.dll")] private static extern uint midiOutUnprepareHeader(nint device, nint header, uint size);
    [DllImport("winmm.dll")] private static extern uint midiOutReset(nint device);
    [DllImport("winmm.dll")] private static extern uint midiOutClose(nint device);
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint milliseconds);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint milliseconds);

    private const string AudioToolbox = "/System/Library/Frameworks/AudioToolbox.framework/AudioToolbox";
    private const uint AudioUnitParamOutputVolume = 14; // kHALOutputParam_Volume
    private const uint AudioUnitScopeGlobal = 0;
    private const uint SequenceFileMidiType = 1; // kMusicSequenceFile_MIDIType
    private const uint TrackPropertyLoopInfo = 2; // kSequenceTrackProperty_LoopInfo

    [StructLayout(LayoutKind.Sequential)]
    private struct CabLoopInfo
    {
        public double LoopDuration;
        public int NumberOfLoops;
    }

    [DllImport(AudioToolbox)] private static extern int NewMusicPlayer(out nint player);
    [DllImport(AudioToolbox)] private static extern int DisposeMusicPlayer(nint player);
    [DllImport(AudioToolbox)] private static extern int NewMusicSequence(out nint sequence);
    [DllImport(AudioToolbox)] private static extern int DisposeMusicSequence(nint sequence);
    [DllImport(AudioToolbox)] private static extern int MusicSequenceFileLoadData(nint sequence, nint cfData, uint fileType, uint flags);
    [DllImport(AudioToolbox)] private static extern int MusicSequenceGetTrackCount(nint sequence, out uint count);
    [DllImport(AudioToolbox)] private static extern int MusicSequenceGetIndTrack(nint sequence, uint index, out nint track);
    [DllImport(AudioToolbox)] private static extern int MusicTrackSetProperty(nint track, uint propertyId, ref CabLoopInfo value, uint length);
    [DllImport(AudioToolbox)] private static extern int MusicSequenceGetAUGraph(nint sequence, out nint graph);
    [DllImport(AudioToolbox)] private static extern int MusicSequenceGetSecondsForBeats(nint sequence, double beats, out double seconds);
    [DllImport(AudioToolbox)] private static extern int AUGraphGetNodeCount(nint graph, out uint count);
    [DllImport(AudioToolbox)] private static extern int AUGraphGetIndNode(nint graph, uint index, out int node);
    [DllImport(AudioToolbox)] private static extern int AUGraphNodeInfo(nint graph, int node, out AudioComponentDescription desc, out nint unit);
    [DllImport(AudioToolbox)] private static extern int AudioUnitSetParameter(nint unit, uint id, uint scope, uint element, float value, uint offset);
    [DllImport(AudioToolbox)] private static extern int MusicPlayerSetSequence(nint player, nint sequence);
    [DllImport(AudioToolbox)] private static extern int MusicPlayerPreroll(nint player);
    [DllImport(AudioToolbox)] private static extern int MusicPlayerSetPlayRateScalar(nint player, double rate);
    [DllImport(AudioToolbox)] private static extern int MusicPlayerStart(nint player);
    [DllImport(AudioToolbox)] private static extern int MusicPlayerStop(nint player);
    [DllImport(AudioToolbox)] private static extern int MusicPlayerGetTime(nint player, out double beats);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern nint CFDataCreate(nint allocator, byte[] bytes, nint length);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(nint cf);

    [StructLayout(LayoutKind.Sequential)]
    private struct AudioComponentDescription
    {
        public uint ComponentType, ComponentSubType, ComponentManufacturer, ComponentFlags, ComponentFlagsMask;
    }

    private readonly byte[]? _raw;

    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public nint Data;
        public uint Length, Recorded;
        public nint User;
        public uint Flags;
        public nint Next, Reserved;
        public uint Offset;
        public nint Reserved0, Reserved1, Reserved2, Reserved3, Reserved4, Reserved5, Reserved6, Reserved7;
    }

    private readonly record struct Message(long Micros, uint Short, byte[]? Long);

    private readonly string _name;
    private readonly Message[] _messages;
    private readonly long _length;
    private readonly int _tempo, _balance;
    private int _volume;
    private volatile int _wanted;
    private readonly double _fadeIn;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _stop = new();
    private nint _device;
    private volatile bool _ended;
    private readonly int[] _fileVolume = new int[Channels], _filePan = new int[Channels], _sentVolume = new int[Channels];
    private bool _fading;
    private double _gain;

    public bool Ended => _ended;

    private long _since;

    public TimeSpan Position => Volatile.Read(ref _since) is var since and > 0 ? Stopwatch.GetElapsedTime(since) : TimeSpan.Zero;

    public TimeSpan Length => TimeSpan.FromSeconds(_length / 1e6 * 100.0 / _tempo);

    public bool Failed => _failed;
    private volatile bool _failed;

    private static readonly Lock Output = new();

    public volatile bool Loop;

    public int Volume { set => _wanted = Math.Clamp(value, 0, 100); }

    public static MidiPlayer? Start(string path, int volume, int tempo, int balance, int fadeIn)
    {
        byte[] raw = File.ReadAllBytes(path);
        if (Read(raw) is not { } read) return null;
        return new MidiPlayer(Path.GetFileName(path), read.Messages, read.Length, volume, tempo, balance, fadeIn, OperatingSystem.IsMacOS() ? raw : null);
    }

    private MidiPlayer(string name, Message[] messages, long length, int volume, int tempo, int balance, int fadeIn, byte[]? raw)
    {
        (_name, _messages, _length, _raw) = (name, messages, length, raw);
        (_volume, _tempo, _balance, _fadeIn) = (Math.Clamp(volume, 0, 100), Math.Max(1, tempo), Math.Clamp(balance, 0, 100), Math.Max(0, fadeIn));
        _wanted = _volume;
        Array.Fill(_fileVolume, DefaultVolume);
        Array.Fill(_filePan, Middle);
        Array.Fill(_sentVolume, -1);
        _fading = _fadeIn > 0;
        RuntimeContext.Current.Log.LogDebug(DebugArea.Sound, 
            $"MIDI {_name}: {_messages.Length} messages over {_length / 1e6:0.00} s; tempo {_tempo}%, volume {_volume}% (a channel volume of {DefaultVolume} is sent as " +
            $"{(int)Math.Round(DefaultVolume * _volume / 100.0)}), balance {_balance} (a pan of {Middle} is sent as {Placed(Middle)}), fade-in {_fadeIn:0} s.");
        _thread = new Thread(Run) { IsBackground = true, Name = "MIDI", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public void Stop() => _stop.Set();

    private void Run()
    {
        if (OperatingSystem.IsMacOS())
        {
            RunMac();
            return;
        }
        if (!OperatingSystem.IsWindows())
        {
            (_failed, _ended) = (true, true);
            return;
        }
        lock (Output)
        {
            if (_stop.IsSet) return;
            if (midiOutOpen(out nint device, Mapper, 0, 0, 0) != 0)
            {
                (_failed, _ended) = (true, true);
                return;
            }
            _device = device;
            try { Play(); }
            finally { Close(); }
        }
    }

    private void RunMac()
    {
        if (_raw == null || _stop.IsSet) return;
        nint player = 0, sequence = 0, cfData = 0;
        try
        {
            if (NewMusicSequence(out sequence) != 0)
            {
                (_failed, _ended) = (true, true);
                return;
            }
            cfData = CFDataCreate(0, _raw, _raw.Length);
            if (cfData == 0 || MusicSequenceFileLoadData(sequence, cfData, SequenceFileMidiType, 0) != 0)
            {
                (_failed, _ended) = (true, true);
                return;
            }
            if (NewMusicPlayer(out player) != 0 || MusicPlayerSetSequence(player, sequence) != 0)
            {
                (_failed, _ended) = (true, true);
                return;
            }
            nint outputUnit = FindOutputUnit(sequence);
            MusicPlayerSetPlayRateScalar(player, _tempo / 100.0);
            MusicPlayerPreroll(player);
            float lastGain = -1f;
            var clock = Stopwatch.StartNew();
            if (MusicPlayerStart(player) != 0)
            {
                (_failed, _ended) = (true, true);
                return;
            }
            Volatile.Write(ref _since, Stopwatch.GetTimestamp());
            double totalSeconds = _length / 1e6 * 100.0 / _tempo;
            while (!_stop.IsSet)
            {
                double elapsed = clock.Elapsed.TotalSeconds;
                double fade = _fadeIn > 0 ? Math.Min(1.0, elapsed / _fadeIn) : 1.0;
                float gain = (float)(Math.Clamp(_wanted, 0, 100) / 100.0 * fade);
                if (outputUnit != 0 && Math.Abs(gain - lastGain) > 0.005f)
                {
                    AudioUnitSetParameter(outputUnit, AudioUnitParamOutputVolume, AudioUnitScopeGlobal, 0, gain, 0);
                    lastGain = gain;
                }
                if (elapsed >= totalSeconds)
                {
                    if (!Loop)
                    {
                        _ended = true;
                        return;
                    }
                    MusicPlayerStop(player);
                    MusicPlayerPreroll(player);
                    clock.Restart();
                    Volatile.Write(ref _since, Stopwatch.GetTimestamp());
                    MusicPlayerStart(player);
                }
                _stop.Wait(25);
            }
        }
        finally
        {
            if (player != 0)
            {
                MusicPlayerStop(player);
                DisposeMusicPlayer(player);
            }
            if (sequence != 0) DisposeMusicSequence(sequence);
            if (cfData != 0) CFRelease(cfData);
        }
    }

    private static nint FindOutputUnit(nint sequence)
    {
        if (MusicSequenceGetAUGraph(sequence, out nint graph) != 0 || graph == 0) return 0;
        if (AUGraphGetNodeCount(graph, out uint count) != 0) return 0;
        const uint OutputType = 0x61756F75; // 'auou' (kAudioUnitType_Output)
        for (uint i = 0; i < count; i++)
        {
            if (AUGraphGetIndNode(graph, i, out int node) != 0) continue;
            if (AUGraphNodeInfo(graph, node, out var desc, out nint unit) != 0) continue;
            if (desc.ComponentType == OutputType && unit != 0) return unit;
        }
        return 0;
    }

    private void Close()
    {
        for (int channel = 0; channel < Channels; channel++)
        {
            Control(channel, AllNotesOff, 0);
            Control(channel, AllSoundOff, 0);
            Control(channel, ResetControllers, 0);
            Control(channel, ChannelVolume, DefaultVolume);
            Control(channel, Pan, Middle);
        }
        midiOutReset(_device);
        midiOutClose(_device);
        _device = 0;
    }

    private void Play()
    {
        timeBeginPeriod(1);
        try
        {
            var clock = Stopwatch.StartNew();
            for (int channel = 0; channel < Channels; channel++)
            {
                Control(channel, ResetControllers, 0);
                Control(channel, Pan, Placed(Middle));
            }
            Level(0);
            do
            {
                clock.Restart();
                Volatile.Write(ref _since, Stopwatch.GetTimestamp());
                foreach (var message in _messages)
                {
                    if (!WaitUntil(clock, message.Micros)) return;
                    Send(message);
                }
                if (!WaitUntil(clock, _length)) return;
            }
            while (Loop);
            RuntimeContext.Current.Log.LogDebug(DebugArea.Sound, $"MIDI {_name}: played through in {clock.Elapsed.TotalSeconds:0.00} s.");
            _ended = true;
        }
        finally
        {
            timeEndPeriod(1);
        }
    }

    private bool WaitUntil(Stopwatch clock, long micros)
    {
        double due = micros / 1e6 * 100.0 / _tempo;
        while (true)
        {
            double now = clock.Elapsed.TotalSeconds;
            if (_wanted != _volume)
            {
                _volume = _wanted;
                Level(now);
            }
            else if (_fading) Level(now);
            double left = due - now;
            if (left <= 0) return !_stop.IsSet;
            int wait = (int)Math.Min(left * 1000.0 - 1.0, _fading ? 33.0 : 100.0);
            if (wait >= 1)
            {
                if (_stop.Wait(wait)) return false;
            }
            else
            {
                if (_stop.IsSet) return false;
                Thread.SpinWait(64);
            }
        }
    }

    private void Level(double seconds)
    {
        double fade = _fadeIn > 0 ? Math.Min(1.0, seconds / _fadeIn) : 1.0;
        if (fade >= 1.0) _fading = false;
        _gain = _volume / 100.0 * fade;
        for (int channel = 0; channel < Channels; channel++) SendVolume(channel);
    }

    private void SendVolume(int channel)
    {
        int value = (int)Math.Round(_fileVolume[channel] * _gain);
        if (value == _sentVolume[channel]) return;
        _sentVolume[channel] = value;
        Control(channel, ChannelVolume, value);
    }

    private int Placed(int pan) =>
        _balance < 50 ? pan * _balance / 50 : _balance > 50 ? 127 - (127 - pan) * (100 - _balance) / 50 : pan;

    private void Control(int channel, int controller, int value) =>
        midiOutShortMsg(_device, (uint)(0xB0 | channel) | (uint)controller << 8 | (uint)Math.Clamp(value, 0, 127) << 16);

    private void Send(Message message)
    {
        if (message.Long is { } bytes)
        {
            SendLong(bytes);
            if (!Resets(bytes)) return;
            Array.Fill(_fileVolume, DefaultVolume);
            Array.Fill(_filePan, Middle);
            Array.Fill(_sentVolume, -1);
            for (int channel = 0; channel < Channels; channel++)
            {
                SendVolume(channel);
                Control(channel, Pan, Placed(Middle));
            }
            return;
        }
        int status = (int)(message.Short & 0xF0), at = (int)(message.Short & 0x0F);
        int first = (int)(message.Short >> 8 & 0x7F), second = (int)(message.Short >> 16 & 0x7F);
        if (status == 0xB0 && first == ChannelVolume)
        {
            _fileVolume[at] = second;
            SendVolume(at);
        }
        else if (status == 0xB0 && first == Pan)
        {
            _filePan[at] = second;
            Control(at, Pan, Placed(second));
        }
        else midiOutShortMsg(_device, message.Short);
    }

    private static bool Resets(byte[] bytes) =>
        bytes is [0xF0, 0x7E, _, 0x09, 0x01 or 0x03, 0xF7] or [0xF0, 0x41, _, 0x42, 0x12, 0x40, 0x00, 0x7F, 0x00, _, 0xF7] or
                 [0xF0, 0x43, _, 0x4C, 0x00, 0x00, 0x7E, 0x00, 0xF7];

    private unsafe void SendLong(byte[] bytes)
    {
        uint size = (uint)sizeof(Header);
        byte* block = (byte*)NativeMemory.AllocZeroed(size + (nuint)bytes.Length);
        var header = (Header*)block;
        header->Data = (nint)(block + size);
        header->Length = (uint)bytes.Length;
        bytes.CopyTo(new Span<byte>(block + size, bytes.Length));
        if (midiOutPrepareHeader(_device, (nint)header, size) == 0)
        {
            if (midiOutLongMsg(_device, (nint)header, size) == 0)
                for (int waited = 0; waited < 500 && (header->Flags & HeaderDone) == 0; waited++) Thread.Sleep(1);
            if (midiOutUnprepareHeader(_device, (nint)header, size) == StillPlaying)
            {
                midiOutReset(_device);
                midiOutUnprepareHeader(_device, (nint)header, size);
            }
        }
        NativeMemory.Free(block);
    }

    private static int Big16(byte[] file, int at) => file[at] << 8 | file[at + 1];

    private static long Big32(byte[] file, int at) => (long)file[at] << 24 | (long)file[at + 1] << 16 | (long)file[at + 2] << 8 | file[at + 3];

    private static long Variable(byte[] file, ref int at, int end)
    {
        long value = 0;
        for (int count = 0; at < end && count < 4; count++)
        {
            byte part = file[at++];
            value = value << 7 | (uint)(part & 0x7F);
            if (part < 0x80) break;
        }
        return value;
    }

    private static (Message[] Messages, long Length)? Read(byte[] file)
    {
        if (file.Length < 14 || !file.AsSpan(0, 4).SequenceEqual("MThd"u8) || Big32(file, 4) < 6) return null;
        int division = Big16(file, 12);
        bool film = (division & 0x8000) != 0;
        double perTick = film ? 1e6 / (Math.Max(1, 256 - (division >> 8)) * Math.Max(1, division & 0xFF)) : 0;
        if (!film && division == 0) return null;

        var events = new List<(long Tick, int Order, uint Short, byte[]? Long, int Tempo)>();
        long last = 0;
        int at = 8 + (int)Math.Min(Big32(file, 4), int.MaxValue - 8);
        while (at > 0 && at + 8 <= file.Length)
        {
            bool track = file.AsSpan(at, 4).SequenceEqual("MTrk"u8);
            int start = at + 8, end = (int)Math.Min(start + Big32(file, at + 4), file.Length);
            at = end;
            if (!track) continue;
            long tick = 0;
            int status = 0, p = start;
            while (p < end)
            {
                tick += Variable(file, ref p, end);
                if (p >= end) break;
                int lead = file[p];
                if (lead == 0xFF)
                {
                    if (p + 2 > end) break;
                    int type = file[p + 1];
                    p += 2;
                    int length = (int)Variable(file, ref p, end);
                    if (p + length > end) break;
                    if (type == 0x51 && length >= 3) events.Add((tick, events.Count, 0, null, file[p] << 16 | file[p + 1] << 8 | file[p + 2]));
                    p += length;
                    status = 0;
                }
                else if (lead is 0xF0 or 0xF7)
                {
                    p++;
                    int length = (int)Variable(file, ref p, end);
                    if (p + length > end) break;
                    byte[] bytes = lead == 0xF0 ? [0xF0, .. file.AsSpan(p, length)] : file.AsSpan(p, length).ToArray();
                    if (bytes.Length > 0) events.Add((tick, events.Count, 0, bytes, 0));
                    p += length;
                    status = 0;
                }
                else
                {
                    if (lead >= 0x80)
                    {
                        status = lead;
                        p++;
                    }
                    if (status is < 0x80 or >= 0xF0) break;
                    int count = (status & 0xF0) is 0xC0 or 0xD0 ? 1 : 2;
                    if (p + count > end) break;
                    uint packed = (uint)status | (uint)(file[p] & 0x7F) << 8 | (count == 2 ? (uint)(file[p + 1] & 0x7F) << 16 : 0u);
                    events.Add((tick, events.Count, packed, null, 0));
                    p += count;
                }
            }
            last = Math.Max(last, tick);
        }
        if (events.Count == 0) return null;

        events.Sort(static (a, b) => a.Tick != b.Tick ? a.Tick.CompareTo(b.Tick) : a.Order.CompareTo(b.Order));
        var messages = new List<Message>(events.Count);
        long micros = 0, from = 0;
        int tempo = 500000;
        long Span(long ticks) => film ? (long)(ticks * perTick) : ticks * tempo / division;
        foreach (var e in events)
        {
            micros += Span(e.Tick - from);
            from = e.Tick;
            if (e.Tempo > 0) tempo = e.Tempo;
            else messages.Add(new Message(micros, e.Short, e.Long));
        }
        return ([.. messages], micros + Span(last - from));
    }
}
