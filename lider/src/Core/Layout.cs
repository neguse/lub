// Arrangement rules: lay out windows on a screen.
// From the window order and the screen size, determines each window's position on the surface (X and Y of Position) and size (Size).
// Depth (Z of Position) is not changed.
using Lub;

namespace LiderCore;

union Layout(Strip, Even, MainStack, Stack, Full);

static class Layouts
{
    public static void Arrange(this Layout layout, Screen screen, Window? held)
    {
        switch (layout)
        {
            case Strip strip:
                strip.Arrange(screen, held);
                break;
            case Even even:
                even.Arrange(screen, held);
                break;
            case MainStack main:
                main.Arrange(screen, held);
                break;
            case Stack stack:
                stack.Arrange(screen, held);
                break;
            case Full full:
                full.Arrange(screen);
                break;
        }
    }

    // Edges of window that can be dragged to resize (sum of 1 for right and 2 for bottom)
    public static int Edges(this Layout layout, Screen screen, Window window) => layout switch
    {
        // Code windows are the ones with their own size
        Strip => window.Content is Code ? 3 : 0,
        MainStack main => main.Edges(screen, window),
        Even or Stack or Full => 0,
    };

    // Grows window's width by dx and height by dy meters (shrinks it if negative). The rule decides which boundary moves
    public static void Grow(this Layout layout, Screen screen, Window window, float dx, float dy)
    {
        switch (layout)
        {
            case Strip:
                if (window.Content is not Code)
                    break;
                var perPx = PanelView.BaseW / PanelView.BasePxW * window.Scale;
                window.Resize(window.WidthPx + (int)Math.Round(dx / perPx), window.HeightPx + (int)Math.Round(dy / perPx));
                break;
            case MainStack main:
                main.Grow(screen, window, dx, dy);
                break;
            case Even or Stack or Full:
                break;
        }
    }

    // A message to the rule (changes per-rule settings). Unknown messages do nothing and return false
    public static bool Tell(this Layout layout, string message) => layout switch
    {
        MainStack main => main.Tell(message),
        Strip or Even or Stack or Full => false,
    };

    // The notation of a rule in a saved arrangement: a name and values, like "MainStack mains=1"
    public static string Describe(Layout layout) => layout switch
    {
        Strip => "Strip",
        Even even => even.Rows ? "Even rows" : "Even",
        MainStack main => $"MainStack mains={main.Mains}{Weights("widths", main.Widths)}{Weights("heights", main.Heights)}",
        Stack stack => $"Stack {stack.AlignX} {(stack.FromTop ? "top" : "bottom")} {stack.Margin}",
        Full => "Full",
    };

    static string Weights(string name, List<float> values) => values.Count > 0 ? $" {name}={values.Select(v => $"{v}").Join(",")}" : "";

    static List<float> ParseWeights(string text)
    {
        List<float> values = [];
        foreach (var part in text.SplitBy(","))
            if (part.ToFloatOrNull() is { } v)
                values.Add(v);
        return values;
    }

    public static Layout Parse(string text)
    {
        var f = text.SplitBy(" ");
        if (f[0] == "Strip")
            return new Strip { };
        if (f[0] == "Even")
            return new Even { Rows = f.Count > 1 && f[1] == "rows" };
        if (f[0] == "MainStack")
            return ParseMainStack(f);
        if (f[0] == "Stack" && f.Count > 3)
            return new Stack { AlignX = f[1].ToFloatOrNull() ?? 1, FromTop = f[2] == "top", Margin = f[3].ToFloatOrNull() ?? 0.03f };
        return new Full { };
    }

    static MainStack ParseMainStack(List<string> f)
    {
        var main = new MainStack { };
        for (var i = 1; i < f.Count; i++)
        {
            var pair = f[i].SplitBy("=");
            // A number without a name is the width ratio for the first window (the old notation)
            if (pair.Count == 1 && f[i].ToFloatOrNull() is { } ratio && ratio > 0 && ratio < 1)
                main.Widths = [ratio, 1 - ratio];
            else if (pair.Count == 2 && pair[0] == "mains" && pair[1].ToIntOrNull() is { } mains)
                main.Mains = mains;
            else if (pair.Count == 2 && pair[0] == "widths")
                main.Widths = ParseWeights(pair[1]);
            else if (pair.Count == 2 && pair[0] == "heights")
                main.Heights = ParseWeights(pair[1]);
        }
        return main;
    }
}

// Message names
static class LayoutMessage
{
    // Increase or decrease the number of leading windows laid out one per column
    public const string MoreMains = "mains+";
    public const string FewerMains = "mains-";
}

// A single horizontal row. Windows keep their own size (Window.UnscaledSize and Scale) and are laid out from the left with Gap between them.
// The center of the Screen.Origin window (the first window if none) is placed at the center of the screen.
// The window that is grabbed (held) is not moved, and when it crosses the center of a neighboring window they swap places in the order
class Strip
{
    // Gap between windows (meters)
    public const float Gap = 0.06f;

    public void Arrange(Screen screen, Window? held)
    {
        var windows = screen.Windows;
        if (held is { } moving && moving.Position is { } position && windows.IndexOrNull(window => window == moving) is { } at)
        {
            if (at + 1 < windows.Count && windows[at + 1].Position is { } next && position.X > next.X)
                Swap(windows, at, at + 1);
            else if (at > 0 && windows[at - 1].Position is { } previous && position.X < previous.X)
                Swap(windows, at, at - 1);
        }
        // Center of Origin when laid out with the first window's center at 0
        var origin = 0.0f;
        var right = 0.0f;
        for (var i = 0; i < windows.Count; i++)
        {
            var half = windows[i].UnscaledSize().X * windows[i].Scale * 0.5f;
            var center = i == 0 ? 0 : right + half;
            right = center + half + Gap;
            if (windows[i] == screen.Origin)
                origin = center;
        }
        right = 0.0f;
        for (var i = 0; i < windows.Count; i++)
        {
            var window = windows[i];
            var size = window.UnscaledSize() * window.Scale;
            var half = size.X * 0.5f;
            var center = i == 0 ? 0 : right + half;
            right = center + half + Gap;
            if (window == held)
                continue;
            window.Place(center - origin, 0);
            window.Size = size;
        }
    }

    static void Swap(List<Window> windows, int a, int b)
    {
        var w = windows[a];
        windows[a] = windows[b];
        windows[b] = w;
    }
}

// Shared by rules that split the screen into cells: assigns cell centers and sizes to windows in order.
// The window that is grabbed (held) is not moved, and when its center enters another cell it swaps places in the order with that cell's window
static class Tiles
{
    public static void Assign(Screen screen, Window? held, List<Vec2> centers, List<Vec2> sizes)
    {
        var windows = screen.Windows;
        if (held is { } moving && moving.Position is { } p && windows.IndexOrNull(window => window == moving) is { } at)
        {
            for (var i = 0; i < windows.Count; i++)
            {
                if (i == at || Math.Abs(p.X - centers[i].X) > sizes[i].X * 0.5f || Math.Abs(p.Y - centers[i].Y) > sizes[i].Y * 0.5f)
                    continue;
                windows[at] = windows[i];
                windows[i] = moving;
                break;
            }
        }
        for (var i = 0; i < windows.Count; i++)
        {
            windows[i].Size = sizes[i];
            if (windows[i] != held || windows[i].Position == null)
                windows[i].Place(centers[i].X, centers[i].Y);
        }
    }
}

// Shows windows in order, split evenly into columns (rows with Rows)
class Even
{
    public bool Rows = false;

    public void Arrange(Screen screen, Window? held)
    {
        var n = screen.Windows.Count;
        var w = screen.Size.X;
        var h = screen.Size.Y;
        List<Vec2> centers = [];
        List<Vec2> sizes = [];
        for (var i = 0; i < n; i++)
        {
            centers.Add(Rows ? new Vec2(0, h * 0.5f - h * (i + 0.5f) / n) : new Vec2(-w * 0.5f + w * (i + 0.5f) / n, 0));
            sizes.Add(Rows ? new Vec2(w, h / n) : new Vec2(w / n, h));
        }
        Tiles.Assign(screen, held, centers, sizes);
    }
}

// Lays out the first Mains windows from the left, one per column, and stacks the rest from the top in the rightmost column.
// Column widths and stacked window heights are divided by weight ratios (Widths, Heights). Where no weight is given, the average of the given weights is used.
// If there are no remaining windows, the leading windows alone divide the screen
class MainStack
{
    public int Mains = 1;
    // Column width weights (from the left) and stacked window height weights (from the top)
    public List<float> Widths = [];
    public List<float> Heights = [];
    // Minimum ratio left to one column or one window
    const float MinShare = 0.1f;

    // Number of windows laid out one per column, and the number of columns (the stack column counts as one)
    static int MainsOf(int mains, int n)
    {
        return Math.Max(0, Math.Min(mains, n));
    }

    static int ColumnsOf(int mains, int n)
    {
        return MainsOf(mains, n) + (n > MainsOf(mains, n) ? 1 : 0);
    }

    // Ratios of the first n weights in weights. Where no weight is given, the average of the given weights is used (an equal split if none is given)
    static List<float> Shares(List<float> weights, int n)
    {
        var known = 0.0f;
        var count = 0;
        for (var i = 0; i < n && i < weights.Count; i++)
            if (weights[i] > 0)
            {
                known += weights[i];
                count++;
            }
        var rest = count > 0 ? known / count : 1;
        List<float> shares = [];
        var sum = 0.0f;
        for (var i = 0; i < n; i++)
        {
            shares.Add(i < weights.Count && weights[i] > 0 ? weights[i] : rest);
            sum += shares[i];
        }
        for (var i = 0; i < n; i++)
            shares[i] /= sum;
        return shares;
    }

    public void Arrange(Screen screen, Window? held)
    {
        var n = screen.Windows.Count;
        var w = screen.Size.X;
        var h = screen.Size.Y;
        if (n == 0)
            return;
        var mains = MainsOf(Mains, n);
        var widths = Shares(Widths, ColumnsOf(Mains, n));
        var heights = Shares(Heights, n - mains);
        List<Vec2> centers = [];
        List<Vec2> sizes = [];
        var left = -w * 0.5f;
        for (var i = 0; i < mains; i++)
        {
            centers.Add(new Vec2(left + w * widths[i] * 0.5f, 0));
            sizes.Add(new Vec2(w * widths[i], h));
            left += w * widths[i];
        }
        var top = h * 0.5f;
        for (var i = mains; i < n; i++)
        {
            var share = heights[i - mains];
            centers.Add(new Vec2(left + w * widths[mains] * 0.5f, top - h * share * 0.5f));
            sizes.Add(new Vec2(w * widths[mains], h * share));
            top -= h * share;
        }
        Tiles.Assign(screen, held, centers, sizes);
    }

    // The right edge can be dragged on windows with a column to their right. The bottom edge can be dragged on windows with a window stacked below them
    public int Edges(Screen screen, Window window)
    {
        var n = screen.Windows.Count;
        if (screen.Windows.IndexOrNull(item => item == window) is not { } at || window.Position == null)
            return 0;
        var mains = MainsOf(Mains, n);
        var column = Math.Min(at, mains);
        return (column + 1 < ColumnsOf(Mains, n) ? 1 : 0) + (at >= mains && at + 1 < n ? 2 : 0);
    }

    // Horizontally, moves the right boundary of window's column (for the rightmost column, the left boundary). Vertically, moves the bottom boundary of the stacked window (for the bottom one, the top boundary)
    public void Grow(Screen screen, Window window, float dx, float dy)
    {
        var n = screen.Windows.Count;
        if (screen.Windows.IndexOrNull(item => item == window) is not { } at || screen.Size.X <= 0 || screen.Size.Y <= 0)
            return;
        var mains = MainsOf(Mains, n);
        var columns = ColumnsOf(Mains, n);
        var column = Math.Min(at, mains);
        if (dx != 0 && columns > 1)
            Widths = Moved(Shares(Widths, columns), column, dx / screen.Size.X);
        if (dy != 0 && at >= mains && n - mains > 1)
            Heights = Moved(Shares(Heights, n - mains), at - mains, dy / screen.Size.Y);
    }

    // Ratios after growing the at-th entry by by (a ratio of the whole) and taking that amount from its neighbor (the next one, or the previous one if it is the last)
    static List<float> Moved(List<float> shares, int at, float by)
    {
        var other = at + 1 < shares.Count ? at + 1 : at - 1;
        var both = shares[at] + shares[other];
        var grown = Math.Max(MinShare, Math.Min(both - MinShare, shares[at] + by));
        shares[at] = grown;
        shares[other] = both - grown;
        return shares;
    }

    public bool Tell(string message)
    {
        if (message == LayoutMessage.MoreMains)
            Mains++;
        else if (message == LayoutMessage.FewerMains)
            Mains = Math.Max(0, Mains - 1);
        else
            return false;
        return true;
    }
}

// Stacks windows vertically from a screen edge. Sizes stay as the windows have them.
// Horizontally aligned by AlignX (-1 left edge, 0 center, 1 right edge); vertically stacked downward from the top edge if FromTop, otherwise upward from the bottom edge
class Stack
{
    public float AlignX = 1;
    public bool FromTop = false;
    // Gap between the edge and windows, and between windows
    public float Margin = 0.03f;

    public void Arrange(Screen screen, Window? held)
    {
        var edge = screen.Size.Y * 0.5f - Margin;
        foreach (var window in screen.Windows)
        {
            var x = AlignX * (screen.Size.X * 0.5f - Margin - window.Size.X * 0.5f);
            window.Place(x, FromTop ? edge - window.Size.Y * 0.5f : -edge + window.Size.Y * 0.5f);
            edge -= window.Size.Y + Margin;
        }
    }
}

// Shows only the first window, filling the screen. Other windows are not shown
class Full
{
    public void Arrange(Screen screen)
    {
        var shown = screen.Windows.FirstOrNull(window => true);
        foreach (var window in screen.Windows)
        {
            if (window != shown)
            {
                window.Position = null;
                continue;
            }
            window.Place(0, 0);
            window.Size = screen.Size;
        }
    }
}
