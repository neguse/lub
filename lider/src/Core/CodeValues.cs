// The values that stand in a line of TinyC# and can be changed with the mouse: numbers, and the colors, vectors, quaternions and angles that are made of nothing but numbers.
// The tokens are enough to find them. Bytes of a line count from 0.
using Lub;
using LiderEditor;

namespace LiderCore;

// A number from its sign to its suffix, and what it is worth. A float has too few digits for the larger ones of an int
record struct CodeNumber(int Start, int End, string Text, double Value);

enum ValueKind { Number, Vector, Quaternion, Angle, Color }

// A value: where it stands from its first byte to its last (`new Vec3(0, 1, 0)`), and in that its numbers (`0, 1, 0`), of which First is the first in the line
record struct CodeValue(ValueKind Kind, int Start, int End, int From, int To, int First);

// The parentheses of `Name(…)` or `new Name(…)`, which begins at Start: where they stand, and its numbers.
// IsPlain tells whether every argument is a number
record struct CodeCall(string Name, bool IsNew, int Start, int Open, int Close, int First, int Count, bool IsPlain);

// A number that the line gives to a field or a variable: to all of it (Part is ""), or to a part like ".X". Value is written as Sys.InspectSet reads it
record struct GivenNumber(string Name, string Part, string Value);

class LineValues
{
    public required string Line;
    public List<CodeNumber> Numbers = [];
    // From the left. The numbers of a `new Color(…)` can be pulled one by one too, but the one of a `Color.Hex(…)` is not in Numbers
    public List<CodeValue> Colors = [];
    List<CodeCall> calls = [];
    // Whether the line names the type, as in `const int`. A cast says nothing of the numbers in it
    bool saysInt = false;
    bool saysFloat = false;

    // before is what the line before left open
    public static LineValues Of(string line, LineState before)
    {
        var values = new LineValues { Line = line };
        List<Token> tokens = [];
        _ = Lexer.Read(line, before, tokens);
        values.Read(tokens);
        return values;
    }

    void Read(List<Token> tokens)
    {
        // The tokens that say something, and where they stand
        List<Token> words = [];
        List<int> starts = [];
        // The calls that are not closed yet
        List<int> open = [];
        var at = 0;
        foreach (var token in tokens)
        {
            var start = at;
            at += token.Text.ByteCount();
            if (token.Kind == TokenKind.Space || token.Kind == TokenKind.Comment)
                continue;
            words.Add(token);
            starts.Add(start);
            var i = words.Count - 1;
            if (token.Kind == TokenKind.Number && NumberAt(words, starts, i) is { } number)
                Numbers.Add(number);
            else if (token.Text == "(")
            {
                calls.Add(CallAt(words, starts, i));
                open.Add(calls.Count - 1);
            }
            else if (token.Text == ")" && open.Count > 0)
            {
                var closed = open[open.Count - 1];
                open.RemoveAt(open.Count - 1);
                Close(closed, start);
                if (ColorIn(calls[closed]) is { } color)
                    Colors.Add(color);
            }
            var isCast = i > 0 && words[i - 1].Text == "(" && Has(at, ")");
            saysInt = saysInt || (token.Text == "int" && !isCast);
            saysFloat = saysFloat || (token.Text == "float" && !isCast);
        }
        Colors = Colors.OrderBy(color => color.Start);
    }

    bool Has(int at, string mark) => at >= 0 && at < Line.ByteCount() && Line.ByteAt(at) == mark.ByteAt(0);

    // The number at words[i], if it is written so that writing it back gives the same text
    CodeNumber? NumberAt(List<Token> words, List<int> starts, int i)
    {
        var start = starts[i];
        var end = start + words[i].Text.ByteCount();
        // `.5f` and `1.5.X` are read as more than one token, but `1..5` is two numbers
        var isPart = (Has(start - 1, ".") && !Has(start - 2, ".")) || (Has(end, ".") && !Has(end + 1, ".")) || (end < Line.ByteCount() && Lexer.IsNameByte(Line.ByteAt(end)));
        if (isPart || NumberText.ValueOf(words[i].Text) is not { } size || NumberText.Like(words[i].Text, size, NumberText.DigitsOf(words[i].Text)) != words[i].Text)
            return null;
        if (Has(start - 1, "-") && i > 0 && words[i - 1].Text == "-" && (i == 1 || IsBeforeValue(words[i - 2])))
            return new CodeNumber(start - 1, end, $"-{words[i].Text}", -size);
        return new CodeNumber(start, end, words[i].Text, size);
    }

    // Whether a - behind the token is a sign
    static bool IsBeforeValue(Token token) => token.Kind switch
    {
        TokenKind.Name => token.Text == "return" || token.Text == "case" || token.Text == "is" || token.Text == "or" || token.Text == "and" || token.Text == "not" || token.Text == "in",
        TokenKind.Mark => token.Text != ")" && token.Text != "]" && token.Text != "}",
        _ => false,
    };

    // The call whose ( is words[i]
    CodeCall CallAt(List<Token> words, List<int> starts, int i)
    {
        var isNamed = i > 0 && words[i - 1].Kind == TokenKind.Name;
        var isNew = isNamed && i > 1 && words[i - 2].Text == "new";
        // Color.Hex( is a call of Color
        var isOfColor = isNamed && i > 2 && words[i - 1].Text == "Hex" && words[i - 2].Text == "." && words[i - 3].Text == "Color";
        var start = starts[isOfColor ? i - 3 : isNew ? i - 2 : isNamed ? i - 1 : i];
        return new CodeCall(isOfColor ? "Color.Hex" : isNamed ? words[i - 1].Text : "", isNew, start, starts[i], Line.ByteCount(), Numbers.Count, 0, false);
    }

    void Close(int nth, int at)
    {
        var call = calls[nth];
        var count = Numbers.Count - call.First;
        calls[nth] = call with { Close = at, Count = count, IsPlain = count > 0 && Between(call.Open + 1, at) == Lists.Repeat(",", count - 1).Join("") };
    }

    // What stands in this part of the line besides numbers and spaces
    string Between(int start, int end)
    {
        var rest = "";
        var at = start;
        foreach (var number in Numbers)
        {
            if (number.Start < at || number.End > end)
                continue;
            rest = $"{rest}{Line.Slice(at, number.Start - at)}";
            at = number.End;
        }
        return $"{rest}{Line.Slice(at, end - at)}".Replace(" ", "");
    }

    CodeValue? ColorIn(CodeCall call)
    {
        if (call.Name == "Color" && call.IsNew && call.IsPlain && (call.Count == 3 || call.Count == 4))
            return ValueIn(ValueKind.Color, call);
        if (call.Name != "Color.Hex")
            return null;
        var first = Line.Slice(call.Open + 1, call.Close - call.Open - 1).SplitBy(",")[0];
        var from = call.Open + 1 + (first.IndexOrNull("0x") ?? 0);
        return NumberText.IsHexColor(first.Trim()) ? new CodeValue(ValueKind.Color, call.Start, call.Close + 1, from, from + first.Trim().ByteCount(), call.First) : null;
    }

    // The value that the call makes of its numbers
    CodeValue ValueIn(ValueKind kind, CodeCall call) => new CodeValue(kind, call.Start, call.Close + 1, Numbers[call.First].Start, Numbers[call.First + call.Count - 1].End, call.First);

    // What pulling at number nth changes: the vector or the quaternion in which it stands, or that number alone
    public CodeValue PartOf(int nth)
    {
        if (CallOf(nth) is { } call && call.IsNew && call.IsPlain)
        {
            if (call.Name == "Vec3" && call.Count == 3)
                return ValueIn(ValueKind.Vector, call);
            if (call.Name == "Quat" && call.Count == 4)
                return ValueIn(ValueKind.Quaternion, call);
        }
        var number = Numbers[nth];
        return new CodeValue(AxisOf(nth) != null ? ValueKind.Angle : ValueKind.Number, number.Start, number.End, number.Start, number.End, nth);
    }

    // The innermost call in which number nth stands
    CodeCall? CallOf(int nth)
    {
        CodeCall? found = null;
        foreach (var call in calls)
            if (call.Open < Numbers[nth].Start && Numbers[nth].Start < call.Close)
                found = call;
        return found;
    }

    // The axis around which number nth turns something, `Rotate(new Vec3(0, 1, 0), 0.5f)`. null if it is no such angle, or the axis is worked out
    public Vec3? AxisOf(int nth)
    {
        if (CallOf(nth) is not { } call || (call.Name != "Rotate" && call.Name != "FromAxisAngle") || Between(Numbers[nth].Start, call.Close) != "")
            return null;
        var arguments = Line.Slice(call.Open + 1, Numbers[nth].Start - call.Open - 1).Trim();
        if (!arguments.EndsWith(","))
            return null;
        var axis = arguments.Slice(0, arguments.ByteCount() - 1).Trim();
        if (axis == "Vec3.Right" || axis == "Vec3.Up" || axis == "Vec3.Forward")
            return axis == "Vec3.Right" ? Vec3.Right : axis == "Vec3.Up" ? Vec3.Up : Vec3.Forward;
        if (calls.FirstOrNull(one => one.Start >= call.Open && one.Name == "Vec3" && one.IsNew && one.IsPlain && one.Count == 3) is not { } vector)
            return null;
        var written = Line.Slice(vector.Start, vector.Close + 1 - vector.Start);
        if (axis != written && axis != $"{written}.Normalize()")
            return null;
        var way = VectorAt(vector.First);
        return way.LengthSq() > 0 ? way : null;
    }

    // The vector of three numbers, of which first is the first in the line
    public Vec3 VectorAt(int first) => new Vec3((float)Numbers[first].Value, (float)Numbers[first + 1].Value, (float)Numbers[first + 2].Value);

    public Quat QuaternionAt(int first)
    {
        var v = VectorAt(first);
        return new Quat(v.X, v.Y, v.Z, (float)Numbers[first + 3].Value);
    }

    // The numbers of the value as they stand there
    public string TextOf(CodeValue value) => Line.Slice(value.From, value.To - value.From);

    public Color ColorOf(CodeValue color)
    {
        var stands = TextOf(color);
        if (NumberText.IsHexColor(stands))
            return NumberText.ColorOf(stands);
        var parts = Numbers.Where(number => number.Start >= color.From && number.End <= color.To).Select(number => (float)number.Value);
        return new Color(parts[0], parts[1], parts[2], parts.Count == 4 ? parts[3] : 1);
    }

    // Whether number nth stays a number without a point
    public bool IsWhole(int nth) => saysInt && !Numbers[nth].Text.Contains(".") && !IsInVector(nth);

    // Whether number nth is a part of something that is made of floats
    bool IsInVector(int nth) => CallOf(nth) is { } call && call.IsNew && (call.Name == "Vec2" || call.Name == "Vec3" || call.Name == "Vec4" || call.Name == "Quat" || call.Name == "Color");

    // The digit behind the point that a pull at number nth changes at first: its last one. If it is written without a point, one that suits its size, and for a 0 the size of the numbers beside it
    public int DigitsOf(int nth)
    {
        var number = Numbers[nth];
        if (IsWhole(nth))
            return 0;
        var isInVector = IsInVector(nth);
        // Hardly anybody counts the parts of a color in tenths
        var least = CallOf(nth) is { } call && call.Name == "Color" ? 2 : 0;
        if (number.Text.Contains("."))
            return Math.Max(least, NumberText.DigitsOf(number.Text));
        var size = Math.Abs(number.Value);
        var most = 0.0;
        var finest = 0;
        for (var i = 0; i < Numbers.Count; i++)
            if (!isInVector || CallOf(i) == CallOf(nth))
            {
                most = Math.Max(most, Math.Abs(Numbers[i].Value));
                finest = Math.Max(finest, NumberText.DigitsOf(Numbers[i].Text));
            }
        if (isInVector)
            return Math.Max(least, size > 0 ? DigitsFor(size) : Math.Max(finest, DigitsFor(most)));
        if (saysFloat)
            return size > 0 ? DigitsFor(size) : 1;
        // Nothing tells whether it may have a point
        return size < 10 ? Math.Min(1, finest) : 0;
    }

    static int DigitsFor(double size) => size >= 20 ? 0 : size >= 2 ? 1 : 2;

    // The name that the line gives to the value: `Name = value`. null if it does not, or something is worked out with it
    string? GivenTo(CodeValue value)
    {
        var before = Line.Slice(0, value.Start).Trim();
        var after = Line.Slice(value.End).Trim();
        if (!before.EndsWith("=") || (after != "" && !after.StartsWith(";") && !after.StartsWith(",") && !after.StartsWith("}") && !after.StartsWith("//")))
            return null;
        var name = before.Slice(0, before.ByteCount() - 1).Trim();
        var start = name.ByteCount();
        while (start > 0 && Lexer.IsNameByte(name.ByteAt(start - 1)))
            start--;
        return start < name.ByteCount() ? name.Slice(start) : null;
    }

    // The numbers that the line gives to names, one by one: `Name = 3`, `Name = new Vec3(0, 1, 0)`, `Name = Color.Hex(0xFF8800)`
    public List<GivenNumber> Gives()
    {
        List<GivenNumber> given = [];
        for (var i = 0; i < Numbers.Count; i++)
        {
            var bare = Numbers[i].Text.Replace("f", "");
            if (CallOf(i) is not { } call)
            {
                if (GivenTo(PartOf(i)) is { } alone)
                    given.Add(new GivenNumber(alone, "", bare));
            }
            else if (IsInVector(i) && call.IsPlain && GivenTo(ValueIn(ValueKind.Vector, call)) is { } name && i - call.First < 4)
                given.Add(new GivenNumber(name, (call.Name == "Color" ? ColorParts : VectorParts)[i - call.First], bare));
        }
        foreach (var color in Colors)
            if (NumberText.IsHexColor(TextOf(color)) && GivenTo(color) is { } name)
            {
                var c = ColorOf(color);
                List<float> parts = [c.R, c.G, c.B];
                for (var i = 0; i < parts.Count; i++)
                    given.Add(new GivenNumber(name, ColorParts[i], $"{parts[i]:F6}"));
            }
        return given;
    }

    // The names, with their part, to which this line gives another number than line was did
    public List<string> ChangedFrom(LineValues was)
    {
        List<string> names = [];
        var before = was.Gives();
        foreach (var number in Gives())
            if (!before.Contains(number))
                names.Add($"{number.Name}{number.Part}");
        return names;
    }

    static readonly List<string> VectorParts = [".X", ".Y", ".Z", ".W"];
    static readonly List<string> ColorParts = [".R", ".G", ".B", ".A"];

    // What number nth of the line (from 1) is called to the user
    public static string NameOf(List<string> lines, int line, int nth)
    {
        var values = Of(lines[line - 1], LineState.Code);
        if (!values.IsInVector(nth) || values.CallOf(nth) is not { } call)
            return NameAt(lines, line, values.Numbers[nth].Start);
        var whole = NameAt(lines, line, call.Start);
        var part = (call.Name == "Color" ? "rgba" : "xyzw").Slice(Math.Min(3, values.ArgumentOf(call, nth)), 1);
        return whole == "" ? part : $"{whole}.{part}";
    }

    // What a color, a vector or a quaternion of the line (from 1) is called as a whole
    public static string NameOfWhole(List<string> lines, int line, CodeValue whole) => NameAt(lines, line, whole.Start);

    // Which argument of the call number nth stands in, from 0
    int ArgumentOf(CodeCall call, int nth)
    {
        var inside = Line.Slice(call.Open + 1, Numbers[nth].Start - call.Open - 1);
        foreach (var one in calls)
            if (one.Start > call.Open && one.Close < Numbers[nth].Start)
                inside = inside.Replace(Line.Slice(one.Open, one.Close - one.Open), "");
        return inside.SplitBy(",").Count - 1;
    }

    // What the value at byte start of the line (from 1) is called: the nearest name to the left that is given something, and the call that takes the value on the way there.
    // What is closed on that way has nothing to do with the value. A line of a chain begins with a point, and goes on with the one above it
    static string NameAt(List<string> lines, int line, int start)
    {
        var call = "";
        var about = "";
        var depth = 0;
        for (var i = line; i > 0; i--)
        {
            var words = WordsOf(i == line ? lines[i - 1].Slice(0, start) : lines[i - 1]);
            if (i == line && NameBefore(words) is { } right)
                return right;
            for (var k = words.Count - 1; k >= 0; k--)
            {
                var text = words[k].Text;
                if (text == ")" || text == "]" || text == "}")
                    depth++;
                else if (depth > 0)
                    depth -= text == "(" || text == "[" || text == "{" ? 1 : 0;
                else if (text == ";")
                    return Together("", call, about);
                else if (text == "(" && call == "" && k > 0 && IsNamed(words[k - 1]))
                {
                    call = words[k - 1].Text;
                    about = k + 1 < words.Count && IsNamed(words[k + 1]) && words[k + 1].Text != "Color" ? words[k + 1].Text : "";
                }
                else if (text == "=" && GivenBy(words, k) is { } name)
                    return Together(name, call, about);
            }
            if (words.Count == 0 || words[0].Text != ".")
                break;
        }
        return Together("", call, about);
    }

    static string Together(string name, string call, string about)
    {
        List<string> parts = [name, call, about == name ? "" : about];
        return parts.Where(part => part != "").Join(" ");
    }

    // The tokens that say something
    static List<Token> WordsOf(string line)
    {
        List<Token> tokens = [];
        _ = Lexer.Read(line, LineState.Code, tokens);
        return tokens.Where(token => token.Kind != TokenKind.Space && token.Kind != TokenKind.Comment);
    }

    static bool IsNamed(Token token) => token.Kind == TokenKind.Name && !CSharpSyntax.IsKeyword(token.Text);

    // The name to which the = at words[k] gives something, `Name =` or `Name +=`. null for one that compares, and for =>
    static string? GivenBy(List<Token> words, int k)
    {
        if (k + 1 < words.Count && (words[k + 1].Text == "=" || words[k + 1].Text == ">"))
            return null;
        var i = k > 0 && "+-*/%&|^".Contains(words[k - 1].Text) ? k - 2 : k - 1;
        return i >= 0 && IsNamed(words[i]) ? words[i].Text : null;
    }

    // The name that gets what comes right behind words, or is compared with it: `Name =`, `Name <=`. null if they end otherwise
    static string? NameBefore(List<Token> words)
    {
        var i = words.Count - 1;
        while (i >= 0 && "=<>!".Contains(words[i].Text))
            i--;
        return i >= 0 && i < words.Count - 1 && IsNamed(words[i]) ? words[i].Text : null;
    }
}
