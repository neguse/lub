// What the library uses and a game does not see. A game may have a Keys or a Link of its own without being in the way.
namespace TinyInside;

using TinySystem;

// The three questions about values of a type that the library does not know.
// tcs writes them out for each type that asks.
internal static partial class Keys
{
    public static partial bool Same<T>(T a, T b);
    // The low bits depend on every part of the value.
    public static partial int Hash<T>(T a);
    // -1 when a comes first, 1 when b does, 0 when neither: numbers by size, false before true, strings by the numbers of their characters, an
    // enum by its number.
    public static partial int Order<T>(T a, T b);
}

// Sorting by keys. Items with equal keys stay as they stood.
internal static class Merge
{
    // Sorts the places of the items, so that an item moves only once.
    public static List<T> Sort<T, K>(List<T> list, Func<T, K> key, int sign)
    {
        // Those that the keys are of: `key` may put others into the list.
        List<T> items = [.. list];
        List<K> keys = [];
        foreach (var item in items)
        {
            keys.Add(key(item));
            if (list.Count != items.Count) throw new Exception("the list grew or shrank while foreach walks it");
        }
        var places = Lists.Repeat(0, items.Count);
        for (var i = 0; i < items.Count; i++) places[i] = i;
        var into = Lists.Repeat(0, items.Count);
        for (var run = 1; run < items.Count; run *= 2)
        {
            for (var from = 0; from < items.Count; from += run * 2) Join(places, into, keys, sign, from, run);
            var was = places;
            places = into;
            into = was;
        }
        Arrange(items, places);
        return items;
    }

    // Puts items[places[i]] at i, for each i, along the circles that the places make. All places are used up.
    static void Arrange<T>(List<T> items, List<int> places)
    {
        for (var i = 0; i < places.Count; i++)
        {
            if (places[i] == i) continue;
            var first = items[i];
            var at = i;
            while (places[at] != i)
            {
                var from = places[at];
                items[at] = items[from];
                places[at] = at;
                at = from;
            }
            items[at] = first;
            places[at] = at;
        }
    }

    // Two runs that are in order, places[from ..] and places[from + run ..], become one at the same place of `into`.
    static void Join<K>(List<int> places, List<int> into, List<K> keys, int sign, int from, int run)
    {
        var left = from;
        var leftEnd = Math.Min(from + run, places.Count);
        var right = leftEnd;
        var rightEnd = Math.Min(from + run * 2, places.Count);
        var to = from;
        // What is in order already, as it often is from one frame to the next, needs one comparison.
        if (right < rightEnd && Keys.Order(keys[places[right - 1]], keys[places[right]]) * sign > 0)
        {
            var leftKey = keys[places[left]];
            var rightKey = keys[places[right]];
            while (true)
            {
                if (Keys.Order(leftKey, rightKey) * sign <= 0)
                {
                    into[to] = places[left];
                    to++;
                    left++;
                    if (left == leftEnd) break;
                    leftKey = keys[places[left]];
                }
                else
                {
                    into[to] = places[right];
                    to++;
                    right++;
                    if (right == rightEnd) break;
                    rightKey = keys[places[right]];
                }
            }
        }
        while (left < leftEnd)
        {
            into[to] = places[left];
            left++;
            to++;
        }
        while (right < rightEnd)
        {
            into[to] = places[right];
            right++;
            to++;
        }
    }

    // The item with the first key in the order, of a list that has one. Of equal ones the one that stands first.
    public static T First<T, K>(List<T> list, Func<T, K> key, int sign)
    {
        var count = list.Count;
        var best = list[0];
        var bestKey = key(best);
        var at = 1;
        // The steps of a foreach, which has no place for a first item of its own.
        while (true)
        {
            if (list.Count != count) throw new Exception("the list grew or shrank while foreach walks it");
            if (at == count) return best;
            var item = list[at];
            var itemKey = key(item);
            if (Keys.Order(itemKey, bestKey) * sign < 0)
            {
                best = item;
                bestKey = itemKey;
            }
            at++;
        }
    }
}

// Where an entry of a Dictionary stands in the search: the hash of its key, and the number + 1 of the next entry under the same head.
// 0 ends the chain, and -1 marks an entry that was removed and is in no chain.
internal record struct Link(int Hash, int Next);

// A class that keeps its keys by their hash. A hot reload calls it once everything has been moved into the new types, when the hash of a key can
// be another one now. The result says how many keys had to go, because another one has become the same.
internal interface IRehash
{
    int Rehash();
}
