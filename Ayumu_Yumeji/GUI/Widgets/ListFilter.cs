namespace Ayumu_Yumeji.GUI;

internal sealed class ListFilter
{
    private string _applied = "\0";

    public string Text = "";

    public List<int> Rows { get; } = [];

    public void Reset() => (Text, _applied) = ("", "\0");

    public void Refresh() => _applied = "\0";

    public string Apply(int count, Func<int, string> name)
    {
        string filter = Text.Trim();
        if (filter == _applied) return filter;
        _applied = filter;
        Rows.Clear();
        for (int i = 0; i < count; i++)
            if (filter.Length == 0 || name(i).Contains(filter, StringComparison.OrdinalIgnoreCase)) Rows.Add(i);
        return filter;
    }
}
