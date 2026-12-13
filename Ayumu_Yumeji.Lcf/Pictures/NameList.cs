namespace Ayumu_Yumeji.Lcf;

public sealed class NameList : List<string>
{
    public HashSet<string> Rtp { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string Label(string name) => Label(name, Rtp.Contains(name));

    public static string Label(string name, bool rtp) => rtp ? name + " <RTP>" : name;
}
