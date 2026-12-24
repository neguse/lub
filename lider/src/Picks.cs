// Which code drew what the mouse points at in the picture of the paused game: asked by a click, and by the mouse resting there.
// The game answers after it was asked (Gfx.Pick), so a question waits here for its answer.
using Lub;
using LiderCore;

// The code that drew what was clicked: the place in a file, and the instance whose method it is in ("" if it is in none)
record struct PickedCode(Place At, string Self);

class Picks
{
    // The code that drew what the mouse rests on, as lines to show, the innermost method first
    public List<string> What = [];
    const int MaxWhat = 3;
    // The version that is to answer (null while nothing is asked), and whether the question came from resting
    GameVersion? asked = null;
    bool resting = false;
    // Where the mouse is on the display, and for how many seconds it has been there. After RestSeconds the question is asked, and again after as long
    float x = 0;
    float y = 0;
    float still = 0;
    const float RestSeconds = 0.25f;

    // Asks what is drawn at the display point (atX, atY). Only the picture of the version that lider looks into is asked, and in XR none, since the ray of a hand does not reach it
    public void Ask(Stage stage, OpenGame game, GameWindows pictures, float atX, float atY, bool rest)
    {
        if (stage.Eye.InXr)
            return;
        pictures.Point(stage, game, atX, atY);
        if (pictures.Pointed is not { } on || on != GameWindows.Of(stage, game.Watched()))
            return;
        game.Watched().Pick(pictures.Uv);
        asked = game.Watched();
        resting = rest;
    }

    // Follows the mouse at the display point (atX, atY). bare tells whether it is on the picture of the paused game, with nothing of lider in front
    public void Rest(Stage stage, OpenGame game, GameWindows pictures, bool bare, float atX, float atY, float dt)
    {
        var moved = atX != x || atY != y;
        x = atX;
        y = atY;
        if (moved || !bare)
        {
            still = 0;
            What = [];
            return;
        }
        still += dt;
        if (still < RestSeconds || asked is { } version && game.Versions().Contains(version))
            return;
        still = 0;
        Ask(stage, game, pictures, x, y, true);
    }

    // Takes the answer when there is one. Gives the code that drew what was clicked: the innermost of the callers that is in a file of the game
    public PickedCode? Take(Workspace w, Search search)
    {
        if (asked is not { } version || version.PickResult() is not { } hit)
            return null;
        asked = null;
        List<PickCaller> callers = hit.Draw < 0 ? [] : hit.Callers;
        if (resting)
        {
            What = Lines(w, search, callers);
            return null;
        }
        foreach (var caller in callers)
            if (PlaceOf(w, caller.Site) is { } at)
                return new PickedCode(at, caller.Self);
        return null;
    }

    // The place of a site ("path:line") in a file of the game (null if it is in none)
    static Place? PlaceOf(Workspace w, string site)
    {
        var colon = TraceLog.LastColon(site);
        if (colon <= 0 || site.Slice(colon + 1).ToIntOrNull() is not { } line || w.Resolve(site.Slice(0, colon)) is not { } path)
            return null;
        return new Place { Path = path, Line = line - 1, Col = 0 };
    }

    // The callers that are in files of the game, as "method (file:line)"
    static List<string> Lines(Workspace w, Search search, List<PickCaller> callers)
    {
        List<string> lines = [];
        foreach (var caller in callers)
        {
            if (PlaceOf(w, caller.Site) is not { } at)
                continue;
            var method = search.MethodAt(at.Path, at.Line + 1);
            var place = $"{w.Relative(at.Path)}:{at.Line + 1}";
            lines.Add($"{(lines.Count > 0 ? "← " : "")}{(method != "" ? $"{method} ({place})" : place)}");
            if (lines.Count == MaxWhat)
                break;
        }
        return lines;
    }
}
