using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private void DrawClass(Game game, Database db, ChunkList record)
    {
        var def = LcfSchema.Struct("Class");
        var cls = _form.On(def, record);
        short[] curves = _form.Shorts(def, record, "parameters");
        int levels = curves.Length / CurveEditor.Names.Length, top = Levels(levels);
        BeginPage(54f, 354f, 268f, 150f);

        Panel([1f], [0f, 1f, 0f, 0f], 16f);
        Box("Name", 0, 0);
        cls.TextBox("name");
        EndBox();
        Box("Parameter curves", 0, 1);
        if (levels == 0)
        {
            ImGui.BeginDisabled(work.ReadOnly);
            if (ImGui.Button("Create curves")) _form.SetShorts(def, record, "parameters", new short[top * CurveEditor.Names.Length]);
            ImGui.EndDisabled();
        }
        else if (_curves.Draw(ImGui.GetID("parameters"), curves, levels, game.Runtime, _form.Is2003, Inner, Rest(Em(9f)), locked: work.ReadOnly) is { } drawn)
            _form.SetShorts(def, record, "parameters", drawn);
        EndBox();
        Box("Options", 0, 2);
        DrawActorOptions(cls, "Auto battle");
        EndBox();
        Box("Experience curve", 0, 3);
        DrawExperience(cls);
        EndBox();

        Panel([1f], [0f, 0f, 1f]);
        Box("Animations", 0, 0);
        DrawBattleset(game, db, cls, "battler_animation", Em(6f));
        EndBox();
        Box("Battle commands", 0, 1);
        DrawBattleCommands(cls);
        EndBox();
        Box("Skills", 0, 2);
        DrawLearned(cls, Rest(Em(5f), 1), top);
        EndBox();

        Panel([1f], [193f, 217f]);
        Box("State rate", 0, 0);
        cls.RankList("state_ranks", Rest(Em(3f)));
        EndBox();
        Box("Element rate", 0, 1);
        cls.RankList("attribute_ranks", Rest(Em(3f)));
        EndBox();
        EndPage();
    }

    private void DrawBattleset(Game game, Database db, Bound of, string key, float height)
    {
        int id = of.Int(key), to = id;
        BattlerPreview(game, db, id, weapons: false, 0, new Vector2(Inner, height));
        if (_form.Pick(Id("##", key), "BattlerAnimation", ref to, Fill, none: true)) of.Set(key, to);
    }

    private void DrawBattleCommands(Bound of)
    {
        var field = of.Def.Field("battle_commands")!;
        var held = of.Record.Get(field.Id);
        if (!Nullable.Equals(held, _battleCommandsFrom) || _battleCommands == null)
        {
            _battleCommandsFrom = held;
            _battleCommands = [.. LcfValue.Numbers(of.Record, field).Where(command => command > 0).Take(Game.BattleCommandSlots)];
        }
        int[] commands = _battleCommands;
        for (int slot = 0; slot < Game.BattleCommandSlots; slot++)
        {
            int command = slot < commands.Length ? commands[slot] : 0;
            ImGui.BeginDisabled(slot > commands.Length);
            bool picked = _form.Pick(BattleCommandIds[slot], "BattleCommand", ref command, Fill, none: true);
            ImGui.EndDisabled();
            if (!picked) continue;
            int[] to = command == 0 ? [.. commands[..slot], .. commands[(slot + 1)..]] : slot < commands.Length ? [.. commands] : [.. commands, command];
            if (command != 0) to[slot] = command;
            LcfValue.SetNumbers(of.Record, field, Game.BattleCommandList(to));
            _form.Touched = true;
        }
    }

    private static readonly string[] BattleCommandIds = ["##command1", "##command2", "##command3", "##command4", "##command5", "##command6"];
    private ReadOnlyMemory<byte>? _battleCommandsFrom;
    private int[]? _battleCommands;
}
