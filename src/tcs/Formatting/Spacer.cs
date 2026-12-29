using Parse;

namespace Formatting;

// Settles the white space in front of each token by what the Sheet says.
class Spacer
{
    public required string Text;
    public required Layout Layout;
    public required string LineBreak;
    public Sheet Sheet = new Sheet { };
    List<Spot> spots = [];

    // ---- How it stands

    public void Measure(List<Token> tokens)
    {
        var line = 0;
        // The mark that some editors put in front of UTF-8 stays.
        var end = Layout.At(0) == 0xEF ? 3 : 0;
        foreach (var token in tokens)
        {
            var spot = new Spot
            {
                Kind = token.Kind,
                Start = token.Start,
                End = token.End,
                Before = end,
                HasComment = Layout.Has(end, token.Start, '/'),
                IsCloseBefore = Signs.IsCloseBefore(token.Kind),
                IsCloseBehind = Signs.IsCloseBehind(token.Kind),
                BreaksBefore = Signs.BreaksBefore(token.Kind),
                BreaksBehind = Signs.BreaksBehind(token.Kind),
            };
            var last = Layout.LineStart(end, token.Start);
            spot.LinesBefore = Layout.CountLines(end, token.Start);
            spot.SpacesBefore = last > end ? Layout.Width(last, token.Start, 0) : Layout.WidthHere(end, token.Start);
            spot.Lines = spot.LinesBefore;
            spot.Spaces = spot.SpacesBefore;
            line += spot.Lines > 0 ? 1 : 0;
            spot.Line = line;
            if (spots.Count > 0) spots[spots.Count - 1].LineEnd = Layout.NextLine(end, token.Start);
            spots.Add(spot);
            spot.IsBehindLineEnd = spot.HasComment ? CommentsAt(spots.Count - 1).HasLineEnd() : spot.Lines > 0;
            end = token.End;
        }
        Sheet.Spots = spots;
    }

    // ---- What becomes of it

    public void Settle()
    {
        Order();
        Place(0, 0);
        var keepsLine = 0;
        var keepsSpaces = 0;
        var keepsPlace = 0;
        for (var i = 1; i < spots.Count; i++)
        {
            keepsLine += spots[i - 1].KeepsLine;
            keepsSpaces += spots[i - 1].KeepsSpaces;
            keepsPlace += spots[i - 1].KeepsPlace;
            spots[i].IsStill = keepsPlace > 0;
            spots[i].IsKept = keepsSpaces > 0;
            if (keepsLine == 0 && SettleLines(i) || keepsSpaces > 0) continue;
            SettleSpaces(i);
        }
        FollowAnchors();
        foreach (var spot in spots) spot.Spaces = Math.Max(0, spot.Spaces);
    }

    // So many line breaks stand at least in front of token number `at`, if the rules say anything about them.
    public int? BreaksAt(int at)
    {
        if (IsEnd(at)) return 0;
        if (at == 0) return spots[at].BreaksBefore;
        if (spots[at - 1].BreaksBehind is not { } behind) return spots[at].BreaksBefore;
        return Math.Max(behind, spots[at].BreaksBefore ?? 0);
    }

    // Whether nothing is left to settle.
    bool SettleLines(int at)
    {
        if (BreaksAt(at) is not { } least) return false;
        var spot = spots[at];
        var spaces = SpacesAt(spot.Start);
        if (least > spot.Lines)
        {
            spot.Lines = least;
            spot.Spaces = spaces;
            spot.IsPlaced = true;
            return true;
        }
        if (spot.Lines > 0 && spot.Spaces != spaces && !spot.StaysOnLine)
        {
            Place(at, spaces);
            return true;
        }
        return least > 0;
    }

    // Lets the token stand behind so many spaces on its line.
    void Place(int at, int spaces)
    {
        var spot = spots[at];
        spot.IsPlaced = spaces != spot.SpacesBefore;
        spot.Spaces = spaces;
        if (!spot.HasComment) return;
        // Between tokens on one line comments stay as they are.
        spot.Lines = spot.LinesBefore;
        spot.IsPlaced = spot.IsPlaced && spot.Lines > 0;
        spot.Spaces = spot.SpacesBefore;
        if (!spot.IsPlaced) return;
        // Behind a comment on its own line, the token may stand elsewhere.
        var comments = CommentsAt(at);
        comments.Write(spot.Lines, Math.Max(0, spaces));
        spot.Spaces = comments.Column;
    }

    Comments CommentsAt(int at)
    {
        var comments = new Comments { Spacer = this, Layout = Layout, Token = at, Start = spots[at].Before, End = spots[at].Start };
        comments.Read();
        return comments;
    }

    void SettleSpaces(int at)
    {
        var spot = spots[at];
        if (spot.HasComment || spot.Lines > 0 && !spot.IsTied) return;
        spot.Lines = 0;
        spot.Spaces = spots[at - 1].IsCloseBehind || spot.IsCloseBefore ? 0 : 1;
    }

    // ---- Regions

    // Puts the regions and the anchors into the order of the text, and each into the one around it.
    void Order()
    {
        List<Region> regions = [];
        Region? around = null;
        // Of two that begin at the same place, the longer one holds the other one.
        foreach (var region in Sheet.Regions.OrderBy(one => (long)one.Start * 0x80000000L - one.End))
        {
            while (around is { } one && one.End <= region.Start) around = one.Around;
            if (region.Start == region.End || regions.Count > 0 && IsSame(regions[regions.Count - 1], region)) continue;
            region.Around = around;
            around = region;
            regions.Add(region);
        }
        Sheet.Regions = regions;
        Sheet.Anchors = Sheet.Anchors.OrderBy(one => one.First);
        Anchor? holder = null;
        foreach (var anchor in Sheet.Anchors)
        {
            while (holder is { } one && one.Last <= anchor.First) holder = one.Around;
            anchor.Around = holder;
            holder = anchor;
        }
    }

    static bool IsSame(Region a, Region b) => a.Start == b.Start && a.End == b.End;

    // The smallest region around the byte.
    Region? RegionAt(int place)
    {
        var regions = Sheet.Regions;
        var from = 0;
        var to = regions.Count;
        while (from < to)
        {
            var middle = (from + to) / 2;
            if (regions[middle].Start <= place) from = middle + 1;
            else to = middle;
        }
        Region? at = from == 0 ? null : regions[from - 1];
        while (at is { } region && region.End <= place) at = region.Around;
        return at;
    }

    // How far a line begins to the right whose first byte is this one.
    public int SpacesAt(int place)
    {
        var levels = 0;
        var at = RegionAt(place);
        while (at is { } region)
        {
            levels += region.Levels;
            if (region.Base is { } token)
            {
                var first = region.IsAtBase ? token : FirstOnLine(token);
                if (region.If == first) levels++;
                return ColumnOf(first) + levels * Layout.Level;
            }
            at = region.Around;
        }
        return levels * Layout.Level;
    }

    int FirstOnLine(int token)
    {
        var at = token;
        while (at > 0 && spots[at].Lines == 0) at--;
        return at;
    }

    // The column in which the token now stands, and the one in which it ends.
    int ColumnOf(int token) => spots[token].Spaces + (token == 0 || spots[token].Lines > 0 ? 0 : ColumnBehind(token - 1));

    public int ColumnBehind(int token)
    {
        var column = 0;
        var at = token;
        while (true)
        {
            var spot = spots[at];
            var line = Layout.LineStart(spot.Start, spot.End);
            column += Layout.Width(line, spot.End, 0);
            if (line > spot.Start) return column;
            column += spot.Spaces;
            if (at == 0 || spot.Lines > 0) return column;
            at--;
        }
    }

    // So many line breaks belong behind token number `at` wherever it stands.
    public int BreaksBehind(int at) => spots[at].BreaksBehind ?? 0;

    public bool IsEnd(int token) => spots[token].Kind == TokenKind.End;
    public bool IsInText(int token) => spots[token].IsInText;

    // ---- What moves along

    void FollowAnchors()
    {
        // Where a token stood before it moved along.
        Dictionary<int, int> moved = [];
        var next = 0;
        Anchor? around = null;
        for (var i = 1; i < spots.Count; i++)
        {
            while (next < Sheet.Anchors.Count && Sheet.Anchors[next].First < i)
            {
                around = Sheet.Anchors[next];
                next++;
            }
            while (around is { } one && one.Last < i) around = one.Around;
            var spot = spots[i];
            if (spot.Lines == 0 || spot.IsStill || BreaksAt(i) != null && !(spot.StaysOnLine && spot.LinesBefore > 0) || around is not { } anchor) continue;
            var first = anchor.First;
            while (first > 0 && spots[first].LinesBefore == 0) first--;
            var way = ColumnOf(first) - spots[first].SpacesBefore;
            if (way == 0) continue;
            moved[i] = spot.Spaces;
            Place(i, spot.Spaces + way);
        }
        foreach (var region in Sheet.Regions)
        {
            if (region.Base is not { } token) continue;
            var at = region.IsAtBase ? token : FirstOnLine(token);
            while (!moved.ContainsKey(at) && at > 0 && spots[at].Lines == 0) at--;
            if (moved.GetOrNull(at) is not { } before) continue;
            var way = ColumnOf(at) - before;
            for (var i = region.First; i <= region.Last; i++)
            {
                var spot = spots[i];
                if (way == 0 || spot.Lines == 0 || spot.IsStill || moved.ContainsKey(i)) continue;
                moved[i] = spot.Spaces;
                Place(i, spot.Spaces + way);
            }
        }
    }

    // ---- The text

    public string Write()
    {
        List<string> pieces = [];
        var written = 0;
        for (var i = 0; i < spots.Count; i++)
        {
            var spot = spots[i];
            if (IsWritten(i)) continue;
            pieces.Add(Text.Slice(written, spot.Before - written));
            written = spot.Start;
            if (spot.HasComment)
            {
                var comments = CommentsAt(i);
                comments.Write(spot.Lines, spot.Spaces);
                pieces.Add(comments.Pieces.Join(""));
                continue;
            }
            for (var line = 0; line < spot.Lines; line++) pieces.Add(LineBreak);
            if (spot.Spaces > 0) pieces.Add(Lists.Repeat(" ", spot.Spaces).Join(""));
        }
        if (written == 0) return Text;
        pieces.Add(Text.Slice(written));
        return pieces.Join("");
    }

    // Whether what stands in front of the token is already what is wanted there.
    bool IsWritten(int at)
    {
        var spot = spots[at];
        if (spot.IsPlaced) return false;
        if (spot.HasComment) return spot.IsKept || !CommentsAt(at).IsCrooked(spot.Lines);
        var line = Layout.LineStart(spot.Before, spot.Start);
        return spot.Lines == spot.LinesBefore && spot.Start - line == spot.Spaces && !Layout.HasSpace(spot.Before, line) && !Layout.Has(line, spot.Start, '\t');
    }
}
