using System.Runtime.InteropServices;
using Hexa.NET.ImGui;
using Hexa.NET.ImGui.Backends.OpenGL3;
using Hexa.NET.ImGui.Backends.SDL3;
using Hexa.NET.OpenGL;
using Hexa.NET.SDL3;
using SDLEvent = Hexa.NET.SDL3.SDLEvent;
using SDLWindowPtr = Hexa.NET.SDL3.SDLWindowPtr;

using Ayumu_Yumeji.Config;
using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal static unsafe class ImGuiApp
{
    private const float FontSize = 17f;

    private const int BlankTimeoutMs = 100;

    private static long _showAt;
    private static float _windowTop, _displayTop, _displayHeight = 1f;

    private static bool Place(SDLWindowPtr window, DisplayVBlank vblank)
    {
        if (vblank.Height <= 0 || vblank.RefreshHz < 1) return false;
        int x = 0, y = 0;
        SDL.GetWindowPosition(window, &x, &y);
        (_windowTop, _displayTop, _displayHeight) = (y, vblank.Top, vblank.Height);
        return true;
    }

    private static void LogPacing(DisplayVBlank vblank, ILogger log)
    {
        double compositorHz = DisplayVBlank.CompositorHz();
        string everyTick = compositorHz > 0 && DisplayVBlank.EveryTickBand(1 / vblank.RefreshHz, 1 / compositorHz)
            ? ", a frame for every compositor tick" : "";
        log.LogDebug(DebugArea.Frames, $"Frame pacing: {vblank.Device} at {vblank.RefreshHz:0.###} Hz, the compositor at {compositorHz:0.###} Hz{everyTick}.");
    }

    private static void LogDivider(DisplayVBlank vblank, ref int logged, ILogger log)
    {
        int divider = vblank.Divider;
        if (divider == logged) return;
        logged = divider;
        log.LogDebug(DebugArea.Frames, divider == 1
            ? $"Frame pacing: a frame for every refresh of {vblank.Device} again."
            : $"Frame pacing: a frame every {divider} refreshes of {vblank.Device}, as one takes {vblank.FrameCostMs:0.00} ms to draw and swap.");
    }

    private static void LogCutOff(DisplayVBlank vblank, ref double logged, ILogger log)
    {
        double cutOff = vblank.CutOffMs;
        if (double.IsNaN(cutOff) || cutOff < logged + 0.25) return;
        logged = cutOff;
        log.LogDebug(DebugArea.Frames, $"Frame pacing: {vblank.Device} shows what a compositor tick composed at the first blank {cutOff:0.00} ms or more after it.");
    }


    private static float DisplayScale(SDLWindowPtr window)
    {
        float scale = SDL.GetWindowDisplayScale(window);
        if (scale <= 0f) return 1f;
        // On macOS Retina, SDL reports logical points and already scales the framebuffer by pixel density.
        float density = SDL.GetWindowPixelDensity(window);
        return density > 0f ? scale / density : scale;
    }


    private static void ResizeForScale(SDLWindowPtr window, float ratio)
    {
        ulong flags = (ulong)SDL.GetWindowFlags(window);
        if ((flags & (ulong)(SDLWindowFlags.Maximized | SDLWindowFlags.Fullscreen)) != 0) return;

        int w = 0, h = 0;
        if (SDL.GetWindowSize(window, ref w, ref h) && w > 0 && h > 0)
            SDL.SetWindowSize(window, (int)MathF.Round(w * ratio), (int)MathF.Round(h * ratio));
    }


    private static readonly string[] FallbackFonts = ["segoeui.ttf", "seguisym.ttf", "malgun.ttf", "msyh.ttc"];
    private static readonly string[] MacFontDirs = ["/System/Library/Fonts", "/System/Library/Fonts/Supplemental", "/Library/Fonts"];
    private static readonly string[] MacFallbackFonts = ["Arial Unicode.ttf", "Apple Symbols.ttf", "AppleSDGothicNeo.ttc", "Hiragino Sans GB.ttc", "CJKSymbolsFallback.ttc"];

    private static (SDLWindowPtr Window, SDLGLContext Context) OpenWindow(float scale, nint source, int width, int height)
    {
        if (OperatingSystem.IsMacOS())
        {
            SDL.GLSetAttribute(SDLGLAttr.ContextMajorVersion, 3);
            SDL.GLSetAttribute(SDLGLAttr.ContextMinorVersion, 3);
            SDL.GLSetAttribute(SDLGLAttr.ContextProfileMask, (int)SDL.SDL_GL_CONTEXT_PROFILE_CORE);
            SDL.GLSetAttribute(SDLGLAttr.ContextFlags, (int)SDL.SDL_GL_CONTEXT_FORWARD_COMPATIBLE_FLAG);
        }
        uint props = SDL.CreateProperties();
        SDL.SetStringProperty(props, SDL.SDL_PROP_WINDOW_CREATE_TITLE_STRING, "Ayumu Yumeji");
        SDL.SetNumberProperty(props, SDL.SDL_PROP_WINDOW_CREATE_WIDTH_NUMBER, width > 0 ? width : (int)(1320 * scale));
        SDL.SetNumberProperty(props, SDL.SDL_PROP_WINDOW_CREATE_HEIGHT_NUMBER, height > 0 ? height : (int)(880 * scale));
        SDL.SetNumberProperty(props, SDL.SDL_PROP_WINDOW_CREATE_FLAGS_NUMBER,
                              (long)(SDLWindowFlags.Resizable | SDLWindowFlags.Opengl | SDLWindowFlags.HighPixelDensity));
        if (source != 0) SDL.SetPointerProperty(props, SDL.SDL_PROP_WINDOW_CREATE_WIN32_PIXEL_FORMAT_HWND_POINTER, (void*)source);
        var window = SDL.CreateWindowWithProperties(props);
        SDL.DestroyProperties(props);
        if (window.Handle == null) return default;
        var context = SDL.GLCreateContext(window);
        if (context.Handle != 0) return (window, context);
        SDL.DestroyWindow(window);
        return default;
    }

    private static void LogGraphics(GL gl, SDLWindowPtr window, ILogger log)
    {
        string Text(GLStringName name) => Marshal.PtrToStringUTF8((nint)gl.GetString(name)) ?? "?";
        string marked = WindowPixelFormat.MarkedSrgb(window) switch
        {
            true => ", window marked sRGB",
            false => ", linear window: dark colours turn grey if Windows' \"Automatically manage color for apps\" is on",
            null => "",
        };
        log.Log($"Graphics: {Text(GLStringName.Renderer)} ({Text(GLStringName.Vendor)}), OpenGL {Text(GLStringName.Version)}{marked}.");
    }

    private static readonly nint LinkTip = Marshal.StringToCoTaskMemUTF8("%s"), CopyLink = Marshal.StringToCoTaskMemUTF8("Copy link###CopyLink");

    private static void LinkWords()
    {
        Span<ImGuiLocEntry> words =
        [
            new() { Key = ImGuiLocKey.OpenLinkS, Text = (byte*)LinkTip },
            new() { Key = ImGuiLocKey.CopyLink, Text = (byte*)CopyLink },
        ];
        ImGuiP.LocalizeRegisterEntries(ref words[0], words.Length);
    }

    private static void SetupFonts(ImGuiIOPtr io, ILogger log)
    {
        string? fontPath = FindFont();
        ImFontPtr font = default;
        if (fontPath != null)
        {
            var main = ImGui.ImFontConfig();
            if (OperatingSystem.IsWindows())
            {
                string latin = Path.Combine(Path.GetDirectoryName(fontPath)!, FallbackFonts[0]);
                if (File.Exists(latin) && !string.Equals(latin, fontPath, StringComparison.OrdinalIgnoreCase))
                {
                    const uint backslash = 0x5C, degree = 0xB0;
                    // Japanese fonts draw the backslash as a yen sign and the degree sign at full width, so Segoe UI supplies both.
                    // ImGui keeps this pointer, so it is never freed.
                    uint* left = (uint*)NativeMemory.Alloc(5, sizeof(uint));
                    left[0] = left[1] = backslash;
                    left[2] = left[3] = degree;
                    left[4] = 0;
                    main.GlyphExcludeRanges = left;
                }
            }
            font = io.Fonts.AddFontFromFileTTF(fontPath, FontSize, main);
            ImGui.Destroy(main);
        }
        if (fontPath == null || font.IsNull)
        {
            io.Fonts.AddFontDefault();
            log.LogWarning(fontPath == null
                ? "No CJK system font found; Japanese text and special symbols may not display."
                : $"Could not read {fontPath}; Japanese text and special symbols may not display.");
            return;
        }

        var merged = ImGui.ImFontConfig();
        merged.MergeMode = true;
        string fontsDir = Path.GetDirectoryName(fontPath)!;
        if (OperatingSystem.IsWindows())
        {
            foreach (string name in FallbackFonts)
            {
                string path = Path.Combine(fontsDir, name);
                if (File.Exists(path) && !string.Equals(path, fontPath, StringComparison.OrdinalIgnoreCase))
                    io.Fonts.AddFontFromFileTTF(path, FontSize, merged);
            }
        }
        else if (OperatingSystem.IsMacOS())
        {
            foreach (string name in MacFallbackFonts)
            {
                if (FindMacFont(name) is { } path && !string.Equals(path, fontPath, StringComparison.OrdinalIgnoreCase))
                    io.Fonts.AddFontFromFileTTF(path, FontSize, merged);
            }
        }
        ImGui.Destroy(merged);
        var icons = ImGui.ImFontConfig();
        icons.MergeMode = true;
        icons.PixelSnapH = true;
        icons.OversampleH = 1;
        foreach (string name in Glyphs.Fonts)
        {
            string path = Path.Combine(fontsDir, name);
            if (Glyphs.Available || !File.Exists(path)) continue;
            Glyphs.Available = io.Fonts.AddFontFromFileTTF(path, FontSize * Glyphs.Scale, icons) != null;
        }
        ImGui.Destroy(icons);
        font.AddRemapChar(0xFE0E, 0x200B);
        font.AddRemapChar(0xFE0F, 0x200B);
        (font.EllipsisChar, font.EllipsisAutoBake) = (0x85, true);
        SetupFixedFont(io, fontsDir, fontPath);
    }

    internal static ImFontPtr FixedFont { get; private set; }

    private static void SetupFixedFont(ImGuiIOPtr io, string fontsDir, string? cjkFont)
    {
        if (OperatingSystem.IsMacOS())
        {
            string? mono = FindMacFont("Menlo.ttc") ?? FindMacFont("SFNSMono.ttf") ?? FindMacFont("Courier.ttc");
            if (mono == null) return;
            ImFontPtr macFont = io.Fonts.AddFontFromFileTTF(mono, FontSize);
            if (macFont.IsNull) return;
            if (cjkFont != null && !string.Equals(cjkFont, mono, StringComparison.OrdinalIgnoreCase))
            {
                var merged = ImGui.ImFontConfig();
                merged.MergeMode = true;
                io.Fonts.AddFontFromFileTTF(cjkFont, FontSize, merged);
                ImGui.Destroy(merged);
            }
            FixedFont = macFont;
            return;
        }
        string gothic = Path.Combine(fontsDir, "msgothic.ttc"), latin = Path.Combine(fontsDir, "consola.ttf");
        if (!File.Exists(gothic)) return;
        bool backslash = File.Exists(latin);
        var main = ImGui.ImFontConfig();
        if (backslash)
        {
            // MS Gothic draws the backslash as a yen sign, which breaks message control codes, so Consolas supplies it.
            // ImGui keeps this pointer, so it is never freed.
            uint* left = (uint*)NativeMemory.Alloc(3, sizeof(uint));
            left[0] = left[1] = 0x5C;
            left[2] = 0;
            main.GlyphExcludeRanges = left;
        }
        ImFontPtr font = io.Fonts.AddFontFromFileTTF(gothic, FontSize, main);
        ImGui.Destroy(main);
        if (font.IsNull) return;
        if (backslash)
        {
            var merged = ImGui.ImFontConfig();
            merged.MergeMode = true;
            merged.GlyphMinAdvanceX = merged.GlyphMaxAdvanceX = FontSize * 0.5f;
            io.Fonts.AddFontFromFileTTF(latin, FontSize, merged);
            ImGui.Destroy(merged);
        }
        FixedFont = font;
    }

    private static string? FindFont()
    {
        if (OperatingSystem.IsMacOS())
        {
            foreach (var name in new[] { "ヒラギノ角ゴシック W3.ttc", "ヒラギノ角ゴシック W4.ttc", "Hiragino Sans GB.ttc", "Arial Unicode.ttf", "AppleSDGothicNeo.ttc", "HelveticaNeue.ttc", "Helvetica.ttc" })
                if (FindMacFont(name) is { } path) return path;
            return null;
        }
        if (!OperatingSystem.IsWindows()) return null;
        string fontsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");
        foreach (var name in new[] { "YuGothM.ttc", "YuGothR.ttc", "meiryo.ttc", "msgothic.ttc", "msmincho.ttc", "segoeui.ttf" })
        {
            string p = Path.Combine(fontsDir, name);
            if (File.Exists(p)) return p;
        }
        return null;
    }

    // macOS stores Japanese filenames in NFD form on APFS/HFS+, so match both NFC and NFD.
    private static string? FindMacFont(string name)
    {
        string nfd = name.Normalize(System.Text.NormalizationForm.FormD);
        foreach (string dir in MacFontDirs)
        {
            string direct = Path.Combine(dir, name);
            if (File.Exists(direct)) return direct;
            string decomposed = Path.Combine(dir, nfd);
            if (File.Exists(decomposed)) return decomposed;
        }
        return null;
    }

    public static int Start(StartOptions options)
    {
        WindowPixelFormat.LoadDriver();

        var sink = new RuntimeLogger(consoleEnabled: false, fileLogging: true);
        var runtime = new RuntimeContext(sink);
        RuntimeContext.Install(runtime);
        var settings = AppSettings.Load(AppContext.BaseDirectory);
        if (!string.IsNullOrWhiteSpace(options.GameFolder)) settings.GameFolder = Path.GetFullPath(options.GameFolder);
        if (options.Tab != null) settings.ActiveTab = options.Tab;
        if (options.Map > 0) settings.MapId = options.Map;
        long shotAt = options.ShotFile == null ? 0
            : System.Diagnostics.Stopwatch.GetTimestamp() + (long)(options.ShotAfter * System.Diagnostics.Stopwatch.Frequency);
        var log = runtime.Log;
        UiScript? script = null;
        if (options.Script != null && (script = UiScript.Read(options.Script, out string wrong)) == null)
        {
            log.LogError(wrong);
            log.Close();
            return 2;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) WriteCrashLog("AppDomain", ex);
            if (options.Unattended) Environment.Exit(1);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            WriteCrashLog("Task", e.Exception);
            e.SetObserved();
        };

        SDL.SetHint(SDL.SDL_HINT_MOUSE_FOCUS_CLICKTHROUGH, "1");
        if (!SDL.Init((uint)(SDLInitFlags.Events | SDLInitFlags.Video)))
        {
            log.LogError("Could not initialize SDL.");
            log.Close();
            return 1;
        }

        SDLWindowPtr window = default;
        SDLGLContext glContext = default;
        ImGuiContextPtr guiContext = default;
        GL? gl = null;
        MainWindow? main = null;
        DisplayVBlank? vblank = null;
        bool sdlBackend = false, openGLBackend = false;
        DrawDataRenderer? renderer = null;
        int exitCode = 0;

        try
        {
            float primaryScale = SDL.GetDisplayContentScale(SDL.GetPrimaryDisplay());
            if (primaryScale <= 0f) primaryScale = 1f;
            float winScale = OperatingSystem.IsMacOS() ? 1f : MathF.Min(primaryScale, 1.5f);

            guiContext = ImGui.CreateContext();
            ImGui.SetCurrentContext(guiContext);

            var io = ImGui.GetIO();
            io.ConfigFlags |= ImGuiConfigFlags.NavEnableKeyboard;

            io.IniFilename = null;
            LinkWords();

            SetupFonts(io, log);

            using (var format = WindowPixelFormat.Find())
            {
                (window, glContext) = OpenWindow(winScale, format.Source, options.Width, options.Height);
                if (glContext.Handle == 0 && format.Source != 0) (window, glContext) = OpenWindow(winScale, 0, options.Width, options.Height);
            }
            if (glContext.Handle == 0)
            {
                log.LogError("Could not open the window: " + SDL.GetErrorS());
                return 1;
            }
            var windowId = SDL.GetWindowID(window);
            AppIcon.Apply(window);

            float scale = DisplayScale(window);

            Theme.Apply(ImGui.GetStyle(), scale, rounded: false);

            // Some drivers busy-wait on vsync. DisplayVBlank paces the frames instead.
            SDL.GLSetSwapInterval(0);

            ImGuiImplSDL3.SetCurrentContext(guiContext);
            if (!ImGuiImplSDL3.InitForOpenGL(
                    new Hexa.NET.ImGui.Backends.SDL3.SDLWindowPtr((Hexa.NET.ImGui.Backends.SDL3.SDLWindow*)window.Handle),
                    (void*)glContext.Handle))
            {
                log.LogError("Could not initialize the ImGui SDL3 backend.");
                return 1;
            }
            sdlBackend = true;

            gl = new GL(new BindingsContext(window, glContext));
            LogGraphics(gl, window, log);
            renderer = DrawDataRenderer.TryCreate(gl, log);
            if (renderer != null) CardTiles.Start(gl, log);
            if (renderer == null)
            {
                ImGuiImplOpenGL3.SetCurrentContext(guiContext);
                if (!ImGuiImplOpenGL3.Init(OperatingSystem.IsMacOS() ? "#version 330 core" : null))
                {
                    log.LogError("Could not initialize the ImGui OpenGL3 backend.");
                    return 1;
                }
                openGLBackend = true;
            }

            main = new MainWindow(runtime, settings, AppContext.BaseDirectory, keepState: !options.Unattended, readOnly: options.ReadOnly);
            int settled = 0;
            long scriptEnded = 0;
            main.Ask(options);
            vblank = new DisplayVBlank();
            if (vblank.Follow(window)) LogPacing(vblank, log);

            Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;

            SDLEvent sdlEvent = default;
            bool exiting = false;
            bool scaleChanged = false;
            bool displayChanged = false;
            bool rounded = false;
            bool paced = false;
            bool placed = false;
            double loggedCutOff = double.NaN;
            int loggedDivider = 1;

            double stopwatchFreq = System.Diagnostics.Stopwatch.Frequency;
            double ticksToNs = 1_000_000_000.0 / stopwatchFreq;

            string? frameTimesFile = Environment.GetEnvironmentVariable("AYUMU_FRAME_TIMES");
            var frameTimes = frameTimesFile != null ? new System.Text.StringBuilder() : null;
            long firstFrame = System.Diagnostics.Stopwatch.GetTimestamp();

            long restedSince = firstFrame;
            while (!exiting && !main.Closing)
            {
                long frameStart = System.Diagnostics.Stopwatch.GetTimestamp();
                _showAt = paced ? vblank.ShowAt : 0;

                FileDrop.Clear();
                while (SDL.PollEvent(ref sdlEvent))
                {
                    ImGuiImplSDL3.ProcessEvent((Hexa.NET.ImGui.Backends.SDL3.SDLEvent*)&sdlEvent);
                    if ((SDLEventType)sdlEvent.Type is SDLEventType.KeyDown or SDLEventType.MouseButtonDown or SDLEventType.MouseWheel or SDLEventType.MouseMotion)
                        restedSince = frameStart;
                    switch ((SDLEventType)sdlEvent.Type)
                    {
                        case SDLEventType.Terminating:
                            exiting = true;
                            break;
                        case SDLEventType.Quit:
                            main.AskToClose();
                            break;
                        case SDLEventType.WindowCloseRequested:
                            if (sdlEvent.Window.WindowID == windowId) main.AskToClose();
                            break;
                        case SDLEventType.WindowDisplayChanged:
                        case SDLEventType.WindowDisplayScaleChanged:
                            if (sdlEvent.Window.WindowID == windowId) (scaleChanged, displayChanged) = (true, true);
                            break;
                        case SDLEventType.WindowMoved:
                        case SDLEventType.WindowResized:
                            if (sdlEvent.Window.WindowID == windowId) displayChanged = true;
                            break;
                        case SDLEventType.WindowFocusGained:
                            if (sdlEvent.Window.WindowID == windowId) main.Refocused();
                            break;
                        case SDLEventType.DisplayAdded:
                        case SDLEventType.DisplayRemoved:
                        case SDLEventType.DisplayCurrentModeChanged:
                        case SDLEventType.DisplayMoved:
                        case SDLEventType.DisplayOrientation:
                        case SDLEventType.DisplayDesktopModeChanged:
                            displayChanged = true;
                            break;
                        case SDLEventType.MouseButtonDown:
                        case SDLEventType.MouseButtonUp:
                        case SDLEventType.MouseWheel:
                        case SDLEventType.KeyDown:
                        case SDLEventType.KeyUp:
                        case SDLEventType.TextInput:
                            main.NoteInput();
                            break;
                        case SDLEventType.MouseMotion when sdlEvent.Motion.State != 0:
                            main.NoteInput();
                            break;
                        case SDLEventType.DropFile when sdlEvent.Drop.Data != null:
                            FileDrop.Set(Marshal.PtrToStringUTF8((nint)sdlEvent.Drop.Data) ?? "", new System.Numerics.Vector2(sdlEvent.Drop.X, sdlEvent.Drop.Y));
                            break;
                    }
                }
                if (ImGui.GetIO().MouseDelta != System.Numerics.Vector2.Zero) restedSince = frameStart;
                Helper.ReclaimWhenIdle(System.Diagnostics.Stopwatch.GetElapsedTime(restedSince).TotalSeconds);


                if (((ulong)SDL.GetWindowFlags(window) & (ulong)SDLWindowFlags.Minimized) != 0)
                {
                    paced = false;
                    SDL.Delay(10);
                    continue;
                }

                gl.MakeCurrent();

                if (displayChanged)
                {
                    displayChanged = false;
                    placed = false;
                    string followed = vblank.Device;
                    double followedHz = vblank.RefreshHz;
                    if (vblank.Follow(window) && (followed != vblank.Device || followedHz != vblank.RefreshHz))
                    {
                        LogPacing(vblank, log);
                        (loggedCutOff, loggedDivider) = (double.NaN, 1);
                    }
                }

                if (scaleChanged)
                {
                    scaleChanged = false;
                    float next = DisplayScale(window);
                    if (MathF.Abs(next - scale) > 0.01f)
                    {
                        ResizeForScale(window, next / scale);
                        scale = next;
                        Theme.Apply(ImGui.GetStyle(), scale, rounded);
                    }
                }

                if (_showAt != 0 && !placed) placed = Place(window, vblank);
                if (!placed) _showAt = 0;

                if (main.RoundedCorners != rounded)
                {
                    rounded = main.RoundedCorners;
                    Theme.Apply(ImGui.GetStyle(), scale, rounded);
                }

                // The theme's colours are already sRGB. A driver or overlay that enables this turns dark colours grey.
                gl.Disable(GLEnableCap.FramebufferSrgb);
                gl.ClearColor(0.082f, 0.090f, 0.114f, 1f);
                gl.Clear(GLClearBufferMask.ColorBufferBit);

                if (openGLBackend) ImGuiImplOpenGL3.NewFrame();
                ImGuiImplSDL3.NewFrame();
                string? scriptShot = null;
                if (script != null && !main.Loading && ++settled > 40)
                {
                    scriptShot = script.Play(io, ImGui.GetTime());
                    if (script.Done && scriptEnded == 0) scriptEnded = System.Diagnostics.Stopwatch.GetTimestamp() + (long)(0.6 * stopwatchFreq);
                }
                ImGui.NewFrame();
                long buildStart = System.Diagnostics.Stopwatch.GetTimestamp();

                try
                {
                    main.Draw();
                }
                catch (Exception ex)
                {
                    exitCode = Failed(ex, log, options.Unattended);
                    // Don't end the frame. Draw stopped partway, so EndFrame would fail ImGui's Begin/End check. DestroyContext discards it anyway.
                    break;
                }

                ImGui.Render();
                ImGui.EndFrame();
                long built = System.Diagnostics.Stopwatch.GetTimestamp();


                if (renderer != null) renderer.Render(ImGui.GetDrawData());
                else ImGuiImplOpenGL3.RenderDrawData(ImGui.GetDrawData());
                if (frameTimes != null)
                {
                    long rendered = System.Diagnostics.Stopwatch.GetTimestamp();
                    frameTimes.Append(((buildStart - firstFrame) / stopwatchFreq).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)).Append(' ')
                              .Append(((built - buildStart) * 1000.0 / stopwatchFreq).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)).Append(' ')
                              .Append(((rendered - built) * 1000.0 / stopwatchFreq).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
                }
                if (ScreenGrab.Due() && ScreenGrab.Take() is { } grab) GrabRegion(gl, window, grab);
                if (scriptShot != null) SaveShot(gl, window, scriptShot, log);
                if (script != null)
                {
                    if (scriptEnded != 0 && System.Diagnostics.Stopwatch.GetTimestamp() >= scriptEnded)
                    {
                        if (options.ShotFile != null) SaveShot(gl, window, options.ShotFile, log);
                        exiting = true;
                    }
                }
                else if (shotAt != 0 && System.Diagnostics.Stopwatch.GetTimestamp() >= shotAt && !main.Loading)
                {
                    SaveShot(gl, window, options.ShotFile!, log);
                    exiting = true;
                }
                long waited = 0;
                ulong handOver = vblank.UntilHandOver();
                if (handOver > 0)
                {
                    gl.Flush();
                    long waitAt = System.Diagnostics.Stopwatch.GetTimestamp();
                    SDL.DelayNS(handOver);
                    waited = System.Diagnostics.Stopwatch.GetTimestamp() - waitAt;
                }
                gl.SwapBuffers();
                vblank.Drawn(System.Diagnostics.Stopwatch.GetTimestamp() - frameStart - waited);

                paced = vblank.Wait(BlankTimeoutMs);
                LogCutOff(vblank, ref loggedCutOff, log);
                LogDivider(vblank, ref loggedDivider, log);
                if (paced) continue;
                long frameBudgetTicks = (long)(stopwatchFreq / (vblank.RefreshHz >= 1 ? vblank.RefreshHz : 60.0));
                long elapsed = System.Diagnostics.Stopwatch.GetTimestamp() - frameStart;
                if (elapsed < frameBudgetTicks)
                    SDL.DelayNS((ulong)((frameBudgetTicks - elapsed) * ticksToNs));
            }
            if (frameTimes != null) File.WriteAllText(frameTimesFile!, frameTimes.ToString());
        }
        catch (Exception ex)
        {
            exitCode = Failed(ex, log, options.Unattended);
        }
        finally
        {
            vblank?.Dispose();
            main?.OnShutdown();
            CardTiles.Stop();
            renderer?.Dispose();
            if (openGLBackend) ImGuiImplOpenGL3.Shutdown();
            if (sdlBackend) ImGuiImplSDL3.Shutdown();
            if (guiContext.Handle != null) ImGui.DestroyContext(guiContext);
            gl?.Dispose();
            if (glContext.Handle != 0) SDL.GLDestroyContext(glContext);
            if (window.Handle != null) SDL.DestroyWindow(window);
            SDL.Quit();
            log.Close();
        }

        return exitCode;
    }

    private static void GrabRegion(GL gl, SDLWindowPtr window, ScreenGrab.Ask ask)
    {
        int width = 0, height = 0;
        SDL.GetWindowSizeInPixels(window, &width, &height);
        var points = ImGui.GetIO().DisplaySize;
        if (width <= 0 || height <= 0 || points.X <= 0f || points.Y <= 0f)
        {
            ask.Done([], 0, 0);
            return;
        }
        float scaleX = width / points.X, scaleY = height / points.Y;
        int left = Math.Clamp((int)MathF.Round(ask.Min.X * scaleX), 0, width), top = Math.Clamp((int)MathF.Round(ask.Min.Y * scaleY), 0, height);
        int right = Math.Clamp((int)MathF.Round((ask.Min.X + ask.Size.X) * scaleX), 0, width), bottom = Math.Clamp((int)MathF.Round((ask.Min.Y + ask.Size.Y) * scaleY), 0, height);
        int across = right - left, down = bottom - top;
        if (across <= 0 || down <= 0)
        {
            ask.Done([], 0, 0);
            return;
        }
        var pixels = new uint[across * down];
        fixed (uint* rows = pixels)
            gl.ReadPixels(left, height - bottom, across, down, GLPixelFormat.Rgba, GLPixelType.UnsignedByte, rows);
        var flipped = new uint[pixels.Length];
        for (int y = 0; y < down; y++)
            for (int x = 0; x < across; x++)
                flipped[y * across + x] = pixels[(down - 1 - y) * across + x] | 0xFF000000;
        ask.Done(flipped, across, down);
    }

    private static void SaveShot(GL gl, SDLWindowPtr window, string path, ILogger log)
    {
        int width = 0, height = 0;
        SDL.GetWindowSizeInPixels(window, &width, &height);
        if (width <= 0 || height <= 0) return;
        var pixels = new uint[width * height];
        fixed (uint* rows = pixels)
            gl.ReadPixels(0, 0, width, height, GLPixelFormat.Rgba, GLPixelType.UnsignedByte, rows);
        // OpenGL returns rows bottom to top, and the window's alpha isn't the picture's.
        var flipped = new uint[pixels.Length];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                flipped[y * width + x] = pixels[(height - 1 - y) * width + x] | 0xFF000000;
        try
        {
            Lcf.PngWriter.Save(path, flipped, width, height);
            log.Log($"Saved the window's picture to {path}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.LogError($"Could not save {path}: {ex.Message}");
        }
    }

    private static int Failed(Exception ex, ILogger log, bool unattended)
    {
        WriteCrashLog("UI", ex);
        log.LogError("Unhandled UI error: " + ex.Message);
        if (!unattended)
            NativeDialogs.ShowError(
                "Ayumu Yumeji hit an unexpected error and needs to close.\n\n" +
                "Full details are in crash.log, beside the executable. Include it when reporting the bug.\n\n" +
                ex.Message,
                "Ayumu Yumeji");
        return 1;
    }

    private static void WriteCrashLog(string source, Exception ex)
    {
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, "crash.log");
            File.AppendAllText(path,
                $"==== {DateTime.Now:yyyy-MM-dd HH:mm:ss} [{source}] ===={Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch {  }
    }

}


internal static class ScreenGrab
{
    internal sealed record Ask(System.Numerics.Vector2 Min, System.Numerics.Vector2 Size, int Wait, Action<uint[], int, int> Done);

    private static Ask? _ask;

    public static void Request(System.Numerics.Vector2 min, System.Numerics.Vector2 size, Action<uint[], int, int> done) => _ask = new Ask(min, size, 1, done);

    internal static bool Due()
    {
        if (_ask is not { } ask) return false;
        if (ask.Wait > 0)
        {
            _ask = ask with { Wait = ask.Wait - 1 };
            return false;
        }
        return true;
    }

    internal static Ask? Take()
    {
        var ask = _ask;
        _ask = null;
        return ask;
    }
}

internal unsafe class BindingsContext(SDLWindowPtr window, SDLGLContext context) : HexaGen.Runtime.IGLContext
{
    public nint Handle => (nint)window.Handle;
    public bool IsCurrent => SDL.GLGetCurrentContext() == context;
    public void Dispose() { }
    public nint GetProcAddress(string procName) => (nint)SDL.GLGetProcAddress(procName);
    public bool IsExtensionSupported(string extensionName) => SDL.GLExtensionSupported(extensionName);
    public void MakeCurrent() => SDL.GLMakeCurrent(window, context);
    public void SwapBuffers() => SDL.GLSwapWindow(window);
    public void SwapInterval(int interval) => SDL.GLSetSwapInterval(interval);
    public bool TryGetProcAddress(string procName, out nint procAddress)
    {
        procAddress = (nint)SDL.GLGetProcAddress(procName);
        return procAddress != 0;
    }
}
