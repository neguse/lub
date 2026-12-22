// What a window shows (its content).
using Lub;

namespace LiderCore;

union Content(Code, Inspector, Diff, Hints, Asset, GameView, Osk, Search);

static class Contents
{
    // The picture to copy to the display (null for the contents that lider draws in front of the display itself, and while there is none)
    public static TextureRef? Picture(this Content content) => content switch
    {
        // Only a picture declared in the previous frame (nothing is declared while lider is hidden)
        Inspector inspector => inspector.View.DeclaredAt == DeclareGap.Frame ? inspector.View.Texture : null,
        GameView view => view.Version == GameVersion.Saved ? GameApp.Target : DraftGame.Target,
        Code or Diff or Hints or Asset or Osk or Search => null,
    };
}

// Code: a row of tabs with open files. PanelView draws the text of the shown tab into the window
class Code
{
    // Tabs (from the left) and the shown tab
    public List<Document> Tabs = [];
    public int Tab = 0;

    public static Code Make(Document doc) => new Code { Tabs = [doc] };

    public Document Doc() => Tabs[Tab];
    // Editor view of the shown tab
    public int ViewId() => Doc().Id;
}

// The game's value tree and the load list (a picture drawn by InspectView)
class Inspector
{
    public required InspectView View;
}

// A board showing the code next to the version the game is running (drawn by PanelView). It becomes a child of the code window
class Diff
{
    public required Code Code;
}

// Control hints (drawn by HintCard)
class Hints
{
    public required HintCard Card;
}

// Image and sound files (drawn by AssetView)
class Asset
{
    public required AssetView View;
}

// Game versions: the saved version (GameApp) and the version being edited (DraftGame; built from the unsaved text)
enum GameVersion
{
    Saved,
    Draft,
}

// The game picture
class GameView
{
    public GameVersion Version = GameVersion.Saved;
}
