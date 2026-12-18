using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class MainWindow
{
    private static readonly (string Title, (string Keys, string Does)[] Rows)[] HelpCards =
    [
        ("Anywhere",
        [
            ("Ctrl+P", "Go to a map, event, common event, switch, variable, or record"),
            ("Ctrl+Page Down\nCtrl+Page Up", "Next or previous tab"),
            ("Ctrl+Tab\nCtrl+Shift+Tab", "Next or previous window, such as a floating pane; hold Ctrl to see the list"),
            ("Tab\nShift+Tab", "Next or previous button or box"),
            ("Arrow keys", "Move to the button or box that way"),
            ("Space, Enter", "Press or tick what the keyboard is on; Enter in a box starts typing"),
            ("Esc", "Stop typing, or close a menu or picker"),
            ("Letters", "In name and file pickers, the BGM test, and the Resource manager, jump to the name that starts with them"),
        ]),
        ("Editor",
        [
            ("F5, F6, F7", "Lower layer, upper layer, events"),
            ("Ctrl+S", "Save the map"),
            ("Ctrl+Shift+S", "Save every changed map"),
            ("Ctrl+Z", "Undo"),
            ("Ctrl+Y\nCtrl+Shift+Z", "Redo"),
            ("Ctrl+Plus\nCtrl+Minus", "Zoom in or out; so does the mouse wheel"),
            ("Ctrl+0", "Fit the map to the view"),
            ("Ctrl+arrow keys", "Move the view; so does dragging with the right or middle button"),
            ("Alt+Left\nAlt+Right", "Back or forward through the maps and views you visited; so do the mouse's back and forward buttons"),
            ("Ctrl+W", "Close the map's tab; so does middle-clicking the tab"),
            ("Ctrl+Shift+T", "Reopen the last closed tab"),
            ("Ctrl+Shift+Page Down\nCtrl+Shift+Page Up", "Next or previous map tab"),
            ("Shift+F10, right-click", "On a map tab, open its menu"),
        ]),
        ("Drawing tiles",
        [
            ("Arrow keys", "Move the square cursor on the map"),
            ("Space", "Draw or fill at the cursor with the chosen tool"),
            ("Shift+arrow keys", "Size a selection, rectangle, or oval from the cursor"),
            ("I, right-click", "Pick up the tile under the cursor or the mouse, with any tool but Select"),
            ("Shift", "Hold while drawing to place tiles as they are, so water and terrain don't blend with what's around them"),
            ("Ctrl+click", "In the tiles, pick several one by one for Random"),
            ("Ctrl+X, Ctrl+C, Ctrl+V", "Cut, copy, or paste the selected area"),
            ("Del", "Clear the selected area"),
            ("Ctrl+A", "Select the whole map"),
        ]),
        ("Events on the map",
        [
            ("Arrow keys", "Move the square cursor on the map"),
            ("Space, click", "Select the event on the square"),
            ("Ctrl+click", "Add an event to the selection, or take it out"),
            ("Shift+arrow keys", "Move the selected events; so does dragging them"),
            ("Enter, double-click", "On an empty square, add an event; on an event that teleports, go where it leads"),
            ("Shift+F10, right-click", "Open the square's menu"),
            ("Ctrl+X, Ctrl+C, Ctrl+V", "Cut, copy, or paste the selected events"),
            ("Del", "Delete the selected events"),
            ("Ctrl+A", "Select every event"),
            ("Esc", "Deselect the events"),
            ("Ctrl+drag", "With Select on, add the events in the box to the selection"),
        ]),
        ("Map Tree and Properties",
        [
            ("Enter", "In the Map Tree, open the map"),
            ("Shift+F10, right-click", "In the Map Tree, add, rename, move, copy, delete, or shift a map"),
            ("Del", "In the Map Tree, delete the map"),
            ("Enter, double-click", "In the list of events, open the event on the Event tab"),
            ("Ctrl+A", "In the list of events, select every event"),
            ("Ctrl+X, Ctrl+C, Ctrl+V", "In the list of events or encounters, cut, copy, or paste"),
            ("Del", "In the list of events or encounters, delete"),
        ]),
        ("Event commands",
        [
            ("Enter, double-click", "Edit the command, or add one on an empty line"),
            ("Ins", "Add a command above the line"),
            ("Del", "Delete the chosen commands"),
            ("Ctrl+X, Ctrl+C", "Cut or copy the chosen commands"),
            ("Ctrl+V", "Paste above the line"),
            ("Ctrl+A", "Choose every command"),
            ("Shift+click", "Choose every line up to this one"),
            ("Ctrl+click, Ctrl+Space", "Choose a line, or take it out"),
            ("Ctrl+H", "Replace in the chosen commands"),
            ("Shift+F10, right-click", "Open the line's menu"),
            ("F1", "In As TKcode, show what the numbers on the line mean"),
            ("Ctrl+T", "In Add from TKcode, turn the chosen lines into Show text"),
            ("Del", "In a move route, delete the chosen move"),
        ]),
        ("Database",
        [
            ("Ctrl+S", "Save the database"),
            ("Ctrl+Z", "Undo"),
            ("Ctrl+Y\nCtrl+Shift+Z", "Redo"),
            ("F4, F5", "Previous or next record"),
            ("Ctrl+click, Shift+click", "Select several records"),
            ("Ctrl+A", "Select every record in the list"),
            ("Ctrl+C, Ctrl+V", "Copy or paste the selected records"),
            ("Del", "Reset the selected records to a new record's defaults"),
            ("Del", "Inside a record, remove the line the keyboard is on, or the chosen cell of an animation"),
            ("Space", "In Tilesets, change the passage of the tile the keyboard is on"),
            ("Shift+arrow keys", "In Tilesets, open or close one side of the tile"),
        ]),
        ("Explorer",
        [
            ("Ctrl+F", "Find a map by its name or number"),
            ("Arrow keys", "Select the nearest map that way"),
            ("Enter, double-click", "Open the map in the Editor"),
            ("Shift+F10, right-click", "Open the map's menu"),
            ("Esc", "Deselect the map"),
            ("Ctrl+click", "See the routes from the selected map to another"),
            ("F", "Fit every shown map in the view"),
            ("Home", "Go to the Start/Center map"),
            ("S", "Make the selected map the Start/Center"),
            ("C", "Connections only: the selected map and the maps it leads to or that lead to it"),
            ("Ctrl+C", "Connections only, out: the maps it leads to"),
            ("Alt+C", "Connections only, in: the maps that lead to it"),
            ("R", "Routes only: the maps on ticked routes"),
            ("Ctrl+R", "Tick all routes"),
            ("B", "Bookmark the selected map"),
            ("D", "Mark the selected map as a debug room"),
            ("Alt+Left\nAlt+Right", "Back or forward; so do the mouse's back and forward buttons"),
            ("Drag, mouse wheel", "Move or zoom the view"),
            ("Del, right-click", "In Show..., take a colour off the colour bar"),
        ]),
        ("Other tabs",
        [
            ("Enter, double-click", "In Search and Problems, open the result"),
            ("Ctrl+S", "In Save and Translation, save"),
            ("Ctrl+Enter", "In a translation, go to the next untranslated or changed entry"),
            ("Esc", "In a translation, stop typing and keep what you typed"),
            ("F9", "In a test play, show the switches and variables"),
            ("Ctrl", "In a test play, hold to walk through walls"),
        ]),
    ];

    private static readonly string[] HelpKeys = [.. HelpCards.SelectMany(card => card.Rows.Select(row => row.Keys))];

    private static readonly (string Name, string Url, string Text)[] MadeWith =
    [
        ("Dear ImGui", "https://github.com/ocornut/imgui", "By Omar Cornut, under the MIT License"),
        ("Hexa.NET", "https://github.com/HexaEngine", "Its ImGui, SDL and OpenGL bindings, by Juna Meinhold, under the MIT License"),
        ("SDL", "https://www.libsdl.org", "By Sam Lantinga, under the zlib License"),
        ("Tomlyn", "https://github.com/xoofx/Tomlyn", "By Alexandre Mutel, under the BSD 2-Clause License"),
        (".NET", "https://dotnet.microsoft.com", "By the .NET Foundation, under the MIT License"),
    ];

    private static readonly (string Name, string Url, string Text)[] ThanksTo =
    [
        ("EasyRPG", "https://easyrpg.org",
            "liblcf, for how the RPG Maker files are laid out; EasyRPG Player, for playtesting; and EasyRPG Editor, whose project files Ayumu Yumeji opens and makes"),
        ("Maniac Patch commands", "https://jetrotal.github.io/CSA/", "jetrotal's reference to the commands of the Maniac Patch by BingShan, for how they are laid out"),
        ("TkoolBridge", "http://suppy.bob.buttobi.net/tool/tb.html", "By すっぴぃ; the As TKcode view reads and writes its TKcode"),
        ("Yume 2kki Explorer", "https://explorer.yume.wiki", "By Flashfyre; the Explorer is modelled on it"),
    ];

    private static readonly string[] AboutNames = ["Made by", "Source code", "Licence", "Settings", .. MadeWith.Select(m => m.Name), .. ThanksTo.Select(t => t.Name)];

    private const string Author = "https://github.com/wlfn1116", Source = "https://github.com/wlfn1116/Ayumu-Yumeji",
        Licence = "https://www.gnu.org/licenses/gpl-3.0.html";

    private string _helpFilter = "";

    private void DrawHelp(float width)
    {
        var style = ImGui.GetStyle();
        ImGui.SetNextItemWidth(-(ClearButtonSize + style.ItemInnerSpacing.X));
        InputHint("##help_filter", FittingHint("Filter by key or what it does", "Filter"), ref _helpFilter, 128);
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ClearButton("×##clear_help_filter", "Clear the filter", ref _helpFilter);

        string[] words = _helpFilter.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        float column = LabelWidth(HelpKeys) + style.ItemSpacing.X;
        bool any = false;
        for (int card = 0; card < HelpCards.Length; card++)
        {
            var (title, rows) = HelpCards[card];
            bool open = false;
            foreach (var (keys, does) in rows)
            {
                if (!HelpShows(words, title, keys, does)) continue;
                if (!open) BeginCard("##help_" + card, width, title);
                open = true;
                InfoRow(column, keys, does);
            }
            if (open) EndCard();
            any |= open;
        }
        if (!any) ColoredText(Gray, "Nothing matches.");
    }

    private static bool HelpShows(string[] words, string title, string keys, string does)
    {
        foreach (string word in words)
            if (!title.Contains(word, StringComparison.OrdinalIgnoreCase) && !keys.Contains(word, StringComparison.OrdinalIgnoreCase) &&
                !does.Contains(word, StringComparison.OrdinalIgnoreCase))
                return false;
        return true;
    }

    private static void DrawAbout(float width)
    {
        float column = LabelWidth(AboutNames) + ImGui.GetStyle().ItemSpacing.X;

        BeginCard("##set_about", width, "About");
        ImGui.TextUnformatted(AppInfo.NameAndVersion);
        ColoredText(Gray, "A viewer and editor for RPG Maker 2000 and 2003 games and their saves.");
        ImGui.Spacing();
        InfoRow(column, "Made by", "wlfn", textUrl: Author);
        InfoRow(column, "Source code", "github.com/wlfn1116/Ayumu-Yumeji", textUrl: Source);
        InfoRow(column, "Licence", "GNU General Public License version 3", textUrl: Licence);
        InfoRow(column, "Settings", "Saved in settings.toml next to the program");
        EndCard();

        BeginCard("##about_made_with", width, "Made with");
        foreach (var (name, url, text) in MadeWith) InfoRow(column, name, text, url);
        EndCard();

        BeginCard("##about_thanks", width, "Thanks to");
        foreach (var (name, url, text) in ThanksTo) InfoRow(column, name, text, url);
        EndCard();
    }

    private static void InfoRow(float column, string name, string text, string? nameUrl = null, string? textUrl = null)
    {
        float x = ImGui.GetCursorPosX();
        if (nameUrl == null) ImGui.TextUnformatted(name);
        else ImGui.TextLinkOpenURL(name, nameUrl);
        ImGui.SameLine(x + column);
        if (textUrl == null) ImGui.TextWrapped(text);
        else ImGui.TextLinkOpenURL(text, textUrl);
    }
}
