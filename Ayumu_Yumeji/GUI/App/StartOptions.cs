namespace Ayumu_Yumeji.GUI;

internal sealed record StartOptions(string? GameFolder, string? Tab, int Map, int Event, int Command, float Zoom, string? Pane, string? Section,
                                    bool Scan, int Width, int Height, string? ShotFile, double ShotAfter, string? Script, bool ReadOnly)
{
    public bool Unattended => ShotFile != null || Script != null;

    public static StartOptions Parse(string[] args)
    {
        string? folder = null, tab = null, shot = null, pane = null, section = null, script = null;
        int map = 0, ev = 0, command = 0, width = 0, height = 0;
        bool scan = false, readOnly = false;
        double after = 6;
        float zoom = 0f;
        for (int i = 0; i < args.Length; i++)
        {
            string? Next() => i + 1 < args.Length ? args[++i] : null;
            switch (args[i])
            {
                case "--tab": tab = Next(); break;
                case "--map": _ = int.TryParse(Next(), out map); break;
                case "--event": _ = int.TryParse(Next(), out ev); break;
                case "--command": _ = int.TryParse(Next(), out command); break;
                case "--zoom":
                    _ = float.TryParse(Next(), System.Globalization.NumberStyles.Float,
                                       System.Globalization.CultureInfo.InvariantCulture, out zoom);
                    break;
                case "--pane": pane = Next(); break;
                case "--section": section = Next(); break;
                case "--scan": scan = true; break;
                case "--read-only": readOnly = true; break;
                case "--size":
                    if (Next()?.Split('x') is [var w, var h] && int.TryParse(w, out int wide) && int.TryParse(h, out int high) &&
                        wide >= 320 && high >= 240)
                        (width, height) = (wide, high);
                    break;
                case "--shot": shot = Next(); break;
                case "--do": script = Next(); break;
                case "--after":
                    _ = double.TryParse(Next(), System.Globalization.NumberStyles.Float,
                                        System.Globalization.CultureInfo.InvariantCulture, out after);
                    break;
                default:
                    if (!args[i].StartsWith("--", StringComparison.Ordinal)) folder ??= args[i];
                    break;
            }
        }
        return new StartOptions(folder, tab, map, ev, command, zoom, pane, section, scan, width, height, shot, after, script, readOnly);
    }
}
