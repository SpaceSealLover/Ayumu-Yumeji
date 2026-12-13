using System.Globalization;
using HexaGen.Runtime;

namespace Ayumu_Yumeji;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        AddUnpackedLibraryFolders();
        return GUI.ImGuiApp.Start(GUI.StartOptions.Parse(args));
    }

    private static void AddUnpackedLibraryFolders()
    {
        if (AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") is string folders)
            LibraryLoader.CustomLoadFolders.AddRange(folders.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
    }
}
