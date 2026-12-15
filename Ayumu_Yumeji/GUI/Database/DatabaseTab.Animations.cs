using System.Numerics;
using Hexa.NET.ImGui;
using static Ayumu_Yumeji.GUI.UI;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed partial class DatabaseTab
{
    private static readonly string[] AnimationScopes = ["Single", "Screen"], AnimationPositions = ["Head", "Center", "Feet"],
                                     AnimationFlashes = ["None", "Target", "Screen"];
    private static readonly string[] AnimationNumbers = [.. Enumerable.Range(0, 100).Select(n => n.ToString())];
    private static readonly StructDef AnimationFrameDef = LcfSchema.Struct("AnimationFrame"), AnimationCellDef = LcfSchema.Struct("AnimationCellData"),
                                      AnimationTimingDef = LcfSchema.Struct("AnimationTiming"), AnimationSoundDef = LcfSchema.Struct("Sound");
    private static readonly ChunkList AnimationNothing = [];
    private const int AnimationCells = 8;
    private const int AnimationToLast = int.MaxValue;

    private struct TweenSetup()
    {
        public int First = 1, Last = AnimationToLast, FirstCell = 1, LastCell = AnimationCells;
        public bool Pattern = true, Place = true, Tone = true;
    }

    private struct FrameSetup()
    {
        public int First = 1, Last = AnimationToLast, To = 1;
        public bool Clear;
    }

    private sealed class BatchSetup
    {
        public readonly HashSet<int> Frames = [];
        public readonly bool[] Cells = new bool[AnimationCells];
        public bool Pattern, Zoom, Transparency, Color;
        public int PatternTo = 1, ZoomTo = 100, TransparencyTo, Red = 100, Green = 100, Blue = 100, Gray = 100;

        public void Take(BatchSetup other)
        {
            Frames.Clear();
            Frames.UnionWith(other.Frames);
            other.Cells.CopyTo(Cells, 0);
            (Pattern, Zoom, Transparency, Color) = (other.Pattern, other.Zoom, other.Transparency, other.Color);
            (PatternTo, ZoomTo, TransparencyTo) = (other.PatternTo, other.ZoomTo, other.TransparencyTo);
            (Red, Green, Blue, Gray) = (other.Red, other.Green, other.Blue, other.Gray);
        }
    }

    private ChunkList? _animationFor;
    private int _animationFrame = 1, _animationCell, _animationTiming;
    private readonly GridCursor _cellCursor = new(), _patternCursor = new();
    private int _cellsShown;
    private (Vector2 At, Vector2 Pivot)? _cellMenuAt;
    private bool _animationShowFrame;
    private ReadOnlyMemory<byte>? _animationFramesFrom;
    private int _animationLast;
    private int _animationCount;
    private bool _animationCounting;
    private double _animationPlayFrom = -1.0;
    private int _animationPlayed, _animationTargetFlash, _animationScreenFlash;
    private string _animationSound = "";
    private int _animationTarget = 1;
    private (string Path, Texture? Shape) _animationTargetShape = ("", null);
    private TweenSetup _tween = new(), _tweenKept = new();
    private FrameSetup _frameTool = new(), _frameToolKept = new();
    private readonly BatchSetup _batch = new(), _batchKept = new();
    private bool _animationDragging, _animationDragMoved;
    private Vector2 _animationDragFrom;
    private int _animationDragX, _animationDragY;
    private ReadOnlyMemory<byte>? _animationTimingsFrom;
    private readonly List<(int Key, string Frame, string Sound, string Flash)> _animationTimingRows = [];

    private void DrawAnimation(Game game, Database db, ChunkList record)
    {
        var def = LcfSchema.Struct("Animation");
        var animation = _form.On(def, record);
        if (!ReferenceEquals(_animationFor, record))
        {
            StopAnimation();
            _animationFor = record;
            (_animationFrame, _animationCell, _animationTiming) = (1, 0, 0);
            (_animationCounting, _animationDragging, _animationShowFrame) = (false, false, true);
        }
        var frames = animation.Records("frames");
        var held = record.Get(def.Field("frames")!.Id);
        if (!Nullable.Equals(held, _animationFramesFrom))
        {
            _animationFramesFrom = held;
            _animationLast = frames.Count == 0 ? 0 : frames.Keys.Max();
        }
        _animationFrame = Math.Clamp(_animationFrame, 1, Math.Max(1, _animationLast));

        BeginPage(58f, 439f, 333f);

        Panel([81f, 110f, 110f, 138f], [0f, 0f, 1f], 28.4f);
        Box("Name", 0, 0, 2);
        animation.TextBox("name");
        EndBox();
        Box("Animation graphic", 2, 0, 2);
        animation.File("animation_name");
        EndBox();
        Box("Max #", 0, 1);
        if (!_animationCounting) _animationCount = _animationLast;
        ImGui.SetNextItemWidth(Fill);
        ImGui.BeginDisabled(work.ReadOnly);
        ImGui.InputInt("##count", ref _animationCount, 0, 0);
        _animationCounting = ImGui.IsItemActive();
        if (ImGui.IsItemDeactivatedAfterEdit()) ResizeAnimation(animation, frames, _animationCount);
        ImGui.EndDisabled();
        EndBox();
        Box("Scope", 1, 1);
        animation.Choice("scope", AnimationScopes);
        EndBox();
        Box("Y-position", 2, 1);
        animation.Choice("position", AnimationPositions);
        EndBox();
        Box("Target", 3, 1);
        _animationTarget = Math.Clamp(_animationTarget, 1, Math.Max(1, _form.Count("Enemy")));
        _form.Pick("##target", "Enemy", ref _animationTarget);
        EndBox();
        Box("Frame #", 0, 2);
        DrawAnimationFrames();
        EndBox();
        Box("Screen", 1, 2, 3);
        DrawAnimationScreen(game, db, animation, frames);
        EndBox();

        Panel([1f], [0f, 1f], 21f);
        Box("Cell settings", 0, 0);
        DrawAnimationCell(animation, frames);
        EndBox();
        Box("SE and flash timing", 0, 1);
        DrawAnimationTimings(record, animation);
        EndBox();
        EndPage();
    }

    private static bool AnimationLine(string id, int fields)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(ImGui.GetStyle().CellPadding.X, 0f));
        if (ImGui.BeginTable(id, fields, ImGuiTableFlags.SizingStretchSame)) return true;
        ImGui.PopStyleVar();
        return false;
    }

    private static void EndAnimationLine()
    {
        ImGui.EndTable();
        ImGui.PopStyleVar();
    }

    private static void AnimationName(string name)
    {
        Vector2 at = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(TextWidth(name), ImGui.GetTextLineHeight()));
        ImGui.GetWindowDrawList().AddText(at, ImGui.GetColorU32(Gray), name);
    }

    private static string AnimationNumber(int number) => number >= 0 && number < AnimationNumbers.Length ? AnimationNumbers[number] : Id(number.ToString(), "");

    private static float AnimationPercentWidth => -(TextWidth("%") + ImGui.GetStyle().ItemInnerSpacing.X);

    private static void AnimationPercent()
    {
        ImGui.SameLine(0, ImGui.GetStyle().ItemInnerSpacing.X);
        ColoredText(Gray, "%");
    }

    private static void AnimationPair(Bound of, (string Name, string Key) first, (string Name, string Key) next, float label, int most, bool percent)
    {
        float unit = percent ? -AnimationPercentWidth : 0f, gap = ImGui.GetStyle().CellPadding.X * 2f;
        RecordForm.Row(first.Name);
        float from = ImGui.GetCursorPosX(), each = MathF.Floor((Inner - gap - label) / 2f) - unit;
        of.Slider(first.Key, 0, most, each);
        if (percent) AnimationPercent();
        ElementSkipTo(from + each + unit + gap);
        ColoredText(Gray, next.Name);
        ElementSkipTo(from + each + unit + gap + label);
        of.Slider(next.Key, 0, most, percent ? AnimationPercentWidth : Fill);
        if (percent) AnimationPercent();
    }

    private void ResizeAnimation(Bound animation, SortedDictionary<int, ChunkList> frames, int count)
    {
        if (work.ReadOnly) return;
        count = Math.Clamp(count, 1, FileLimits.Names);
        foreach (int key in frames.Keys.Where(key => key > count).ToList()) frames.Remove(key);
        for (int key = 1; key <= count; key++) frames.TryAdd(key, []);
        animation.Store("frames", frames);
        (_animationLast, _animationFrame) = (count, Math.Clamp(_animationFrame, 1, count));
    }

    private void StoreAnimationCells(Bound animation, SortedDictionary<int, ChunkList> frames, ChunkList frame, SortedDictionary<int, ChunkList> cells)
    {
        _form.StoreRecords(AnimationFrameDef, frame, "cells", cells);
        animation.Store("frames", frames);
    }

    private void DrawAnimationTools(Bound animation, SortedDictionary<int, ChunkList> frames, ChunkList? frame, ref bool playing)
    {
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        float play = MathF.Max(ButtonWidth("Play"), ButtonWidth("Stop"));
        float all = play + ButtonWidth("Clone last frame") + ButtonWidth("Copy/clear cells...") + ButtonWidth("Tweening...") +
                    ButtonWidth("Cell batch...") + inner * 4f;
        bool oneLine = all <= ImGui.GetContentRegionAvail().X;
        if (ImGui.Button(playing ? "Stop###play" : "Play###play", new Vector2(play, 0f)))
        {
            if (playing) StopAnimation();
            else (_animationPlayFrom, _animationPlayed, _animationTargetFlash, _animationScreenFlash, _animationSound) = (ImGui.GetTime(), 0, 0, 0, "");
            playing = !playing;
        }
        ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(frame == null || !frames.ContainsKey(_animationFrame - 1) || work.ReadOnly);
        if (ImGui.Button("Clone last frame") && frame != null && frames.TryGetValue(_animationFrame - 1, out var before))
        {
            var copy = new SortedDictionary<int, ChunkList>();
            foreach (var (key, cell) in _form.Records(AnimationFrameDef, before, "cells")) copy[key] = new ChunkList(cell);
            StoreAnimationCells(animation, frames, frame, copy);
        }
        ImGui.EndDisabled();
        if (oneLine) ImGui.SameLine(0, inner);
        ImGui.BeginDisabled(_animationLast < 1 || work.ReadOnly);
        if (ImGui.Button("Copy/clear cells..."))
        {
            _frameTool = _frameToolKept;
            ImGui.OpenPopup("Copy/clear cells");
        }
        ImGui.SameLine(0, inner);
        if (ImGui.Button("Tweening..."))
        {
            _tween = _tweenKept;
            ImGui.OpenPopup("Tweening");
        }
        ImGui.SameLine(0, inner);
        if (ImGui.Button("Cell batch..."))
        {
            _batch.Take(_batchKept);
            ImGui.OpenPopup("Cell batch setting");
        }
        ImGui.EndDisabled();
        DrawAnimationFrameTool(animation, frames);
        DrawAnimationTween(animation, frames);
        DrawAnimationBatch(animation, frames);
    }

    private static void AnimationSpan(string id, ref int first, ref int last, int most)
    {
        float inner = ImGui.GetStyle().ItemInnerSpacing.X;
        most = Math.Max(1, most);
        (first, last) = (Math.Clamp(first, 1, most), Math.Clamp(last, 1, most));
        ImGui.PushID(id);
        ImGui.SetNextItemWidth(NumberWidth);
        ImGui.InputInt("##first", ref first, 0, 0);
        ImGui.SameLine(0, inner);
        ImGui.TextUnformatted("~");
        ImGui.SameLine(0, inner);
        ImGui.SetNextItemWidth(NumberWidth);
        ImGui.InputInt("##last", ref last, 0, 0);
        ImGui.PopID();
        (first, last) = (Math.Clamp(first, 1, most), Math.Clamp(last, 1, most));
    }

    private static bool AnimationDialogEnd()
    {
        ImGui.Spacing();
        bool ok = Theme.PrimaryButton("OK", DialogButton) || EnterInBox();
        ImGui.SameLine();
        bool cancel = ImGui.Button("Cancel", DialogButton) || EscapePressed();
        if (ok || cancel) ImGui.CloseCurrentPopup();
        return ok;
    }

    private void DrawAnimationFrameTool(Bound animation, SortedDictionary<int, ChunkList> frames)
    {
        if (!BeginDialog("Copy/clear cells")) return;
        float label = LabelWidth("Frame #", "Options", "Copy to");
        FormLabel("Frame #", label);
        AnimationSpan("##frames", ref _frameTool.First, ref _frameTool.Last, _animationLast);
        FormLabel("Options", label);
        if (ImGui.RadioButton("Copy", !_frameTool.Clear)) _frameTool.Clear = false;
        ImGui.SameLine();
        if (ImGui.RadioButton("Clear", _frameTool.Clear)) _frameTool.Clear = true;
        ImGui.BeginDisabled(_frameTool.Clear);
        FormLabel("Copy to", label);
        _frameTool.To = Math.Clamp(_frameTool.To, 1, Math.Max(1, _animationLast));
        ImGui.SetNextItemWidth(NumberWidth);
        ImGui.InputInt("##to", ref _frameTool.To, 0, 0);
        _frameTool.To = Math.Clamp(_frameTool.To, 1, Math.Max(1, _animationLast));
        ImGui.EndDisabled();
        if (AnimationDialogEnd())
        {
            if (_frameTool.Last < _frameTool.First) (_frameTool.First, _frameTool.Last) = (_frameTool.Last, _frameTool.First);
            if (_frameTool.Clear) ClearAnimationFrames(animation, frames, _frameTool.First, _frameTool.Last);
            else CopyAnimationFrames(animation, frames, _frameTool.First, _frameTool.Last, _frameTool.To);
            _frameToolKept = _frameTool;
            if (_frameTool.Last >= _animationLast) _frameToolKept.Last = AnimationToLast;
        }
        ImGui.EndPopup();
    }

    private void CopyAnimationFrames(Bound animation, SortedDictionary<int, ChunkList> frames, int first, int last, int to)
    {
        if (to == first) return;
        int count = last - first + 1;
        bool changed = false;
        for (int i = 0; i < count; i++)
        {
            int step = to < first ? i : count - 1 - i;
            if (to + step > _animationLast || !frames.TryGetValue(first + step, out var from)) continue;
            frames[to + step] = Copy(from);
            changed = true;
        }
        if (changed) animation.Store("frames", frames);
    }

    private void ClearAnimationFrames(Bound animation, SortedDictionary<int, ChunkList> frames, int first, int last)
    {
        bool changed = false;
        for (int number = first; number <= last; number++)
        {
            if (!frames.TryGetValue(number, out var frame) || _form.Records(AnimationFrameDef, frame, "cells").Count == 0) continue;
            _form.StoreRecords(AnimationFrameDef, frame, "cells", []);
            changed = true;
        }
        if (changed) animation.Store("frames", frames);
    }

    private void DrawAnimationTween(Bound animation, SortedDictionary<int, ChunkList> frames)
    {
        if (!BeginDialog("Tweening")) return;
        float label = LabelWidth("Frame #", "Cells", "Objects");
        FormLabel("Frame #", label);
        AnimationSpan("##frames", ref _tween.First, ref _tween.Last, _animationLast);
        FormLabel("Cells", label);
        AnimationSpan("##cells", ref _tween.FirstCell, ref _tween.LastCell, AnimationCells);
        FormLabel("Objects", label);
        ImGui.Checkbox("Pattern", ref _tween.Pattern);
        ImGui.SameLine();
        ImGui.Checkbox("Position/zoom", ref _tween.Place);
        ImGui.SameLine();
        ImGui.Checkbox("Transparency", ref _tween.Tone);
        if (HelpHovered()) WrappedTooltip("The cell's transparency and colour.");
        if (AnimationDialogEnd())
        {
            if (_tween.Last < _tween.First) (_tween.First, _tween.Last) = (_tween.Last, _tween.First);
            if (_tween.LastCell < _tween.FirstCell) (_tween.FirstCell, _tween.LastCell) = (_tween.LastCell, _tween.FirstCell);
            TweenAnimation(animation, frames, _tween);
            _tweenKept = _tween;
            if (_tween.Last >= _animationLast) _tweenKept.Last = AnimationToLast;
        }
        ImGui.EndPopup();
    }

    private static bool PutAnimationCell(ChunkList cell, int field, int fallback, int value)
    {
        if (cell.Int(field, fallback) == value) return false;
        cell.SetInt(field, value);
        return true;
    }

    private void TweenAnimation(Bound animation, SortedDictionary<int, ChunkList> frames, TweenSetup setup)
    {
        int span = setup.Last - setup.First;
        if (span < 2 || !frames.TryGetValue(setup.First, out var first) || !frames.TryGetValue(setup.Last, out var last)) return;
        var from = _form.Records(AnimationFrameDef, first, "cells");
        var to = _form.Records(AnimationFrameDef, last, "cells");
        ReadOnlySpan<(int Field, int Fallback, int Kind)> fields =
            [(2, 0, 0), (3, 0, 1), (4, 0, 1), (5, 100, 1), (6, 100, 2), (7, 100, 2), (8, 100, 2), (9, 100, 2), (10, 0, 2)];
        bool changed = false;
        for (int step = 1; step < span; step++)
        {
            if (!frames.TryGetValue(setup.First + step, out var frame)) frames[setup.First + step] = frame = [];
            var cells = _form.Records(AnimationFrameDef, frame, "cells");
            bool set = false;
            for (int number = setup.FirstCell; number <= setup.LastCell; number++)
            {
                if (!from.TryGetValue(number, out var a) || a.Int(1, 1) == 0 || !to.TryGetValue(number, out var b) || b.Int(1, 1) == 0) continue;
                for (int place = 1; place <= number; place++)
                {
                    if (cells.ContainsKey(place)) continue;
                    ChunkList unused = [];
                    unused.SetInt(1, 0);
                    cells[place] = unused;
                    set = true;
                }
                var cell = cells[number];
                set |= PutAnimationCell(cell, 1, 1, 1);
                foreach (var (field, fallback, kind) in fields)
                {
                    if (kind == 0 ? !setup.Pattern : kind == 1 ? !setup.Place : !setup.Tone) continue;
                    int start = a.Int(field, fallback), end = b.Int(field, fallback);
                    set |= PutAnimationCell(cell, field, fallback, (int)Math.Round((double)((end - start) * step) / span + start, MidpointRounding.ToEven));
                }
            }
            if (!set) continue;
            _form.StoreRecords(AnimationFrameDef, frame, "cells", cells);
            changed = true;
        }
        if (changed) animation.Store("frames", frames);
    }

    private void DrawAnimationBatch(Bound animation, SortedDictionary<int, ChunkList> frames)
    {
        var style = ImGui.GetStyle();
        if (!BeginDialog("Cell batch setting")) return;
        float inner = style.ItemInnerSpacing.X, tick = ImGui.GetFrameHeight() + inner;
        float label = MathF.Max(LabelWidth("Frame #", "Cells"), tick + LabelWidth("Pattern", "Magnification", "Transparency", "Color", "Saturation"));

        const int across = 10, down = 6;
        float column = tick + TextWidth("000") + style.ItemSpacing.X, line = ImGui.GetTextLineHeight() + 2f + style.ItemSpacing.Y;
        float wide = column * across + style.WindowPadding.X * 2f + style.ScrollbarSize;
        int lines = (_animationLast + across - 1) / across;
        FormLabel("Frame #", label);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(style.FramePadding.X, 1f));
        ImGui.BeginChild("##frames", new Vector2(wide, line * Math.Min(lines, down) - style.ItemSpacing.Y + style.WindowPadding.Y * 2f), ImGuiChildFlags.Borders | ImGuiChildFlags.NavFlattened);
        float left = ImGui.GetCursorPosX();
        for (int number = 1; number <= _animationLast; number++)
        {
            if ((number - 1) % across != 0) ImGui.SameLine(left + (number - 1) % across * column);
            bool on = _batch.Frames.Contains(number);
            if (!ImGui.Checkbox(AnimationNumber(number), ref on)) continue;
            if (on) _batch.Frames.Add(number);
            else _batch.Frames.Remove(number);
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();

        FormLabel("Cells", label);
        ImGui.PushID("##cells");
        for (int place = 0; place < AnimationCells; place++)
        {
            if (place > 0) ImGui.SameLine();
            ImGui.Checkbox(AnimationNumbers[place + 1], ref _batch.Cells[place]);
        }
        ImGui.PopID();

        float from = ImGui.GetCursorPosX();
        void Setting(string name, ref bool on)
        {
            ImGui.Checkbox(name, ref on);
            ImGui.SameLine(from + label);
            ImGui.BeginDisabled(!on);
        }
        Setting("Pattern", ref _batch.Pattern);
        ImGui.SetNextItemWidth(NumberWidth);
        ImGui.InputInt("##pattern", ref _batch.PatternTo, 0, 0);
        _batch.PatternTo = Math.Clamp(_batch.PatternTo, 1, 25);
        ImGui.EndDisabled();
        Setting("Magnification", ref _batch.Zoom);
        ImGui.SetNextItemWidth(NumberWidth);
        ImGui.InputInt("##zoom", ref _batch.ZoomTo, 0, 0);
        _batch.ZoomTo = Math.Clamp(_batch.ZoomTo, 0, PlayerLimits.MostInt);
        AnimationPercent();
        ImGui.EndDisabled();
        Setting("Transparency", ref _batch.Transparency);
        ImGui.SetNextItemWidth(NumberWidth);
        ImGui.InputInt("##transparency", ref _batch.TransparencyTo, 0, 0);
        _batch.TransparencyTo = Math.Clamp(_batch.TransparencyTo, 0, 100);
        AnimationPercent();
        ImGui.EndDisabled();
        ImGui.Checkbox("Color", ref _batch.Color);
        ImGui.BeginDisabled(!_batch.Color);
        void Part(string name, string id, ref int value)
        {
            ImGui.SetCursorPosX(from + tick);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(name);
            ImGui.SameLine(from + label);
            ImGui.SetNextItemWidth(wide - TextWidth("%") - inner);
            SliderInt(id, ref value, 0, 200);
            value = Math.Clamp(value, 0, 200);
            AnimationPercent();
        }
        Part("Red", "##red", ref _batch.Red);
        Part("Green", "##green", ref _batch.Green);
        Part("Blue", "##blue", ref _batch.Blue);
        Part("Saturation", "##gray", ref _batch.Gray);
        ImGui.SetCursorPosX(from + tick);
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted("Sample");
        ImGui.SameLine(from + label);
        ColorSample.Tint(wide - TextWidth("%") - inner, _batch.Red, _batch.Green, _batch.Blue, _batch.Gray);
        ImGui.EndDisabled();

        if (AnimationDialogEnd())
        {
            BatchAnimation(animation, frames, _batch);
            _batchKept.Take(_batch);
        }
        ImGui.EndPopup();
    }

    private void BatchAnimation(Bound animation, SortedDictionary<int, ChunkList> frames, BatchSetup setup)
    {
        bool changed = false;
        foreach (int number in setup.Frames)
        {
            if (!frames.TryGetValue(number, out var frame)) continue;
            var cells = _form.Records(AnimationFrameDef, frame, "cells");
            bool set = false;
            for (int place = 1; place <= AnimationCells; place++)
            {
                if (!setup.Cells[place - 1] || !cells.TryGetValue(place, out var cell) || cell.Int(1, 1) == 0) continue;
                // The file counts patterns from 0, the editor from 1.
                if (setup.Pattern) set |= PutAnimationCell(cell, 2, 0, setup.PatternTo - 1);
                if (setup.Zoom) set |= PutAnimationCell(cell, 5, 100, setup.ZoomTo);
                if (setup.Transparency) set |= PutAnimationCell(cell, 10, 0, setup.TransparencyTo);
                if (!setup.Color) continue;
                set |= PutAnimationCell(cell, 6, 100, setup.Red);
                set |= PutAnimationCell(cell, 7, 100, setup.Green);
                set |= PutAnimationCell(cell, 8, 100, setup.Blue);
                set |= PutAnimationCell(cell, 9, 100, setup.Gray);
            }
            if (!set) continue;
            _form.StoreRecords(AnimationFrameDef, frame, "cells", cells);
            changed = true;
        }
        if (changed) animation.Store("frames", frames);
    }

    private void DrawAnimationFrames()
    {
        ImGui.BeginDisabled(_animationFrame <= 1);
        if (ImGui.Button("Back", new Vector2(Fill, 0f))) (_animationFrame, _animationShowFrame) = (_animationFrame - 1, true);
        ImGui.EndDisabled();
        ImGui.BeginChild("##frames", new Vector2(0f, Rest(Em(3f), 1)), ImGuiChildFlags.Borders);
        var clipper = ImGui.ImGuiListClipper();
        clipper.Begin(_animationLast);
        if (_animationShowFrame && _animationFrame >= 1) clipper.IncludeItemByIndex(_animationFrame - 1);
        while (clipper.Step())
            for (int number = clipper.DisplayStart + 1; number <= clipper.DisplayEnd; number++)
            {
                if (ImGui.Selectable(AnimationNumber(number), number == _animationFrame)) _animationFrame = number;
                if (_animationShowFrame && number == _animationFrame) ImGui.SetScrollHereY();
            }
        clipper.End();
        clipper.Destroy();
        _animationShowFrame = false;
        ImGui.EndChild();
        ImGui.BeginDisabled(_animationFrame >= _animationLast);
        if (ImGui.Button("Next", new Vector2(Fill, 0f))) (_animationFrame, _animationShowFrame) = (_animationFrame + 1, true);
        ImGui.EndDisabled();
    }

    private static (Vector2 Min, Vector2 Max) AnimationCellRect(ChunkList cell, Vector2 middle, float scale, float side)
    {
        Vector2 center = middle + new Vector2(cell.Int(3), cell.Int(4)) * scale, half = new(side * cell.Int(5, 100) / 100f * scale * 0.5f);
        return (center - half, center + half);
    }

    private void StopAnimation()
    {
        if (_animationPlayFrom >= 0.0 && _animationSound.Length > 0 && work.IsPlaying("Sound", _animationSound)) work.Effects.Stop();
        (_animationPlayFrom, _animationSound) = (-1.0, "");
    }

    private void StartAnimationTimings(SortedDictionary<int, ChunkList> timings, int frame)
    {
        foreach (var (key, timing) in timings)
        {
            if (_form.Int(AnimationTimingDef, timing, "frame") != frame) continue;
            var sound = _form.Nested(AnimationTimingDef, timing, "se");
            string name = _form.Str(AnimationSoundDef, sound, "name");
            if (name.Length > 0 && name != "(OFF)")
            {
                work.PlaySound("Sound", name, _form.Int(AnimationSoundDef, sound, "volume"), _form.Int(AnimationSoundDef, sound, "tempo"),
                               _form.Int(AnimationSoundDef, sound, "balance"));
                _animationSound = name;
            }
            int scope = _form.Int(AnimationTimingDef, timing, "flash_scope");
            if (scope == 1) _animationTargetFlash = key;
            else if (scope == 2) _animationScreenFlash = key;
        }
    }

    // The game runs at 60 ticks a second, 2 per animation frame. A flash is strongest as its frame starts, loses a sixth
    // of its strength each frame, and is gone after 11 ticks. The numbers come from EasyRPG Player's measurements.
    private uint AnimationFlash(SortedDictionary<int, ChunkList> timings, int key, double since)
    {
        if (!timings.TryGetValue(key, out var timing)) return 0;
        int ticks = (int)(since * 60.0) - (_form.Int(AnimationTimingDef, timing, "frame") - 1) * 2;
        if (ticks < 0 || ticks > 10) return 0;
        int strength = Math.Min((7 - (ticks + 1) / 2) * _form.Int(AnimationTimingDef, timing, "flash_power") / 6, 31);
        if (strength <= 0) return 0;
        uint Part(string part) => (uint)Math.Clamp(_form.Int(AnimationTimingDef, timing, part) * 8, 0, 255);
        return Part("flash_red") | Part("flash_green") << 8 | Part("flash_blue") << 16 | (uint)(strength * 8) << 24;
    }

    private Texture? AnimationTargetShape(Game game, Database db)
    {
        string path = db.Table(DbSections.Enemies).TryGetValue(_animationTarget, out var enemy)
            ? game.Asset("Monster", _form.Str(LcfSchema.Struct("Enemy"), enemy, "battler_name")) ?? "" : "";
        if (path != _animationTargetShape.Path)
        {
            _animationTargetShape.Shape?.Release();
            _animationTargetShape = (path, null);
            _animationShapeReading = path.Length == 0 ? null : Task.Run(() =>
            {
                if (PictureFile.Load(path, keyed: true) is not { } picture) return null;
                var pixels = new uint[picture.Pixels.Length];
                for (int i = 0; i < pixels.Length; i++) pixels[i] = picture.Pixels[i] | 0x00FFFFFF;
                return new Picture(picture.Width, picture.Height, pixels);
            });
        }
        if (_animationShapeReading is { IsCompleted: true } done)
        {
            _animationShapeReading = null;
            if (done.Result is { } shape) _animationTargetShape = (path, new Texture(shape));
        }
        return _animationTargetShape.Shape;
    }

    private Task<Picture?>? _animationShapeReading;

    private static int AnimationCellAt(SortedDictionary<int, ChunkList> cells, Vector2 place, Vector2 middle, float scale, float side)
    {
        foreach (var (key, cell) in cells.Reverse())
        {
            if (cell.Int(1, 1) == 0) continue;
            var (min, max) = AnimationCellRect(cell, middle, scale, side);
            if (place.X >= min.X && place.Y >= min.Y && place.X < max.X && place.Y < max.Y) return key;
        }
        return 0;
    }

    private static int CellInUse(SortedDictionary<int, ChunkList> cells, int nth)
    {
        foreach (var (key, cell) in cells)
            if (cell.Int(1, 1) != 0 && nth-- == 0) return key;
        return 0;
    }

    private void DrawAnimationScreen(Game game, Database db, Bound animation, SortedDictionary<int, ChunkList> frames)
    {
        var style = ImGui.GetStyle();
        var io = ImGui.GetIO();
        bool large = animation.Int("large") != 0;
        float side = large ? 128f : 96f;
        var sheet = work.Previews.Get(game, large ? "Battle2" : "Battle", animation.Str("animation_name"), keyed: true);
        frames.TryGetValue(_animationFrame, out var frame);

        bool playing = _animationPlayFrom >= 0.0;
        DrawAnimationTools(animation, frames, frame, ref playing);

        int shown = _animationFrame;
        double since = 0.0;
        var timings = playing ? animation.Records("timings") : null;
        if (playing && timings != null)
        {
            since = ImGui.GetTime() - _animationPlayFrom;
            int passed = (int)(since * 30.0);
            if (passed >= _animationLast)
            {
                (playing, _animationPlayFrom, _animationSound) = (false, -1.0, "");
            }
            else
            {
                shown = passed + 1;
                for (int reached = _animationPlayed + 1; reached <= shown; reached++) StartAnimationTimings(timings, reached);
                _animationPlayed = shown;
            }
        }
        var cells = frame != null ? _form.Records(AnimationFrameDef, frame, "cells") : null;
        var shownCells = shown == _animationFrame ? cells : frames.TryGetValue(shown, out var other) ? _form.Records(AnimationFrameDef, other, "cells") : null;

        float strip = side + style.ScrollbarSize + 2f;
        Vector2 size = new(Inner, MathF.Max(Em(6f), ImGui.GetContentRegionAvail().Y - strip - style.ItemSpacing.Y));
        Vector2 at = GameArt.Box("##screen", size, keys: true);
        bool hovered = ImGui.IsItemHovered(), pressed = MouseActivated(), down = MouseActive();
        var picker = _cellCursor;
        bool keys = picker.Update(Math.Max(1, _cellsShown), 1);
        if (keys && picker.Step.X == 0 && picker.Step.Y != 0 && !io.KeyCtrl && !io.KeyAlt) picker.MoveBy(picker.Step.Y, 0);
        float scale = MathF.Max(1f, MathF.Floor(MathF.Min((size.X - 2f) / 320f, (size.Y - 2f) / 240f)));
        Vector2 middle = at + new Vector2(MathF.Floor(size.X * 0.5f), MathF.Floor(size.Y * 0.5f)), half = new Vector2(160f, 120f) * scale;
        var dl = ImGui.GetWindowDrawList();
        dl.PushClipRect(at + Vector2.One, at + size - Vector2.One, true);
        dl.AddRectFilled(middle - half, middle + half, 0xFF000000);
        dl.AddHLine(middle.Y, middle.X - half.X, middle.X + half.X, GameArt.Edge);
        dl.AddVLine(middle.X, middle.Y - half.Y, middle.Y + half.Y, GameArt.Edge);
        dl.AddOutline(middle - half, middle + half, GameArt.Edge);
        Sampling.Pixel(dl);
        if (TroopPicture(game, db, _animationTarget) is { } target)
        {
            int tall = target.Height / 2;
            int top = animation.Int("scope") != 0 ? -tall : animation.Int("position") switch { 0 => 0, 2 => -tall * 2, _ => -tall };
            Vector2 min = middle + new Vector2(-(target.Width / 2), top) * scale, max = min + new Vector2(target.Width, target.Height) * scale;
            dl.AddImage(target.Ref, min, max, Vector2.Zero, Vector2.One, playing ? 0xFFFFFFFF : 0x80FFFFFF);
            if (playing && timings != null && AnimationFlash(timings, _animationTargetFlash, since) is var flash and not 0 &&
                AnimationTargetShape(game, db) is { } shape)
                dl.AddImage(shape.Ref, min, max, Vector2.Zero, Vector2.One, flash);
        }
        if (sheet != null && shownCells != null) GameArt.AnimationFrame(dl, sheet, shownCells, large, middle, scale);
        Sampling.Smooth(dl);
        if (playing && timings != null && AnimationFlash(timings, _animationScreenFlash, since) is var tint and not 0)
            dl.AddRectFilled(middle - half, middle + half, tint);

        bool menu = false;
        if (!playing && cells != null && frame != null)
        {
            Vector2 mouse = io.MousePos;
            if (pressed)
            {
                _animationCell = AnimationCellAt(cells, mouse, middle, scale, side);
                if (cells.TryGetValue(_animationCell, out var taken) && !work.ReadOnly)
                    (_animationDragging, _animationDragMoved, _animationDragFrom, _animationDragX, _animationDragY) = (true, false, mouse, taken.Int(3), taken.Int(4));
            }
            if (MouseOver() && ImGui.IsMouseReleased(ImGuiMouseButton.Right) && AnimationCellAt(cells, mouse, middle, scale, side) is var under and > 0)
                (_animationCell, menu, _cellMenuAt) = (under, true, null);
            if ((picker.Space || picker.Enter || picker.Menu) && CellInUse(cells, picker.X) is var keyed and > 0)
            {
                _animationCell = keyed;
                if (picker.Menu)
                {
                    var (min, max) = AnimationCellRect(cells[keyed], middle, scale, side);
                    (menu, _cellMenuAt) = (true, GridCursor.Beside(min, max));
                }
            }
            if (_animationDragging && cells.TryGetValue(_animationCell, out var dragged))
            {
                if (down)
                {
                    int x = _animationDragX + (int)MathF.Round((mouse.X - _animationDragFrom.X) / scale);
                    int y = _animationDragY + (int)MathF.Round((mouse.Y - _animationDragFrom.Y) / scale);
                    if (x != dragged.Int(3) || y != dragged.Int(4))
                    {
                        dragged.SetInt(3, x);
                        dragged.SetInt(4, y);
                        _animationDragMoved = true;
                    }
                }
                else
                {
                    _animationDragging = false;
                    if (_animationDragMoved) StoreAnimationCells(animation, frames, frame, cells);
                }
            }
            else _animationDragging = false;
            if ((hovered || picker.Keyboard) && !io.WantTextInput && !work.ReadOnly && ImGui.IsKeyPressed(ImGuiKey.Delete, false) && cells.TryGetValue(_animationCell, out var gone) && gone.Int(1, 1) != 0)
            {
                gone.SetInt(1, 0);
                StoreAnimationCells(animation, frames, frame, cells);
            }

            uint accent = ImGui.GetColorU32(Theme.AccentActive), faint = 0x70FFFFFF;
            int shownCount = 0;
            (Vector2 Min, Vector2 Max)? onCursor = null;
            foreach (var (key, cell) in cells)
            {
                if (cell.Int(1, 1) == 0) continue;
                var (min, max) = AnimationCellRect(cell, middle, scale, side);
                uint color = key == _animationCell ? accent : faint;
                dl.AddOutline(min, max, color);
                dl.AddText(min + new Vector2(4f, 2f), color, AnimationNumber(key));
                if (keys && shownCount == picker.X) onCursor = (min, max);
                else if (!keys && key == _animationCell) picker.Place(shownCount, 0);
                shownCount++;
            }
            _cellsShown = shownCount;
            if (onCursor is { } cursorCell) GridCursor.Draw(dl, cursorCell.Min, cursorCell.Max);
        }
        else _animationDragging = false;
        dl.PopClipRect();

        if (menu) ImGui.OpenPopup("##cell_menu");
        if (!ImGui.IsPopupOpen("##cell_menu")) _cellMenuAt = null;
        else if (_cellMenuAt is { } beside) ImGui.SetNextWindowPos(beside.At, ImGuiCond.Appearing, beside.Pivot);
        if (ImGui.BeginPopup("##cell_menu"))
        {
            bool any = cells != null && cells.TryGetValue(_animationCell, out var on) && on.Int(1, 1) != 0, changed = false;
            if (ImGui.MenuItem("Delete", "Del", false, any && !work.ReadOnly))
            {
                cells![_animationCell].SetInt(1, 0);
                changed = true;
            }
            ImGui.Separator();
            if (ImGui.MenuItem("Increase priority", "", false, any && !work.ReadOnly && _animationCell < AnimationCells)) changed = MoveAnimationCell(cells!, 1);
            if (ImGui.MenuItem("Decrease priority", "", false, any && !work.ReadOnly && _animationCell > 1)) changed = MoveAnimationCell(cells!, -1);
            ImGui.EndPopup();
            if (changed && frame != null) StoreAnimationCells(animation, frames, frame, cells!);
        }

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.One);
        bool open = ImGui.BeginChild("##patterns", new Vector2(0f, strip), ImGuiChildFlags.Borders, ImGuiWindowFlags.HorizontalScrollbar);
        ImGui.PopStyleVar();
        if (open && sheet != null)
        {
            int count = 5 * Math.Max(1, (int)(sheet.Height / side));
            Vector2 origin = ImGui.GetCursorScreenPos(), whole = new(sheet.Width, sheet.Height);
            ImGui.InvisibleButton("##strip", new Vector2(count * side, side), ImGuiButtonFlags.EnableNav);
            bool over = MouseOver(), clicked = MouseActivated();
            var patternKeys = _patternCursor;
            bool onStrip = patternKeys.Update(count, 1);
            if (ImGui.IsWindowHovered() && io.MouseWheel != 0f) ImGui.SetScrollX(ImGui.GetScrollX() - io.MouseWheel * side);
            var patterns = ImGui.GetWindowDrawList();
            float left = ImGui.GetScrollX(), right = left + ImGui.GetWindowWidth();
            patterns.AddRectFilled(origin, origin + new Vector2(count * side, side), 0xFF000000);
            for (int pattern = 0; pattern < count; pattern++)
            {
                if ((pattern + 1) * side < left || pattern * side > right) continue;
                Vector2 min = origin + new Vector2(pattern * side, 0f), from = new(pattern % 5 * side, pattern / 5 * side);
                patterns.AddImage(sheet.Ref, min, min + new Vector2(side), from / whole, (from + new Vector2(side)) / whole);
                if (pattern > 0) patterns.AddVLine(min.X, min.Y, min.Y + side, GameArt.Edge);
            }
            int under = Math.Clamp((int)((io.MousePos.X - origin.X) / side), 0, count - 1);
            if (over && !playing && !onStrip)
            {
                Vector2 min = origin + new Vector2(under * side, 0f);
                patterns.AddOutline(min, min + new Vector2(side), ImGui.GetColorU32(Theme.AccentActive));
            }
            if (clicked && !playing) AddAnimationCell(animation, frames, under);
            if ((patternKeys.Space || patternKeys.Enter) && !playing) AddAnimationCell(animation, frames, patternKeys.X);
            if (onStrip) patternKeys.Mark(patterns, origin + new Vector2(patternKeys.X * side, 0f), origin + new Vector2(patternKeys.X * side + side, side), inside: true);
            else if (over) patternKeys.Place(under, 0);
        }
        ImGui.EndChild();
    }

    private void AddAnimationCell(Bound animation, SortedDictionary<int, ChunkList> frames, int pattern)
    {
        if (work.ReadOnly) return;
        if (!frames.TryGetValue(_animationFrame, out var frame))
        {
            frames[_animationFrame = 1] = frame = [];
            _animationLast = Math.Max(_animationLast, 1);
        }
        var cells = _form.Records(AnimationFrameDef, frame, "cells");
        for (int place = 1; place <= AnimationCells; place++)
        {
            if (cells.TryGetValue(place, out var taken) && taken.Int(1, 1) != 0) continue;
            ChunkList cell = [];
            if (pattern != 0) cell.SetInt(2, pattern);
            cells[place] = cell;
            _animationCell = place;
            StoreAnimationCells(animation, frames, frame, cells);
            return;
        }
    }

    private void DrawAnimationCell(Bound animation, SortedDictionary<int, ChunkList> frames)
    {
        frames.TryGetValue(_animationFrame, out var frame);
        var cells = frame != null ? _form.Records(AnimationFrameDef, frame, "cells") : null;
        ChunkList? picked = cells != null && cells.TryGetValue(_animationCell, out var found) && found.Int(1, 1) != 0 ? found : null;
        var cell = _form.On(AnimationCellDef, picked ?? AnimationNothing);
        bool was = _form.Touched;
        _form.Touched = false;

        if (AnimationLine("##cells", AnimationCells))
        {
            for (int place = 1; place <= AnimationCells; place++)
            {
                ImGui.TableNextColumn();
                bool used = cells != null && cells.TryGetValue(place, out var other) && other.Int(1, 1) != 0;
                ImGui.BeginDisabled(!used);
                bool on = used && place == _animationCell;
                if (on ? Theme.PrimaryButton(AnimationNumbers[place], new Vector2(Fill, 0f)) : ImGui.Button(AnimationNumbers[place], new Vector2(Fill, 0f)))
                    _animationCell = place;
                ImGui.EndDisabled();
            }
            EndAnimationLine();
        }

        ImGui.BeginDisabled(picked == null || work.ReadOnly);
        ImGui.PushID(_animationFrame * 16 + _animationCell);
        if (AnimationLine("##place", 3))
        {
            ImGui.TableNextColumn();
            AnimationName("Pattern");
            int pattern = cell.Int("cell_id") + 1;
            ImGui.SetNextItemWidth(Fill);
            if (ImGui.InputInt("##pattern", ref pattern, 0, 0)) cell.Set("cell_id", Math.Clamp(pattern, 1, 25) - 1);
            ImGui.TableNextColumn();
            AnimationName("X");
            cell.Number("x", -PlayerLimits.MostInt, PlayerLimits.MostInt, Fill);
            ImGui.TableNextColumn();
            AnimationName("Y");
            cell.Number("y", -PlayerLimits.MostInt, PlayerLimits.MostInt, Fill);
            EndAnimationLine();
        }
        if (AnimationLine("##size", 3))
        {
            ImGui.TableNextColumn();
            AnimationName("Zoom");
            cell.Number("zoom", 0, PlayerLimits.MostInt, AnimationPercentWidth);
            AnimationPercent();
            ImGui.TableNextColumn();
            AnimationName("Transparency");
            cell.Number("transparency", 0, 100, AnimationPercentWidth);
            AnimationPercent();
            ImGui.TableNextColumn();
            ImGui.Dummy(new Vector2(0f, ImGui.GetTextLineHeight()));
            if (ImGui.Button("Delete cell", new Vector2(Fill, 0f)) && picked != null) cell.Set("valid", 0);
            EndAnimationLine();
        }
        int move = 0;
        if (AnimationLine("##order", 2))
        {
            ImGui.TableNextColumn();
            ImGui.BeginDisabled(_animationCell >= AnimationCells);
            if (ImGui.Button("Increase priority", new Vector2(Fill, 0f))) move = 1;
            if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                WrappedTooltip("Swaps the cell's number with the next one up. Cells with higher numbers are drawn in front.");
            ImGui.EndDisabled();
            ImGui.TableNextColumn();
            ImGui.BeginDisabled(_animationCell <= 1);
            if (ImGui.Button("Decrease priority", new Vector2(Fill, 0f))) move = -1;
            if (HelpHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                WrappedTooltip("Swaps the cell's number with the next one down. Cells with lower numbers are drawn behind.");
            ImGui.EndDisabled();
            EndAnimationLine();
        }
        if (RecordForm.OpenRows("##color"))
        {
            float second = LabelWidth("Green", "Saturation");
            AnimationPair(cell, ("Red", "tone_red"), ("Green", "tone_green"), second, 200, percent: true);
            AnimationPair(cell, ("Blue", "tone_blue"), ("Saturation", "tone_gray"), second, 200, percent: true);
            RecordForm.Row("Sample");
            ColorSample.Tint(ImGui.GetContentRegionAvail().X + AnimationPercentWidth, cell.Int("tone_red"), cell.Int("tone_green"), cell.Int("tone_blue"), cell.Int("tone_gray"));
            RecordForm.CloseRows();
        }
        ImGui.PopID();
        ImGui.EndDisabled();

        if (move != 0 && cells != null && MoveAnimationCell(cells, move)) _form.Touched = true;
        if (_form.Touched && picked != null && frame != null && cells != null) StoreAnimationCells(animation, frames, frame, cells);
        _form.Touched |= was;
    }

    private bool MoveAnimationCell(SortedDictionary<int, ChunkList> cells, int by)
    {
        int from = _animationCell, to = from + by;
        if (to < 1 || to > AnimationCells || !cells.TryGetValue(from, out var cell) || cell.Int(1, 1) == 0) return false;
        if (!cells.TryGetValue(to, out var other))
        {
            other = [];
            other.SetInt(1, 0);
        }
        cells[from] = other;
        cells[to] = cell;
        _animationCell = to;
        return true;
    }

    private void DrawAnimationTimings(ChunkList record, Bound animation)
    {
        var style = ImGui.GetStyle();
        var timings = animation.Records("timings");
        var held = record.Get(animation.Def.Field("timings")!.Id);
        if (!Nullable.Equals(held, _animationTimingsFrom))
        {
            _animationTimingsFrom = held;
            _animationTimingRows.Clear();
            foreach (var (key, entry) in timings)
            {
                int scope = _form.Int(AnimationTimingDef, entry, "flash_scope");
                string flash = scope <= 0 || scope >= AnimationFlashes.Length ? ""
                    : $"{AnimationFlashes[scope]} ({_form.Int(AnimationTimingDef, entry, "flash_red")}, {_form.Int(AnimationTimingDef, entry, "flash_green")}, " +
                      $"{_form.Int(AnimationTimingDef, entry, "flash_blue")}, {_form.Int(AnimationTimingDef, entry, "flash_power")})";
                string sound = _form.Str(AnimationSoundDef, _form.Nested(AnimationTimingDef, entry, "se"), "name");
                _animationTimingRows.Add((key, _form.Int(AnimationTimingDef, entry, "frame").ToString(), sound, flash));
            }
        }
        bool was = _form.Touched;
        _form.Touched = false;

        bool deleteRow = false;
        float under = ImGui.GetFrameHeightWithSpacing() + RowHeight * 6f + style.ItemSpacing.Y;
        if (ImGui.BeginTable("##timings", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.PadOuterX | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.ScrollY,
                             new Vector2(0f, MathF.Max(Em(4f), ImGui.GetContentRegionAvail().Y - under))))
        {
            ImGui.TableSetupScrollFreeze(0, 1);
            ImGui.TableSetupColumn("No.", ImGuiTableColumnFlags.WidthFixed, Em(2.5f));
            ImGui.TableSetupColumn("Sound effect", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Flash", ImGuiTableColumnFlags.WidthStretch);
            HeadersRow("animation_timings", _animationTimingRows, false, column => column switch
            {
                "No." => (a, b) => Natural.Compare(a.Frame, b.Frame),
                "Sound effect" => (a, b) => Natural.Compare(a.Sound, b.Sound),
                "Flash" => (a, b) => Natural.Compare(a.Flash, b.Flash),
                _ => null,
            });
            foreach (var (key, frame, sound, flash) in _animationTimingRows)
            {
                ImGui.PushID(key);
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                if (RowSelectable(frame, key == _animationTiming)) _animationTiming = key;
                if (DeleteOnItem())
                {
                    _animationTiming = key;
                    deleteRow = true;
                }
                ImGui.TableNextColumn();
                TextFitted(sound);
                ImGui.TableNextColumn();
                TextFitted(flash);
                ImGui.PopID();
            }
            EndGrid();
        }
        timings.TryGetValue(_animationTiming, out var picked);
        ImGui.BeginDisabled(work.ReadOnly);
        bool addTiming = ImGui.Button("Add");
        ImGui.EndDisabled();
        if (addTiming)
        {
            _animationTiming = RecordForm.AddRecord(timings);
            picked = timings[_animationTiming];
            _form.Set(AnimationTimingDef, picked, "frame", _animationFrame);
        }
        ImGui.SameLine(0, style.ItemInnerSpacing.X);
        ImGui.BeginDisabled(picked == null || work.ReadOnly);
        if ((ImGui.Button("Delete") || deleteRow && !work.ReadOnly) && RecordForm.RemoveRecord(timings, _animationTiming))
        {
            (_animationTiming, picked) = (0, null);
            _form.Touched = true;
        }
        ImGui.EndDisabled();

        var timing = _form.On(AnimationTimingDef, picked ?? AnimationNothing);
        ImGui.BeginDisabled(picked == null);
        ImGui.PushID(_animationTiming);
        if (RecordForm.OpenRows("##timing"))
        {
            RecordForm.Row("Frame #");
            timing.Number("frame", 1, Math.Max(1, _animationLast), Fill);
            RecordForm.Row("Sound effect");
            timing.Sound("se");
            RecordForm.Row("Flash range");
            timing.Radios("flash_scope", AnimationFlashes);
            ImGui.BeginDisabled(timing.Int("flash_scope") == 0);
            float second = LabelWidth("Green", "Value");
            AnimationPair(timing, ("Red", "flash_red"), ("Green", "flash_green"), second, 31, percent: false);
            AnimationPair(timing, ("Blue", "flash_blue"), ("Value", "flash_power"), second, 31, percent: false);
            RecordForm.Row("Sample");
            ColorSample.Flash(ImGui.GetContentRegionAvail().X, timing.Int("flash_red"), timing.Int("flash_green"), timing.Int("flash_blue"), timing.Int("flash_power"));
            ImGui.EndDisabled();
            RecordForm.CloseRows();
        }
        ImGui.PopID();
        ImGui.EndDisabled();

        if (_form.Touched) animation.Store("timings", timings);
        _form.Touched |= was;
    }
}
