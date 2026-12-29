// The states of the game that the user recorded by name. They last until lider is closed.
using LiderCore;

class SavedStates
{
    // The place in this list is where the version keeps the state
    public List<string> Names = [];
    // The number of the first state. The others have those below it, for AppTimeline takes the ones from 0 up, and DraftGame has -1
    const int FirstSlot = -2;

    // Records the state of version, in place of one of the same name. Tells why it could not ("" if it did)
    public string Save(GameVersion version, string name)
    {
        var at = Names.IndexOrNull(item => item == name) ?? Names.Count;
        if (version.Save(FirstSlot - at) is { } error)
            return $"状態「{name}」を控えられません: {error}";
        if (at == Names.Count)
            Names.Add(name);
        return "";
    }

    // Puts version back into the state. Tells why it could not ("" if it did): it then goes on as it was. null if there is no state of that name
    public string? Load(GameVersion version, string name)
    {
        if (Names.IndexOrNull(item => item == name) is not { } at)
            return null;
        return version.Load(FirstSlot - at) is { } error ? $"状態「{name}」に戻せません: {error}" : "";
    }
}
