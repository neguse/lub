using Common;
using Layers;

namespace Cli;

// Places as somebody outside of tcs counts them: line and column from 1, and a column is a character.
static class Spots
{
    public static Spot Of(Parsed file, int at)
    {
        var line = Lines.At(file.File.LineStarts, at);
        var start = file.File.LineStarts[line];
        return new Spot(line + 1, file.Text.Slice(start, at - start).Chars().Count + 1);
    }

    // The byte that stands there. null when the file has no such place.
    public static int? ByteAt(Parsed file, Spot spot)
    {
        var starts = file.File.LineStarts;
        if (spot.Line < 1 || spot.Line > starts.Count || spot.Column < 1) return null;
        var end = spot.Line < starts.Count ? starts[spot.Line] : file.Text.ByteCount();
        var at = starts[spot.Line - 1];
        for (var i = 1; i < spot.Column; i++)
        {
            if (at >= end) return null;
            at = file.Text.NextAt(at);
        }
        return at;
    }
}

record struct Spot(int Line, int Column);
