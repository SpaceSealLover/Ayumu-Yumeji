using Hexa.NET.ImGui;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed class MapMusic
{
    private readonly SoundPlayer _player = new();
    private (string Path, int Volume, int Tempo, int Balance) _asked = ("", 0, 0, 0);
    private string _name = "";
    private (string Name, int Volume, int Tempo, int Balance)? _found;
    private (Map? Map, PageOverlay? Pages) _foundFor;
    private double _foundAt = double.NegativeInfinity;
    private Task<(string Name, int Volume, int Tempo, int Balance)?>? _arrivals;
    private (int Map, GameIndex? Index) _arrivalsFor;
    private (Game? Game, int Map, (string Name, int Volume, int Tempo, int Balance)? Music) _arrived;
    private bool _arrivalsUsed;
    private (GameIndex? Index, MapBgm Bgm) _bgm;

    public string FileName { get; private set; } = "";

    public bool Heard => _player.Playing;

    public void Update(Workspace work, Map? map, bool on)
    {
        if (map == null || work.Game is not { } game)
        {
            Stop();
            (_found, FileName) = (null, "");
            return;
        }
        double now = ImGui.GetTime();
        var foundFor = (map, work.Pages);
        if (foundFor != _foundFor || now - _foundAt > 1.0 || _arrivals is { IsCompleted: true } && !_arrivalsUsed)
        {
            (_found, _foundFor, _foundAt) = (Wanted(work, game, map), foundFor, now);
            FileName = _found is not { Name: var name } || ResourceUses.IsNone(name) ? "" : Path.GetFileName(game.FilePath("Music", name)) ?? name;
        }
        if (!on || work.Sounds.Playing || _found is not { } music || ResourceUses.IsNone(music.Name))
        {
            Stop();
            return;
        }
        string path = game.FilePath("Music", music.Name) ?? "";
        var asked = (path, music.Volume, music.Tempo, music.Balance);
        if (asked != _asked)
        {
            bool goesOn = path.Length > 0 && string.Equals(path, _player.Path, StringComparison.OrdinalIgnoreCase) &&
                          (music.Tempo, music.Balance) == (_asked.Tempo, _asked.Balance);
            _asked = asked;
            if (!goesOn)
            {
                _player.Stop();
                _name = music.Name;
                if (path.Length == 0) work.Log.LogError($"Music\\{music.Name} is not in the game folder.");
                else if (_player.Play(path, music.Volume, music.Tempo, music.Balance, loop: true) is { } why)
                    work.Log.LogError($"Could not play Music\\{music.Name}: {why}");
            }
        }
        if (_player.Playing) _player.SetVolume(_asked.Volume);
        if (_player.Update(now) is { } failed) work.Log.LogError($"Could not play Music\\{_name}: {failed}");
    }

    public void Stop()
    {
        _player.Stop();
        _asked = ("", 0, 0, 0);
    }

    private (string Name, int Volume, int Tempo, int Balance)? Wanted(Workspace work, Game game, Map map)
    {
        var (known, music) = MapBgm.Own(game, map, work.Pages);
        if (known) return music;
        if (work.Index is not { } index) return null;
        if (_arrivalsFor != (map.Id, index))
        {
            int target = map.Id;
            if (_bgm.Index != index) _bgm = (index, new MapBgm(game, index));
            var bgm = _bgm.Bgm;
            (_arrivalsFor, _arrivalsUsed) = ((target, index), false);
            _arrivals = Task.Run(() => bgm.ArrivalMusic(target));
        }
        if (_arrivals is { IsCompleted: true } done && !_arrivalsUsed)
            (_arrived, _arrivalsUsed) = ((game, map.Id, done.IsCompletedSuccessfully ? done.Result : null), true);
        return _arrived.Game == game && _arrived.Map == map.Id ? _arrived.Music : null;
    }
}
