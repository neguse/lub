using Parse;

namespace Formatting;

// A token, what the rules say about it, and the white space in front of it.
class Spot
{
    public required TokenKind Kind;
    public required int Start; // bytes
    public required int End;
    public required int Before; // where what stands in front of it ends
    public required bool HasComment; // between the two
    public int LineEnd = 0; // the first byte of the next line, or of the next token when that stands on the same line
    // A space stands between two tokens, unless one of them is close to the other.
    public required bool IsCloseBefore;
    public required bool IsCloseBehind;
    // So many line breaks stand there at least, and the token behind them stands where its block begins. null: the rules leave the lines as they are.
    public required int? BreaksBefore;
    public required int? BreaksBehind;
    public bool StaysOnLine = false; // it is moved only onto a line of its own
    public bool IsInText = false; // it stands in a value of a $"...", where no line can end
    public bool IsTied = false; // it stands on the line of the token in front of it
    public bool HasAnchor = false;
    // The white space as it was, and as it becomes. Spaces are those behind the last line break.
    public int LinesBefore = 0;
    public int SpacesBefore = 0;
    public int Lines = 0;
    public int Spaces = 0;
    // The number of the line, counting only the breaks between tokens.
    public int Line = 0;
    public bool IsBehindLineEnd = false; // the lines of a comment do not count
    // How many more stretches begin than end here: those in which no line break is added, those whose spaces stay, and those that do not even move along.
    public int KeepsLine = 0;
    public int KeepsSpaces = 0;
    public int KeepsPlace = 0;
    public bool IsStill = false; // it does not move along
    public bool IsKept = false; // the spaces in front of it stay
    public bool IsPlaced = false; // what stands in front of it is written anew
}

// Lines that stand Levels further right than those around them. With a Base, further right than the line on which that token stands.
class Region
{
    public required int Start; // bytes
    public int End = 0;
    public required int Levels;
    public required int? Base;
    public bool IsAtBase = false; // further right than Base itself, wherever on its line it stands
    public int? If = null; // one level more when the line begins with this token
    public required int First; // tokens, for what moves along with the Base
    public int Last = 0;
    public Region? Around = null;
}

// Lines that move along with the one on which First stands, where no rule says where they stand.
class Anchor
{
    public required int First; // tokens
    public int Last = 0;
    public Anchor? Around = null;
}

// Goes over the tokens of a file, in step with its tree, and writes down what the rules say. Each form of the grammar that a rule speaks of begins and
// ends something here: a Region, an Anchor, or a stretch that stays on its line.
class Sheet
{
    public List<Spot> Spots = [];
    public List<Region> Regions = [];
    public List<Anchor> Anchors = [];
    public int? Condition = null; // the token of the `if` or the `while` in whose ( ) the walk is
    int at = 0;

    public int Position() => at;
    public Spot Now() => Spots[at];
    public Spot Last() => Spots[at - 1];
    public bool Is(TokenKind kind) => Spots[at].Kind == kind;

    // Over a word or a literal.
    public Spot Step()
    {
        at++;
        return Spots[at - 1];
    }

    // Over a sign. The tree has said that it stands here.
    public Spot Take(TokenKind kind)
    {
        if (!Is(kind)) throw new Exception($"the walk of the formatter does not fit the token at byte {Now().Start}");
        return Step();
    }

    // Over a sign to which the token in front of it is close, though it is not in the table (Signs).
    public void TakeClose(TokenKind kind)
    {
        Take(kind).IsCloseBefore = true;
    }

    // ---- What begins and ends at the token that stands here

    // From here on lines stand one level further right.
    public Region Indent() => Add(new Region { Start = Last().End, Levels = 1, Base = null, First = at });

    // From here on lines stand where the line begins on which token number `from` stands.
    public Region Align(int from) => Add(new Region { Start = Last().End, Levels = 0, Base = from, First = at });

    public Region Add(Region region)
    {
        Regions.Add(region);
        return region;
    }

    public void End(Region region)
    {
        region.End = Now().Start;
        region.Last = at - 1;
    }

    // Lines from token number `first` on move along with the one that it stands on.
    public Anchor? Hold(int first)
    {
        if (Spots[first].HasAnchor) return null;
        Spots[first].HasAnchor = true;
        var anchor = new Anchor { First = first };
        Anchors.Add(anchor);
        return anchor;
    }

    public void Release(Anchor? anchor)
    {
        if (anchor is { } held) held.Last = at - 1;
    }

    // No line break comes between the tokens from number `first` to the last one, if there is none.
    public void KeepLine(int first)
    {
        KeepLineTo(first, at - 1);
    }

    public void KeepLineTo(int first, int last)
    {
        if (!AreOnOneLine(first, last)) return;
        Spots[first].KeepsLine++;
        Spots[last].KeepsLine--;
    }

    // The tokens from number `first` on, but the first one, stand in a $"...".
    public void KeepText(int first)
    {
        for (var i = first + 1; i < at; i++) Spots[i].IsInText = true;
    }

    // No line break comes between them at all. On more than one line, the spaces stay as well, and only the first and the last token move along with others.
    public void KeepAll(int first)
    {
        var last = at - 1;
        Spots[first].KeepsLine++;
        Spots[last].KeepsLine--;
        if (AreOnOneLine(first, last)) return;
        Spots[first].KeepsSpaces++;
        Spots[last].KeepsSpaces--;
        if (last - first < 3) return;
        Spots[first + 1].KeepsPlace++;
        Spots[last - 1].KeepsPlace--;
    }

    public bool AreOnOneLine(int first, int last) => Spots[first].Line == Spots[last].Line;
}
