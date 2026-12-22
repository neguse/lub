// Keeps the window order, tabs and focus, window sizes, and each tab's cursor and top line when lider starts over (a hot reload that cannot keep the state, and App.Restart).
// All values are lost then, so this writes them to a file in the last frame (App.Quitting) and reads them back in Init.
// The last frame also comes when lub exits. The Sys.Seconds at write time (seconds since the lub process started) is written along with it,
// and if the Sys.Seconds at read time is earlier than that or more than Seconds seconds later (a later lub launch read it), the file is discarded unused.
using Lub;
using LiderEditor;

namespace LiderCore;

static class Session
{
    // Seconds allowed between writing and reading
    public const float Seconds = 10;

    // View ids and top lines (from 1) of restored tabs. Applied by ScrollTops once the line height is known
    static readonly List<int> topIds = [];
    static readonly List<int> topLines = [];

    static string PathIn(Workspace w)
    {
        return $"{w.Root}/.lub/lider-session.txt";
    }

    // Line 1 is "<Sys.Seconds when written> <index of the focused window>".
    // Per window, "window <shown tab> <width> <height> <scale> <whether the size was set>", followed per tab by "tab <line> <column> <top line> <path from Root>" (line and column from 0, top line from 1)
    public static void Save(Workspace w, float now)
    {
        List<string> lines = [$"{now} {(w.FocusWindow is { } focusWindow ? w.Windows().IndexOrNull(item => item == focusWindow) ?? -1 : -1)}"];
        foreach (var window in w.Windows())
        {
            lines.Add($"window {window.Code().Tab} {window.WidthPx} {window.HeightPx} {window.Scale} {(window.Sized ? 1 : 0)}");
            foreach (var doc in window.Code().Tabs)
                lines.Add($"tab {doc.Line()} {doc.Col()} {EditorHost.FirstLine(doc.Id)} {w.Relative(doc.Path)}");
        }
        _ = Io.SaveText(PathIn(w), lines.Join("\n"));
    }

    // If a layout was written before recreation, arranges the windows that way (the file is deleted after reading). true if restored.
    // Tabs that cannot be opened (unnamed docs, deleted files) are skipped, and windows with no openable tab are not created
    public static bool Restore(Workspace w, float now)
    {
        var path = PathIn(w);
        if (Io.LoadText(path).Text is not { } text || text == "")
            return false;
        EditorHost.RemoveFile(path);
        var lines = text.SplitBy("\n");
        var head = lines[0].SplitBy(" ");
        if (head.Count != 2 || head[0].ToFloatOrNull() is not { } at || head[1].ToIntOrNull() is not { } focus || now < at || now - at > Seconds)
            return false;
        // Restored windows go on the code screen (placement on other screens is not recorded)
        foreach (var old in w.Windows())
            w.TakeOut(old);
        w.FocusWindow = null;
        // The line of the window whose tabs are being read
        List<string>? opened = null;
        List<Document> docs = [];
        // Index of the window in the written order (it differs from the index in the restored order when windows without openable tabs are skipped)
        var n = -1;
        var focused = 0;
        for (var i = 1; i <= lines.Count; i++)
        {
            List<string> f = i < lines.Count ? lines[i].SplitBy(" ") : ["window"];
            if (f[0] == "tab" && f.Count >= 5 && f[4] != "")
            {
                // The path may contain spaces
                var rel = f[4];
                for (var k = 5; k < f.Count; k++)
                    rel = $"{rel} {f[k]}";
                // Files outside Root are written with their path as is
                if (w.Open(rel.StartsWith("/") ? rel : w.PathOf(rel)) is not { } doc)
                    continue;
                doc.MoveTo(f[1].ToIntOrNull() ?? 0, f[2].ToIntOrNull() ?? 0);
                topIds.Add(doc.Id);
                topLines.Add(f[3].ToIntOrNull() ?? 0);
                docs.Add(doc);
            }
            if (f[0] != "window")
                continue;
            if (opened != null)
                n++;
            if (opened is { } spec && docs.Count > 0)
            {
                var window = new Window { Content = Code.Make(docs[0]) };
                for (var k = 1; k < docs.Count; k++)
                    window.Code().Tabs.Add(docs[k]);
                window.Code().Tab = Math.Clamp(spec[1].ToIntOrNull() ?? 0, 0, docs.Count - 1);
                window.Resize(spec[2].ToIntOrNull() ?? 0, spec[3].ToIntOrNull() ?? 0);
                window.Scale = spec[4].ToFloatOrNull() ?? 1;
                window.Sized = spec[5] == "1";
                if (n <= focus)
                    focused = w.CodeScreen.Windows.Count;
                w.CodeScreen.Windows.Add(window);
            }
            // The next window's line (a sentinel at the end)
            opened = f;
            docs = [];
        }
        if (w.CodeScreen.Windows.Count > 0)
            w.FocusWindow = w.CodeScreen.Windows[focused];
        return true;
    }

    // Scrolls restored tabs to their top lines (once, after the editor's line height is known)
    public static void ScrollTops()
    {
        for (var i = 0; i < topIds.Count; i++)
            EditorHost.ScrollToLine(topIds[i], topLines[i]);
        topIds.Clear();
        topLines.Clear();
    }
}
