namespace Ayumu_Yumeji.Lcf;

public readonly record struct Change(NeedKind Kind, int Id, int Now, int Becomes);

public sealed class Satisfaction
{
    private sealed class Fix(int step)
    {
        public int Step = step, Want;
        public long Lo = int.MinValue, Hi = int.MaxValue;
        public HashSet<int> Not = [];

        public Fix Copy() => new(Step) { Want = Want, Lo = Lo, Hi = Hi, Not = [.. Not] };

        public int? Nearest(int now)
        {
            if (Lo > Hi) return null;
            long start = Math.Clamp(now, Lo, Hi);
            for (int d = 0; d <= Not.Count; d++)
            {
                if (start + d <= Hi && !Not.Contains((int)(start + d))) return (int)(start + d);
                if (start - d >= Lo && !Not.Contains((int)(start - d))) return (int)(start - d);
            }
            return null;
        }
    }

    private sealed class Fixes
    {
        public readonly Dictionary<(NeedKind Kind, int Id), Fix> Set = [];

        public Fixes Copy()
        {
            var copy = new Fixes();
            foreach (var (key, fix) in Set) copy.Set[key] = fix.Copy();
            return copy;
        }
    }

    private sealed record Trial(Fixes After, List<string> Problems, int Cost, string? Clash, Odds Odds = default);

    public Change[] Changes { get; private init; } = [];
    public string[] Problems { get; private init; } = [];
    public string[] Chances { get; private init; } = [];

    public static Satisfaction Of(IReadOnlyList<IReadOnlyList<WayTeleport>> steps, IReadOnlyList<string> names, Guard[] guards, IPageState state, Database db, Translation? translation) =>
        new Solver(steps, names, guards, state, db, translation).Run();

    private sealed class Solver(IReadOnlyList<IReadOnlyList<WayTeleport>> steps, IReadOnlyList<string> names, Guard[] guards, IPageState state, Database db, Translation? translation)
    {
        private const int Unsettable = 1000, Elsewhere = 100, Random = 50;

        private readonly List<string> _problems = [], _chances = [];

        public Satisfaction Run()
        {
            var fixes = new Fixes();
            for (int step = 0; step < steps.Count; step++)
            {
                var trials = steps[step].DistinctBy(teleport => (teleport.Guard, teleport.Several)).Select(teleport => Try(fixes, guards[teleport.Guard], teleport.Several, step)).ToList();
                if (trials.Count == 0)
                {
                    _problems.Add(Sentence($"{At(step)} has no teleport."));
                    continue;
                }
                var open = trials.Where(trial => trial.Clash == null).ToList();
                if (open.Count == 0)
                {
                    _problems.Add(trials[0].Problems[^1]);
                    continue;
                }
                var best = open.MinBy(trial => trial.Cost)!;
                fixes = best.After;
                _problems.AddRange(best.Problems);
                if (best.Odds.Chance) _chances.Add(Sentence($"{At(step)} is down to chance, {best.Odds.Hits} in {best.Odds.Of}."));
            }
            return new Satisfaction
            {
                Changes = Changes(fixes),
                Problems = [.. _problems.Distinct()],
                Chances = [.. _chances.Distinct()],
            };
        }

        private Trial Try(Fixes before, Guard guard, bool several, int step)
        {
            var fixes = before.Copy();
            var problems = new List<string>();
            foreach (var need in guard.Needs)
            {
                if (!Settable(need))
                {
                    if (need.Status(Tentative(fixes)) != true) problems.Add(Sentence($"{At(step)} depends on {need.Text(db, translation)}, which can't be set here."));
                    continue;
                }
                if (!Apply(fixes, need, step, out int earlier)) return Clashed(need, earlier, step);
            }
            foreach (var page in guard.Unless)
            {
                var now = Tentative(fixes);
                if (page.Length == 0)
                {
                    problems.Add(Sentence($"{At(step)} is always skipped."));
                    continue;
                }
                if (page.Any(need => need.Status(now) == false))
                {
                    if (page.Any(need => !Settable(need) && need.Status(now) == false)) continue;
                    var pin = page.First(need => need.Status(now) == false);
                    Apply(fixes, pin.Not(), step, out _);
                    continue;
                }
                Fixes? broken = null;
                int cost = int.MaxValue, last = step;
                Need lastNeed = page[0];
                foreach (var need in page.Where(Settable))
                {
                    var attempt = fixes.Copy();
                    if (!Apply(attempt, need.Not(), step, out int earlier))
                    {
                        (last, lastNeed) = (earlier, need.Not());
                        continue;
                    }
                    int price = Changes(attempt).Length;
                    if (price >= cost) continue;
                    (broken, cost) = (attempt, price);
                }
                if (broken != null) fixes = broken;
                else if (page.Any(Settable)) return Clashed(lastNeed, last, step);
                else problems.Add(Sentence($"{At(step)} is skipped while {string.Join(" and ", page.Select(need => need.Text(db, translation)))}, which can't be changed here."));
            }
            if (several) problems.Add(Sentence($"{At(step)}'s teleport may lead elsewhere."));
            int price0 = Changes(fixes).Length - Changes(before).Length;
            return new Trial(fixes, problems, price0 + problems.Count * Unsettable + (several ? Elsewhere : 0) + (guard.Odds.Chance ? Random : 0), null, guard.Odds);
        }

        private Trial Clashed(Need need, int earlier, int step)
        {
            string text = need.Text(db, translation);
            string why = earlier == step
                ? $"{At(step)} needs {text}, which clashes with its other conditions, so it is left unmet."
                : $"{At(step)} needs {text}, but {At(earlier)} needs the opposite, so it is left unmet.";
            return new Trial(new Fixes(), [Sentence(why)], 0, text);
        }

        private string At(int step) => names[step];

        private static string Sentence(string text) => char.ToUpperInvariant(text[0]) + text[1..];

        private static bool Settable(Need need) => need.Kind is NeedKind.Switch or NeedKind.Variable or NeedKind.Item or NeedKind.Actor;

        private static bool Apply(Fixes fixes, Need need, int step, out int earlier)
        {
            var key = (need.Kind, need.Id);
            if (need.Kind != NeedKind.Variable)
            {
                int want = need.Value != 0 ? 1 : 0;
                if (!fixes.Set.TryGetValue(key, out var held))
                {
                    fixes.Set[key] = new Fix(step) { Want = want };
                    earlier = step;
                    return true;
                }
                earlier = held.Step;
                return held.Want == want;
            }
            if (!fixes.Set.TryGetValue(key, out var fix)) fixes.Set[key] = fix = new Fix(step);
            earlier = fix.Step;
            long value = need.Value;
            switch (need.Op)
            {
                case 0: (fix.Lo, fix.Hi) = (Math.Max(fix.Lo, value), Math.Min(fix.Hi, value)); break;
                case 2: fix.Hi = Math.Min(fix.Hi, value); break;
                case 3: fix.Lo = Math.Max(fix.Lo, value + 1); break;
                case 4: fix.Hi = Math.Min(fix.Hi, value - 1); break;
                case 5: fix.Not.Add(need.Value); break;
                default: fix.Lo = Math.Max(fix.Lo, value); break;
            }
            if (fix.Nearest(0) == null) return false;
            fix.Step = step;
            return true;
        }

        private PageOverlay Tentative(Fixes fixes) =>
            PageOverlay.From(state, fixes.Set.Select(fix => (fix.Key.Kind, fix.Key.Id, Becomes(fix.Key.Kind, fix.Key.Id, fix.Value))));

        private int Becomes(NeedKind kind, int id, Fix fix) => kind == NeedKind.Variable ? fix.Nearest(state.Variable(id)) ?? state.Variable(id) : fix.Want;

        private int Now(NeedKind kind, int id) => kind switch
        {
            NeedKind.Switch => state.Switch(id) ? 1 : 0,
            NeedKind.Variable => state.Variable(id),
            NeedKind.Item => state.Held(id) ? 1 : 0,
            _ => state.InParty(id) ? 1 : 0,
        };

        private Change[] Changes(Fixes fixes) =>
        [
            .. fixes.Set.OrderBy(fix => fix.Key.Kind).ThenBy(fix => fix.Key.Id)
                .Select(fix => new Change(fix.Key.Kind, fix.Key.Id, Now(fix.Key.Kind, fix.Key.Id), Becomes(fix.Key.Kind, fix.Key.Id, fix.Value)))
                .Where(change => change.Now != change.Becomes),
        ];
    }
}
