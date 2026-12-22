// Matches the lines of two versions with the Myers diff.
// Strips identical leading and trailing lines first and compares only the remaining middle (diffs while typing are small, so this is usually enough).
// If the middle differs by more than MaxEdits, all middle lines are treated as unmatched.

namespace LiderCore;

static class LineDiff
{
    public const int MaxEdits = 400;

    // How many lines both have in common from the start, and how many of the others from the end
    public static (int Head, int Tail) CommonEnds(List<string> before, List<string> after)
    {
        var most = Math.Min(before.Count, after.Count);
        var head = 0;
        while (head < most && before[head] == after[head])
            head++;
        var tail = 0;
        while (tail < most - head && before[before.Count - 1 - tail] == after[after.Count - 1 - tail])
            tail++;
        return (head, tail);
    }

    // For each line of after, the index of the same line in before (-1 if it matches none)
    public static List<int> Match(List<string> before, List<string> after)
    {
        var n = before.Count;
        var m = after.Count;
        var map = Lists.Repeat(-1, m);
        var (head, tail) = CommonEnds(before, after);
        for (var i = 0; i < head; i++)
            map[i] = i;
        for (var i = 1; i <= tail; i++)
            map[m - i] = n - i;
        var a = n - head - tail;
        var b = m - head - tail;
        if (a == 0 || b == 0)
            return map;

        // v[k + off]: the furthest x on diagonal k (x - y). trace[d] is the part of v for k in -d..d before the d-th edit
        var max = a + b;
        var off = max + 1;
        var v = Lists.Repeat(0, 2 * max + 3);
        List<List<int>> trace = [];
        var edits = -1;
        for (var d = 0; d <= max && d <= MaxEdits; d++)
        {
            var snap = Lists.Repeat(0, 2 * d + 1);
            for (var k = -d; k <= d; k++)
                snap[k + d] = v[k + off];
            trace.Add(snap);
            for (var k = -d; k <= d; k += 2)
            {
                var x = k == -d || (k != d && v[k - 1 + off] < v[k + 1 + off]) ? v[k + 1 + off] : v[k - 1 + off] + 1;
                var y = x - k;
                while (x < a && y < b && before[head + x] == after[head + y])
                {
                    x++;
                    y++;
                }
                v[k + off] = x;
                if (x >= a && y >= b)
                {
                    edits = d;
                    break;
                }
            }
            if (edits >= 0)
                break;
        }
        if (edits < 0)
            return map;

        // Walking back from the end to the point before each edit, matches the lines on the diagonals passed
        var cx = a;
        var cy = b;
        for (var d = edits; d > 0; d--)
        {
            var snap = trace[d];
            var k = cx - cy;
            var prevK = k == -d || (k != d && snap[k - 1 + d] < snap[k + 1 + d]) ? k + 1 : k - 1;
            var px = snap[prevK + d];
            var py = px - prevK;
            while (cx > px && cy > py)
            {
                cx--;
                cy--;
                map[head + cy] = head + cx;
            }
            cx = px;
            cy = py;
        }
        while (cx > 0 && cy > 0)
        {
            cx--;
            cy--;
            map[head + cy] = head + cx;
        }
        return map;
    }
}
