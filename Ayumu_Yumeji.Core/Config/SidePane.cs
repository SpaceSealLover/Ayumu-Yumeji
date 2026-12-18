namespace Ayumu_Yumeji.Config;

internal sealed class SidePane(string home)
{
    public const string Left = "left", Right = "right";

    public readonly string Home = home;
    public string Side = home;
    public bool Stuck = true;
    public float Width;
    public PanePlace Float;

    public bool OnRight => Side == Right;

    public void Dock(bool right) => (Stuck, Side) = (true, right ? Right : Left);
}
