namespace Parse;

// A word of a file, where it stands the first time. Next is the number + 1 of the next word under the same head, 0 behind the last.
record struct Word(string Text, TokenKind Kind, int Start, int End, long Key, int Next);

// Every word of a file once, found by its bytes. So a word that a file has a hundred times is one string, and Words is asked once.
class WordTable
{
    const int KeyBytes = 8;

    public required string Text;
    public required List<byte> Source; // the bytes of Text
    // By the head of its key, the number + 1 of the first word. Always a power of two, and never fewer than the words.
    List<int> heads = Lists.Repeat(0, 64);
    List<Word> words = [];

    // The word that stands between two places. The key is that of NextKey over its bytes.
    public Word Read(int start, int end, long key)
    {
        var next = heads[HeadOf(key)];
        while (next > 0)
        {
            var word = words[next - 1];
            if (word.Key == key && word.End - word.Start == end - start && IsSame(word.Start, start, end - KeyBytes)) return word;
            next = word.Next;
        }
        return Add(start, end, key);
    }

    // The key is the last eight bytes. No byte of a word is 0, so a word that is not longer is known by its key.
    public static long NextKey(long key, int b) => key * 256 + b;

    // All bytes of a key act on the upper ones of the product.
    int HeadOf(long key) => (int)(key * 0x2545F4914F6CDD1DL >>> 44) & (heads.Count - 1);

    // Whether the bytes from `start` up to `end` stand at `other` as well.
    bool IsSame(int other, int start, int end)
    {
        for (var i = start; i < end; i++)
            if (Source[i] != Source[other + i - start]) return false;
        return true;
    }

    Word Add(int start, int end, long key)
    {
        if (words.Count == heads.Count) Grow();
        var text = Text.Slice(start, end - start);
        var head = HeadOf(key);
        var word = new Word(text, Words.KindOf(text), start, end, key, heads[head]);
        words.Add(word);
        heads[head] = words.Count;
        return word;
    }

    void Grow()
    {
        heads = Lists.Repeat(0, heads.Count * 2);
        for (var i = 0; i < words.Count; i++)
        {
            var head = HeadOf(words[i].Key);
            words[i] = words[i] with { Next = heads[head] };
            heads[head] = i + 1;
        }
    }
}
