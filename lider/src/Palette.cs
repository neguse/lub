// The boards that come down from the top of the view while they are needed: the search with what it finds, and the picture or sound that was opened.
using Lub;
using LiderCore;

class Palette
{
    // Flat and fixed to the view, the boards below each other from the middle of the top edge
    public Screen Screen = new Screen { Name = "palette", Position = new Vec3(0, 0, Space.R), Fills = true, Layout = new Stack { AlignX = 0, FromTop = true } };
    public Window SearchWindow = new Window { Content = new GameView { } };
    SearchView searchView = new SearchView { };
    Window assetWindow = new Window { Content = new GameView { } };
    public AssetView AssetBoard = new AssetView { };

    public void Init(Search search)
    {
        SearchWindow.Content = search;
        search.Window = SearchWindow;
        assetWindow.Content = new Asset { View = AssetBoard };
    }

    static float ScaleIn(Stage stage) => stage.Eye.Unrolled() ? Space.FlatScale * 0.8f : 1;

    // Whether the display point (x, y) is on the board of the search
    public bool OnSearch(float x, float y) => SearchWindow.ViewportRect is { } board && board.Contains(x, y);

    // Draws the pictures of the boards (outside the pass to the display), and puts the windows of those that are shown on the screen
    public void Prepare(Stage stage, Search search, MonoText text)
    {
        var w = stage.Work;
        var asset = w.ShownAsset;
        if (search.Shown)
            searchView.Prepare(search, text);
        AssetBoard.Prepare(asset, asset == "" ? "" : w.Relative(asset), text);
        Show(SearchWindow, search.Shown, 0);
        Show(assetWindow, asset != "", Screen.Windows.Count);
        var scale = ScaleIn(stage);
        SearchWindow.Size = new Vec2(SearchView.W * scale / Screen.ViewScale(), searchView.Height(scale) / Screen.ViewScale());
        assetWindow.Size = new Vec2(AssetView.W * scale / Screen.ViewScale(), AssetView.H * scale / Screen.ViewScale());
        Screen.Arrange();
    }

    // Has window on the screen, at index at, only while it is shown
    void Show(Window window, bool shown, int at)
    {
        var on = Screen.Windows.Contains(window);
        if (shown && !on)
            Screen.Windows.Insert(Math.Min(at, Screen.Windows.Count), window);
        else if (!shown && on)
        {
            Screen.Windows.Remove(window);
            window.Position = null;
        }
    }

    public void Draw(Stage stage, Canvas world)
    {
        var on = stage.Eye.CanvasOf(Screen, world);
        if (assetWindow.Position != null)
            AssetBoard.Draw(on, stage.AngleOf(assetWindow), stage.TopOf(assetWindow), ScaleIn(stage));
        if (SearchWindow.Position != null)
            searchView.Draw(on, stage.AngleOf(SearchWindow), stage.TopOf(SearchWindow), ScaleIn(stage));
    }
}
