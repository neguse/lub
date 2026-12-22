// What a window shows (its content).
using Lub;

namespace LiderCore;

interface IContent
{
    // The picture to show (null if none)
    TextureRef? Texture();
}

// Code: a row of tabs with open files. Draws the text of the shown tab into the window (PanelView; it has no picture to copy to the display)
class Code : IContent
{
    // Tabs (from the left) and the shown tab
    public List<Document> Tabs = [];
    public int Tab = 0;

    public static Code Make(Document doc)
    {
        var made = new Code { };
        made.Tabs.Add(doc);
        return made;
    }

    public Document Doc() => Tabs[Tab];
    // Editor view of the shown tab
    public int ViewId() => Doc().Id;

    public TextureRef? Texture()
    {
        return null;
    }
}

// The game's value tree and the load list (a picture drawn by InspectView)
class Inspector : IContent
{
    public required InspectView View;

    public TextureRef? Texture()
    {
        // Copies only pictures declared in the previous frame (nothing is declared while lider is hidden)
        return View.DeclaredAt == DeclareGap.Frame ? View.Texture : null;
    }
}

// A board showing the code next to the version the game is running (drawn by PanelView; it has no picture to copy to the display). It becomes a child of the code window
class Diff : IContent
{
    public required Code Code;

    public TextureRef? Texture()
    {
        return null;
    }
}

// Control hints (drawn by HintCard; it has no picture to copy to the display)
class Hints : IContent
{
    public required HintCard Card;

    public TextureRef? Texture()
    {
        return null;
    }
}

// Image and sound files (drawn by AssetView; it has no picture to copy to the display)
class Asset : IContent
{
    public required AssetView View;

    public TextureRef? Texture()
    {
        return null;
    }
}

// Game versions: the saved version (GameApp) and the version being edited (DraftGame; compiled from the unsaved text)
enum GameVersion
{
    Saved,
    Draft,
}

// The game picture
class GameView : IContent
{
    public GameVersion Version = GameVersion.Saved;

    public TextureRef? Texture()
    {
        return Version == GameVersion.Saved ? GameApp.Target : DraftGame.Target;
    }
}
