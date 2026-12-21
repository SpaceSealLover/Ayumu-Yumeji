using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
#if !WINDOWS
using Hexa.NET.SDL3;
#endif

namespace Ayumu_Yumeji.GUI;

internal static class NativeDialogs
{
    public static Queue<string> Scripted { get; } = new();

    private static bool TakeScripted(out string path) => Scripted.TryDequeue(out path!);

#if WINDOWS
    // IFileDialog needs an STA thread. Program.Main runs on one.
    public static bool PickFolder(string? initial, out string path) =>
        TakeScripted(out path) || Pick(FosPickFolders | FosForceFileSystem | FosPathMustExist, initial, null, out path);

    public static bool PickFile(string? initial, string name, string spec, out string path) =>
        TakeScripted(out path) || Pick(FosForceFileSystem | FosPathMustExist | FosFileMustExist, initial,
             [new FilterSpec { Name = name, Spec = spec }, new FilterSpec { Name = "All files (*.*)", Spec = "*.*" }], out path);

    public static bool SaveAnyFile(string? folder, string name, out string path) =>
        TakeScripted(out path) || SaveFile(folder, name, [new FilterSpec { Name = "All files (*.*)", Spec = "*.*" }], "", out path);

    public static bool SavePngFile(string? folder, string name, out string path) =>
        TakeScripted(out path) || SaveFile(folder, name, PngFilters, "png", out path);

    public static bool SaveTextFile(string? folder, string name, out string path) =>
        TakeScripted(out path) || SaveFile(folder, name, TextFilters, "txt", out path);

    public static bool SaveTypedFile(string? folder, string name, (string Name, string Spec)[] types, out string path, out int type)
    {
        type = 0;
        if (TakeScripted(out path)) return true;
        int chosen = 0;
        var filters = types.Select(t => new FilterSpec { Name = t.Name, Spec = t.Spec }).ToArray();
        bool picked = Show(ClsidFileSaveDialog, FosOverwritePrompt | FosForceFileSystem | FosPathMustExist, filters,
                           dialog =>
                           {
                               SetFolder(dialog, folder);
                               dialog.SetFileName(name);
                           }, out path,
                           dialog =>
                           {
                               dialog.GetFileTypeIndex(out uint index);
                               chosen = (int)index - 1;
                           });
        type = Math.Clamp(chosen, 0, types.Length - 1);
        return picked;
    }

    private static bool SaveFile(string? folder, string name, FilterSpec[] filters, string extension, out string path) =>
        Show(ClsidFileSaveDialog, FosOverwritePrompt | FosForceFileSystem | FosPathMustExist, filters,
             dialog =>
             {
                 if (extension.Length > 0) dialog.SetDefaultExtension(extension);
                 SetFolder(dialog, folder);
                 dialog.SetFileName(name);
             }, out path);

    public static void ShowError(string text, string caption) =>
        MessageBoxW(GetActiveWindow(), text, caption, MbOk | MbIconError);

    private static readonly FilterSpec[] TextFilters =
    [
        new() { Name = "Text file (*.txt)", Spec = "*.txt" },
        new() { Name = "All files (*.*)", Spec = "*.*" },
    ];

    private static readonly FilterSpec[] PngFilters =
    [
        new() { Name = "PNG image (*.png)", Spec = "*.png" },
        new() { Name = "All files (*.*)", Spec = "*.*" },
    ];

    private static bool Pick(uint options, string? initial, FilterSpec[]? filters, out string path) =>
        Show(ClsidFileOpenDialog, options, filters, dialog => ApplyInitial(dialog, initial), out path);

    [UnconditionalSuppressMessage("Trimming", "IL2050",
        Justification = "IFileDialog and IShellItem are rooted below.")]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(IFileDialog))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(IShellItem))]
    private static bool Show(Guid kind, uint options, FilterSpec[]? filters, Action<IFileDialog> prepare, out string path,
                             Action<IFileDialog>? read = null)
    {
        path = string.Empty;
        var clsid = kind;
        var iid = IidFileDialog;
        if (CoCreateInstance(ref clsid, IntPtr.Zero, ClsctxInprocServer, ref iid, out IFileDialog dialog) < 0)
            return false;

        try
        {
            dialog.GetOptions(out uint current);
            dialog.SetOptions(current | options);
            if (filters != null)
                dialog.SetFileTypes((uint)filters.Length, filters);
            prepare(dialog);

            // Show returns an error HRESULT when the user cancels.
            if (dialog.Show(GetActiveWindow()) != 0)
                return false;
            read?.Invoke(dialog);

            dialog.GetResult(out IShellItem item);
            try
            {
                item.GetDisplayName(SigdnFileSysPath, out IntPtr name);
                if (name == IntPtr.Zero)
                    return false;
                try { path = Marshal.PtrToStringUni(name) ?? string.Empty; }
                finally { Marshal.FreeCoTaskMem(name); }
                return path.Length > 0;
            }
            finally { Marshal.ReleaseComObject(item); }
        }
        // A failed HRESULT can also come back as the exception the runtime maps it to.
        catch (Exception ex) when (ex is COMException or ArgumentException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
        finally { Marshal.ReleaseComObject(dialog); }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2050",
        Justification = "IShellItem is rooted on Show.")]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(IShellItem))]
    private static void ApplyInitial(IFileDialog dialog, string? initial)
    {
        if (string.IsNullOrWhiteSpace(initial))
            return;

        bool isFile = File.Exists(initial);
        string? folder = Directory.Exists(initial) ? initial : Path.GetDirectoryName(initial);
        if (isFile)
            dialog.SetFileName(Path.GetFileName(initial));
        SetFolder(dialog, folder);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2050",
        Justification = "IShellItem is rooted on Show.")]
    [DynamicDependency(DynamicallyAccessedMemberTypes.All, typeof(IShellItem))]
    private static void SetFolder(IFileDialog dialog, string? folder)
    {
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            return;

        var iid = IidShellItem;
        if (SHCreateItemFromParsingName(folder, IntPtr.Zero, ref iid, out IShellItem item) < 0)
            return;
        try { dialog.SetFolder(item); }
        finally { Marshal.ReleaseComObject(item); }
    }

    private static readonly Guid ClsidFileOpenDialog = new("dc1c5a9c-e88a-4dde-a5a1-60f82a20aef7");
    private static readonly Guid ClsidFileSaveDialog = new("c0b4e2f3-ba21-4773-8dba-335ec946eb8b");
    private static readonly Guid IidFileDialog = new("42f85136-db7e-439c-85f1-e4075d135fc8");
    private static readonly Guid IidShellItem = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");

    private const uint ClsctxInprocServer = 1;
    private const uint FosOverwritePrompt = 0x2;
    private const uint FosPickFolders = 0x20;
    private const uint FosForceFileSystem = 0x40;
    private const uint FosPathMustExist = 0x800;
    private const uint FosFileMustExist = 0x1000;
    private const uint SigdnFileSysPath = 0x80058000;
    private const uint MbOk = 0x0;
    private const uint MbIconError = 0x10;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FilterSpec
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string Name;
        [MarshalAs(UnmanagedType.LPWStr)] public string Spec;
    }

    // Methods must stay in vtable order, IModalWindow first, then IFileDialog. The members the open and save
    // dialogs add after it are left out because nothing calls them.
    [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileDialog
    {
        [PreserveSig] int Show(IntPtr owner);
        void SetFileTypes(uint count, [MarshalAs(UnmanagedType.LPArray)] FilterSpec[] filters);
        void SetFileTypeIndex(uint index);
        void GetFileTypeIndex(out uint index);
        void Advise(IntPtr events, out uint cookie);
        void Unadvise(uint cookie);
        void SetOptions(uint options);
        void GetOptions(out uint options);
        void SetDefaultFolder(IShellItem item);
        void SetFolder(IShellItem item);
        void GetFolder(out IShellItem item);
        void GetCurrentSelection(out IShellItem item);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
        void GetResult(out IShellItem item);
        void AddPlace(IShellItem item, int place);
        void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
        void Close(int result);
        void SetClientGuid(ref Guid guid);
        void ClearClientData();
        void SetFilter(IntPtr filter);
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out IntPtr result);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint form, out IntPtr name);
        void GetAttributes(uint mask, out uint attributes);
        void Compare(IShellItem other, uint hint, out int order);
    }

    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IFileDialog dialog);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

    [DllImport("user32.dll")]
    private static extern IntPtr GetActiveWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);
#else
    private const long NsModalResponseOk = 1;

    public static bool PickFolder(string? initial, out string path) =>
        TakeScripted(out path) || (OperatingSystem.IsMacOS() && MacOpenPanel(folder: true, initial, null, out path));

    public static bool PickFile(string? initial, string name, string spec, out string path) =>
        TakeScripted(out path) || (OperatingSystem.IsMacOS() && MacOpenPanel(folder: false, initial, Extensions(spec), out path));

    public static bool SaveAnyFile(string? folder, string name, out string path) =>
        TakeScripted(out path) || (OperatingSystem.IsMacOS() && MacSavePanel(folder, name, [], out path));

    public static bool SavePngFile(string? folder, string name, out string path) =>
        TakeScripted(out path) || (OperatingSystem.IsMacOS() && MacSavePanel(folder, name, ["png"], out path));

    public static bool SaveTextFile(string? folder, string name, out string path) =>
        TakeScripted(out path) || (OperatingSystem.IsMacOS() && MacSavePanel(folder, name, ["txt"], out path));

    public static bool SaveTypedFile(string? folder, string name, (string Name, string Spec)[] types, out string path, out int type)
    {
        type = 0;
        if (TakeScripted(out path)) return true;
        if (!OperatingSystem.IsMacOS() || types.Length == 0) return false;
        string[] exts = [.. types.SelectMany(t => Extensions(t.Spec)).Distinct(StringComparer.OrdinalIgnoreCase)];
        if (!MacSavePanel(folder, name, exts, out path)) return false;
        string chosen = Path.GetExtension(path).TrimStart('.');
        if (chosen.Length > 0)
            for (int i = 0; i < types.Length; i++)
                if (Extensions(types[i].Spec).Contains(chosen, StringComparer.OrdinalIgnoreCase))
                {
                    type = i;
                    break;
                }
        return true;
    }

    public static void ShowError(string text, string caption) =>
        SDL.ShowSimpleMessageBox((uint)SDLMessageBoxFlags.Error, caption, text, default);

    private static string[] Extensions(string spec)
    {
        if (string.IsNullOrWhiteSpace(spec) || spec == "*" || spec == "*.*") return [];
        var list = new List<string>();
        foreach (string part in spec.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string ext = part.TrimStart('*').TrimStart('.');
            if (ext.Length > 0 && ext != "*") list.Add(ext);
        }
        return [.. list];
    }

    private static bool MacOpenPanel(bool folder, string? initial, string[]? extensions, out string path)
    {
        path = string.Empty;
        nint pool = objc_autoreleasePoolPush();
        try
        {
            nint panel = MsgSendNint(Cls("NSOpenPanel"), Sel("openPanel"));
            if (panel == 0) return false;
            MsgSendVoidBool(panel, Sel("setCanChooseDirectories:"), folder);
            MsgSendVoidBool(panel, Sel("setCanChooseFiles:"), !folder);
            MsgSendVoidBool(panel, Sel("setAllowsMultipleSelection:"), false);
            MsgSendVoidBool(panel, Sel("setCanCreateDirectories:"), folder);
            MsgSendVoidBool(panel, Sel("setResolvesAliases:"), true);

            if (!folder && extensions is { Length: > 0 })
                SetAllowedFileTypes(panel, extensions);

            SetDirectory(panel, initial, isSave: false);

            long result = MsgSendLong(panel, Sel("runModal"));
            if (result != NsModalResponseOk) return false;
            nint url = MsgSendNint(panel, Sel("URL"));
            path = UrlPath(url);
            return path.Length > 0;
        }
        finally
        {
            objc_autoreleasePoolPop(pool);
        }
    }

    private static bool MacSavePanel(string? folder, string name, string[] extensions, out string path)
    {
        path = string.Empty;
        nint pool = objc_autoreleasePoolPush();
        try
        {
            nint panel = MsgSendNint(Cls("NSSavePanel"), Sel("savePanel"));
            if (panel == 0) return false;
            MsgSendVoidBool(panel, Sel("setCanCreateDirectories:"), true);
            if (!string.IsNullOrEmpty(name))
                MsgSendVoidNint(panel, Sel("setNameFieldStringValue:"), NsString(name));

            if (extensions.Length > 0)
            {
                SetAllowedFileTypes(panel, extensions);
                MsgSendVoidBool(panel, Sel("setAllowsOtherFileTypes:"), true);
            }

            SetDirectory(panel, folder, isSave: true);

            long result = MsgSendLong(panel, Sel("runModal"));
            if (result != NsModalResponseOk) return false;
            nint url = MsgSendNint(panel, Sel("URL"));
            path = UrlPath(url);
            return path.Length > 0;
        }
        finally
        {
            objc_autoreleasePoolPop(pool);
        }
    }

    private static void SetDirectory(nint panel, string? initial, bool isSave)
    {
        if (string.IsNullOrWhiteSpace(initial)) return;
        string? folder = Directory.Exists(initial) ? initial : Path.GetDirectoryName(initial);
        if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder))
        {
            nint url = MsgSendNintNintBool(Cls("NSURL"), Sel("fileURLWithPath:isDirectory:"), NsString(folder), true);
            if (url != 0) MsgSendVoidNint(panel, Sel("setDirectoryURL:"), url);
        }
        if (!isSave && File.Exists(initial))
            MsgSendVoidNint(panel, Sel("setNameFieldStringValue:"), NsString(Path.GetFileName(initial)));
    }

    private static void SetAllowedFileTypes(nint panel, string[] extensions)
    {
        nint array = MsgSendNint(Cls("NSMutableArray"), Sel("array"));
        if (array == 0) return;
        nint utTypeClass = Cls("UTType");
        bool useUtType = utTypeClass != 0 && MsgSendBoolNint(utTypeClass, Sel("respondsToSelector:"), Sel("typeWithFilenameExtension:"));
        foreach (string ext in extensions)
        {
            if (useUtType)
            {
                nint type = MsgSendNintNint(utTypeClass, Sel("typeWithFilenameExtension:"), NsString(ext));
                if (type != 0) MsgSendVoidNint(array, Sel("addObject:"), type);
            }
            else
            {
                MsgSendVoidNint(array, Sel("addObject:"), NsString(ext));
            }
        }
        if (MsgSendLong(array, Sel("count")) == 0) return;
        nint selector = useUtType ? Sel("setAllowedContentTypes:") : Sel("setAllowedFileTypes:");
        if (MsgSendBoolNint(panel, Sel("respondsToSelector:"), selector))
            MsgSendVoidNint(panel, selector, array);
    }

    private static string UrlPath(nint url)
    {
        if (url == 0) return string.Empty;
        nint nsPath = MsgSendNint(url, Sel("path"));
        if (nsPath == 0) return string.Empty;
        nint utf8 = MsgSendNint(nsPath, Sel("UTF8String"));
        return utf8 != 0 ? Marshal.PtrToStringUTF8(utf8) ?? string.Empty : string.Empty;
    }

    private static nint NsString(string text)
    {
        byte[] utf8 = System.Text.Encoding.UTF8.GetBytes(text + "\0");
        unsafe
        {
            fixed (byte* ptr = utf8)
                return MsgSendNintPtr(Cls("NSString"), Sel("stringWithUTF8String:"), (nint)ptr);
        }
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
    private static extern nint MsgSendNint(nint receiver, nint selector);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern nint MsgSendNintPtr(nint receiver, nint selector, nint arg1);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern nint MsgSendNintNint(nint receiver, nint selector, nint arg1);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern nint MsgSendNintNintBool(nint receiver, nint selector, nint arg1, [MarshalAs(UnmanagedType.I1)] bool arg2);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern long MsgSendLong(nint receiver, nint selector);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool MsgSendBoolNint(nint receiver, nint selector, nint arg1);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern void MsgSendVoidNint(nint receiver, nint selector, nint arg1);

    [DllImport("/usr/lib/libobjc.dylib", EntryPoint = "objc_msgSend")]
    private static extern void MsgSendVoidBool(nint receiver, nint selector, [MarshalAs(UnmanagedType.I1)] bool arg1);
#endif
}
