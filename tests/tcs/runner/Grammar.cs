using System.Text;
using System.Text.RegularExpressions;

namespace TcsTests;

// The rules between ```antlr and ``` in docs/tcs/language.md: whether a rule derives a list of words, and lists of words that it derives. A word is
// a token, or one character of a token.
sealed partial class Grammar
{
    // What a rule is made of.
    abstract record Part;
    sealed record Text(string Is) : Part;
    sealed record Range(char From, char To) : Part;
    sealed record Rule(string Name) : Part;
    sealed record Row(Part[] Parts) : Part;
    sealed record Choice(Part[] Parts) : Part;
    sealed record Repeat(Part Of, int Least, int Most) : Part; // Most is -1 when there is no end
    sealed record AnyBut(Part Of) : Part;

    const int End = int.MinValue;

    // In front of a word that follows the one before it without a space. `>>` is `>` and such a `>`, since two of them can also end two lists of types.
    public const string Joined = "~";
    static readonly Dictionary<string, string[]> Split = new()
    {
        [">>"] = [">", Joined + ">"],
        [">>>"] = [">", Joined + ">", Joined + ">"],
        [">>="] = [">", Joined + ">="],
        [">>>="] = [">", Joined + ">", Joined + ">="],
    };

    // A symbol is a rule from 0 on, or ~ the number of a terminal.
    readonly Dictionary<string, int> rules = [];
    readonly Dictionary<Part, int> terminals = [];
    readonly List<List<int>> productions = []; // of each rule, the items that they begin with
    readonly List<int> next = []; // what stands behind the point of an item, or End
    readonly List<int> heads = []; // the rule of an item
    readonly List<bool> isEmpty = []; // whether a rule can be nothing
    readonly List<HashSet<int>> firsts = []; // the terminals that a rule can begin with
    readonly List<int> heights = []; // of the lowest tree of a rule

    readonly bool isOfLetters; // each character is a word

    // The rules of `text`, and those of `instead` in their place.
    public Grammar(string text, string instead = "", bool isOfLetters = false)
    {
        this.isOfLetters = isOfLetters;
        var parts = new Dictionary<string, Part>();
        foreach (var (name, part) in Reader.Read(text).Concat(Reader.Read(instead))) parts[name] = part;
        foreach (var name in parts.Keys) rules[name] = NewRule();
        foreach (var (name, part) in parts) AddChoices(rules[name], part);
        Settle();
    }

    int NewRule()
    {
        productions.Add([]);
        isEmpty.Add(false);
        firsts.Add([]);
        heights.Add(int.MaxValue);
        return productions.Count - 1;
    }

    void AddChoices(int head, Part part)
    {
        foreach (var one in part is Choice choice ? choice.Parts : [part])
        {
            var symbols = (one is Row row ? row.Parts : [one]).SelectMany(SymbolsOf).ToArray();
            productions[head].Add(next.Count);
            foreach (var symbol in symbols.Append(End))
            {
                next.Add(symbol);
                heads.Add(head);
            }
        }
    }

    IEnumerable<int> SymbolsOf(Part part)
    {
        switch (part)
        {
            case Rule(var name):
                return [rules.TryGetValue(name, out var rule) ? rule : throw new Exception($"no rule {name}")];
            case Text(var text) when isOfLetters:
                return text.Select(letter => ~TerminalOf(new Text(letter.ToString())));
            case Text(var text) when Split.TryGetValue(text, out var words):
                return words.Select(word => ~TerminalOf(new Text(word)));
            case Text or Range or AnyBut:
                return [~TerminalOf(part)];
            case Repeat(var of, var least, var most):
                var once = SymbolsOf(of).ToArray();
                var more = NewRule();
                if (most < 0) AddAll(more, [[], [more, .. once]]);
                else AddAll(more, [[], once]);
                return [.. Enumerable.Repeat(once, least).SelectMany(all => all), .. Enumerable.Repeat(more, most < 0 ? 1 : most - least)];
            default:
                var inside = NewRule();
                AddChoices(inside, part);
                return [inside];
        }
    }

    void AddAll(int head, int[][] all)
    {
        foreach (var symbols in all)
        {
            productions[head].Add(next.Count);
            foreach (var symbol in symbols.Append(End))
            {
                next.Add(symbol);
                heads.Add(head);
            }
        }
    }

    int TerminalOf(Part part)
    {
        if (!terminals.TryGetValue(part, out var number)) terminals[part] = number = terminals.Count;
        return number;
    }

    IEnumerable<int> SymbolsFrom(int item)
    {
        for (var i = item; next[i] != End; i++) yield return next[i];
    }

    // Until nothing changes: which rules can be nothing, what each begins with and how high its lowest tree is.
    void Settle()
    {
        for (var isChanged = true; isChanged;)
        {
            isChanged = false;
            for (var rule = 0; rule < productions.Count; rule++)
            {
                foreach (var item in productions[rule])
                {
                    var height = 0;
                    var isOpen = true;
                    foreach (var symbol in SymbolsFrom(item))
                    {
                        if (symbol >= 0) height = Math.Max(height, heights[symbol]);
                        if (!isOpen) continue;
                        var before = firsts[rule].Count;
                        if (symbol < 0) firsts[rule].Add(~symbol);
                        else firsts[rule].UnionWith(firsts[symbol]);
                        isChanged |= firsts[rule].Count > before;
                        isOpen = symbol >= 0 && isEmpty[symbol];
                    }
                    if (isOpen && !isEmpty[rule]) isChanged = isEmpty[rule] = true;
                    if (height == int.MaxValue || height + 1 >= heights[rule]) continue;
                    heights[rule] = height + 1;
                    isChanged = true;
                }
            }
        }
    }

    // ---- Reading words (Earley)

    // How many of the words can begin what the rule derives, and whether all of them are it.
    public (int Read, bool IsAll) Reads(string rule, IReadOnlyList<string> words)
    {
        var start = rules[rule];
        if (words.Count > 0 && !isEmpty[start] && !terminals.Any(one => firsts[start].Contains(one.Value) && Fits(one.Key, words[0]))) return (0, false);
        // The items of all sets, one set behind the other. `waits` links those of a set that wait for the same rule.
        var items = new List<(int Item, int From, int Waits)>();
        var waiting = new int[(words.Count + 1) * productions.Count];
        Array.Fill(waiting, -1);
        var seen = new int[next.Count * (words.Count + 1)]; // the set, from 1 on, that has the item last
        var fits = new HashSet<int>();
        var behind = new List<(int Item, int From)>();
        foreach (var item in productions[start]) behind.Add((item, 0));
        for (var at = 0; ; at++)
        {
            var first = items.Count;
            foreach (var (item, from) in behind) Add(item, from);
            if (items.Count == first) return (at - 1, false);
            behind.Clear();
            fits.Clear();
            if (at < words.Count) fits.UnionWith(terminals.Where(one => Fits(one.Key, words[at])).Select(one => one.Value));
            for (var i = first; i < items.Count; i++)
            {
                var (item, from, _) = items[i];
                var symbol = next[item];
                if (symbol == End)
                    for (var other = waiting[from * productions.Count + heads[item]]; other >= 0; other = items[other].Waits) Add(items[other].Item + 1, items[other].From);
                else if (symbol < 0)
                {
                    if (fits.Contains(~symbol)) behind.Add((item + 1, from));
                }
                else
                {
                    ref var last = ref waiting[at * productions.Count + symbol];
                    if (last < 0 && firsts[symbol].Overlaps(fits) || last < 0 && isEmpty[symbol])
                        foreach (var one in productions[symbol]) Add(one, at);
                    items[i] = (item, from, last);
                    last = i;
                    if (isEmpty[symbol]) Add(item + 1, from);
                }
            }
            if (at == words.Count) return (at, items.Skip(first).Any(one => one.From == 0 && next[one.Item] == End && heads[one.Item] == start));

            void Add(int item, int from)
            {
                ref var set = ref seen[item * (words.Count + 1) + from];
                if (set == at + 1) return;
                set = at + 1;
                items.Add((item, from, -1));
            }
        }
    }

    static bool Fits(Part part, string word) => part switch
    {
        Text(var text) => text == word || word.StartsWith(Joined) && word[1..] == text,
        Range(var from, var to) => word.Length == 1 && word[0] >= from && word[0] <= to,
        AnyBut(var of) => !(of is Choice choice ? choice.Parts : [of]).Any(one => Fits(one, word)),
        _ => false,
    };

    // ---- Writing words

    // Words that the rule derives. `room`: how high the tree can get where the rule does not need more.
    public List<string> Write(string rule, Random random, int room)
    {
        var words = new List<string>();
        Write(rules[rule], room);
        return words;

        void Write(int head, int room)
        {
            var low = productions[head].Where(item => HeightOf(item) <= Math.Max(room, heights[head])).ToArray();
            foreach (var symbol in SymbolsFrom(low[random.Next(low.Length)]))
            {
                if (symbol >= 0) Write(symbol, room - 1);
                else words.Add(Word(terminals.First(one => one.Value == ~symbol).Key));
            }
        }

        string Word(Part part) => part switch
        {
            Text(var text) => text,
            Range(var from, var to) => ((char)random.Next(from, to + 1)).ToString(),
            _ => Enumerable.Range(0, int.MaxValue).Select(_ => ((char)random.Next(' ', 127)).ToString()).First(one => Fits(part, one)),
        };
    }

    int HeightOf(int item) => 1 + SymbolsFrom(item).Select(symbol => symbol < 0 ? 0 : heights[symbol]).DefaultIfEmpty(0).Max();

    // ---- The notation

    sealed partial class Reader(string[] words)
    {
        int at = 0;

        public static IEnumerable<(string Name, Part Part)> Read(string text)
        {
            var reader = new Reader([.. Words.Matches(text).Select(match => match.Value)]);
            while (reader.at < reader.words.Length)
            {
                var name = reader.words[reader.at++];
                reader.Expect(":");
                yield return (name, reader.ReadChoice());
                reader.Expect(";");
            }
        }

        readonly string[] words = words;

        bool Take(string word)
        {
            if (at >= words.Length || words[at] != word) return false;
            at++;
            return true;
        }

        void Expect(string word)
        {
            if (!Take(word)) throw new Exception($"expected {word} behind {string.Join(" ", words.Take(at).TakeLast(8))}");
        }

        Part ReadChoice()
        {
            var parts = new List<Part> { ReadRow() };
            while (Take("|")) parts.Add(ReadRow());
            return parts.Count == 1 ? parts[0] : new Choice([.. parts]);
        }

        Part ReadRow()
        {
            var parts = new List<Part>();
            while (at < words.Length && words[at] is not ("|" or ")" or ";")) parts.Add(ReadPart());
            return parts.Count == 1 ? parts[0] : new Row([.. parts]);
        }

        Part ReadPart()
        {
            var part = ReadOne();
            if (Take("?")) return new Repeat(part, 0, 1);
            if (Take("*")) return new Repeat(part, 0, -1);
            if (Take("+")) return new Repeat(part, 1, -1);
            if (at < words.Length && words[at][0] == '{')
            {
                var count = int.Parse(words[at++][1..^1]);
                return new Repeat(part, count, count);
            }
            return part;
        }

        Part ReadOne()
        {
            if (Take("~")) return new AnyBut(ReadOne());
            if (Take("("))
            {
                var inside = ReadChoice();
                Expect(")");
                return inside;
            }
            var word = words[at++];
            if (word[0] != '\'') return new Rule(word);
            if (!Take("..")) return new Text(Meant(word));
            return new Range(Meant(word)[0], Meant(words[at++])[0]);
        }

        static string Meant(string word) => word[1..^1].Replace("\\r", "\r").Replace("\\n", "\n").Replace("\\t", "\t").Replace("\\'", "'").Replace("\\\\", "\\");

        [GeneratedRegex(@"'(?:\\.|[^'\\])+'|\w+|\{\d+\}|\.\.|[:;|()?*+~]")] private static partial Regex Words { get; }
    }
}
