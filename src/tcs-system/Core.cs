namespace TinySystem;

// The three questions about values of a type that the library does not know. tcs writes them out for each type that asks.
internal static partial class Keys
{
    public static partial bool Same<T>(T a, T b);
    public static partial int Hash<T>(T a);
    // Below 0 when a comes first: numbers by size, false before true, strings by the numbers of their characters, an enum by its number.
    public static partial int Order<T>(T a, T b);
}

internal static class Merge
{
    // The items in the order of their keys, keys[i] belonging to list[i]. Items with equal keys stay as they stood. Sorts the places of the
    // items, so that an item moves only once.
    public static List<T> Sort<T, K>(List<T> list, List<K> keys, int sign)
    {
        List<int> places = [];
        for (var i = 0; i < list.Count; i++) places.Add(i);
        for (var run = 1; run < list.Count; run *= 2)
        {
            List<int> merged = [];
            for (var from = 0; from < list.Count; from += run * 2) Join(places, keys, sign, from, run, merged);
            places = merged;
        }
        return places.Select(place => list[place]);
    }

    // Two runs that are in order, places[from ..] and places[from + run ..], go to the end of `merged` as one.
    static void Join<K>(List<int> places, List<K> keys, int sign, int from, int run, List<int> merged)
    {
        var left = from;
        var leftEnd = Math.Min(from + run, places.Count);
        var right = leftEnd;
        var rightEnd = Math.Min(from + run * 2, places.Count);
        while (left < leftEnd || right < rightEnd)
        {
            var takeLeft = right == rightEnd
                || left < leftEnd && Keys.Order(keys[places[left]], keys[places[right]]) * sign <= 0;
            merged.Add(places[takeLeft ? left : right]);
            if (takeLeft) left++;
            else right++;
        }
    }
}
