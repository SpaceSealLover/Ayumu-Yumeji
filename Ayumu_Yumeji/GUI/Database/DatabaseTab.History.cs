using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private readonly UndoList<List<RecordEdit>> _steps = new();
    private Database? _historyOf;
    private uint _editing;

    private void Watch(Database db)
    {
        if (!ReferenceEquals(_historyOf, db))
        {
            (_historyOf, _editing) = (db, 0);
            _steps.Clear();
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
        if (step.Count > 0) _steps.Add(step, work.Settings.UndoSteps);
    }

    private void TakeBack(Database db, bool again)
    {
        Keep(db);
        if (_steps.Next(again) is not { } step) return;
        string name = string.Join(" and ", step.Select(Named));
        if (!step.TrueForAll(edit => edit.Holds(db, after: !again)))
        {
            work.Log.LogWarning($"Can't {(again ? "redo" : "undo")} the change to {name}: it has been changed since.");
            return;
        }
        db.SetRecording(false);
        foreach (var edit in step) edit.Apply(db, again);
        db.SetRecording(true);
        _steps.Move(again);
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
