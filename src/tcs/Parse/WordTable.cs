namespace Parse;

// A word of a file, where it stands the first time. Next is the number + 1 of the next word under the same head, 0 behind the last.
record struct Word(string Text, TokenKind Kind, int Start, int End, int Hash, int Next);

// Every word of a file once, found by its bytes. So a word that a file has a hundred times is one string, and Words is asked once.
class WordTable
{
    public required string Text;
    public required List<byte> Source; // the bytes of Text
    // By the low bits of the hash, the number + 1 of the first word. Always a power of two, and never fewer than the words.
    List<int> heads = Lists.Repeat(0, 64);
    List<Word> words = [];

    // The word that stands between two places. The hash is that of NextHash over its bytes.
    public Word Read(int start, int end, int hash)
    {
        var next = heads[hash & (heads.Count - 1)];
        while (next > 0)
        {
            var word = words[next - 1];
            if (word.Hash == hash && IsSame(word, start, end)) return word;
            next = word.Next;
        }
        return Add(start, end, hash);
    }

    public static int NextHash(int hash, int b) => hash * 31 + b;

    bool IsSame(Word word, int start, int end)
    {
        if (word.End - word.Start != end - start) return false;
        var source = Source;
        var other = word.Start;
        for (var i = start; i < end; i++)
        {
            if (source[i] != source[other]) return false;
            other++;
        }
        return true;
    }

    Word Add(int start, int end, int hash)
    {
        if (words.Count == heads.Count) Grow();
        var text = Text.Slice(start, end - start);
        var head = hash & (heads.Count - 1);
        var word = new Word(text, Words.KindOf(text), start, end, hash, heads[head]);
        words.Add(word);
        heads[head] = words.Count;
        return word;
    }

    void Grow()
    {
        heads = Lists.Repeat(0, heads.Count * 2);
        for (var i = 0; i < words.Count; i++)
        {
            var head = words[i].Hash & (heads.Count - 1);
            words[i] = words[i] with { Next = heads[head] };
            heads[head] = i + 1;
        }
    }
}
