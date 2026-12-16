using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private readonly List<List<RecordEdit>> _undo = [], _redo = [];
    private Database? _historyOf;
    private uint _editing;

    private void Watch(Database db)
    {
        if (!ReferenceEquals(_historyOf, db))
        {
            (_historyOf, _editing) = (db, 0);
            _undo.Clear();
            _redo.Clear();
        }
        if (ImGui.IsMouseClicked(ImGuiMouseButton.Left) || ImGui.IsMouseClicked(ImGuiMouseButton.Right)) Keep(db);
        db.SetRecording(true);
    }

    private void Settle(Database db)
    {
        db.SetRecording(false);
        uint active = ImGuiP.GetActiveID();
        if (db.Recorded && active != 0 && (_editing == 0 || _editing == active)) _editing = active;
        else Keep(db);
    }

    private void Keep(Database db)
    {
        _editing = 0;
        if (!db.Recorded) return;
        var step = db.TakeEdits();
        if (step.Count == 0) return;
        _undo.Add(step);
        _redo.Clear();
        int most = work.Settings.UndoSteps;
        if (most > 0 && _undo.Count > most) _undo.RemoveRange(0, _undo.Count - most);
    }

    private void TakeBack(Database db, bool again)
    {
        Keep(db);
        var (from, to) = again ? (_redo, _undo) : (_undo, _redo);
        if (from.Count == 0) return;
        var step = from[^1];
        string name = string.Join(" and ", step.Select(Named));
        if (!step.TrueForAll(edit => edit.Holds(db, after: !again)))
        {
            work.Log.LogWarning($"Can't {(again ? "redo" : "undo")} the change to {name}: it has been changed since.");
            return;
        }
        from.RemoveAt(from.Count - 1);
        db.SetRecording(false);
        foreach (var edit in step) edit.Apply(db, again);
        db.SetRecording(true);
        to.Add(step);
        db.Refresh();
        work.GameChanged();
        var (section, id) = (step[0].Section, step[0].Ids[0]);
        if (section.IsTable) Ask(section, id);
        else (_showSection, _section) = (section, section);
        work.Log.Log($"{(again ? "Redid" : "Undid")} the change to {name}.");
    }

    private static string Named(RecordEdit edit) =>
        !edit.Section.IsTable ? edit.Section.Label
        : edit.Ids is [var id] ? $"{edit.Section.Label} {id:0000}"
        : $"{edit.Ids.Length} records in {edit.Section.Label}";
}
