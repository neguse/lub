using System;
using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// One input file. Positions are kept as UTF-8 byte offsets and converted to line and column only when reported in diagnostics.
public sealed class SourceFile
{
    public int Id;
    public string Path;
    public string Text;
    public Utf8Bytes Bytes;
    // A file read for declarations only (--ref). No IL is emitted
    public bool IsRef;
    // A library shipped with tcs (TinySystem/Linq.cs). Included in the output only when used
    public bool IsLibrary;
    // A file that contains #nullable enable
    public bool NullableEnabled;
    // Identifiers that appear in the file (used to pick non-colliding names when renaming locals)
    public HashSet<string> Identifiers = new HashSet<string>();
    private List<int>? _lineStarts;

    public SourceFile(int id, string path, string text, bool isRef)
    {
        Id = id;
        Path = path;
        Text = text;
        Bytes = new Utf8Bytes(text);
        IsRef = isRef;
    }

    // The byte count of the C# newline (CR, LF, CRLF, U+0085, U+2028, U+2029) starting at p, or 0 when there is none
    public static int NewLineLength(Utf8Bytes b, int p, int end)
    {
        if (p >= end) return 0;
        int c = b[p];
        if (c == '\n') return 1;
        if (c == '\r') return p + 1 < end && b[p + 1] == '\n' ? 2 : 1;
        if (c == 0xC2 && p + 1 < end && b[p + 1] == 0x85) return 2;
        if (c == 0xE2 && p + 2 < end && b[p + 1] == 0x80 && (b[p + 2] == 0xA8 || b[p + 2] == 0xA9)) return 3;
        return 0;
    }

    // The positions of line starts. Lines are split at any C# newline, as in the lexer
    private List<int> LineStarts()
    {
        if (_lineStarts != null) return _lineStarts;
        var starts = new List<int>();
        starts.Add(0);
        int n = Bytes.Length;
        int i = 0;
        while (i < n)
        {
            int nl = NewLineLength(Bytes, i, n);
            if (nl == 0)
            {
                i++;
                continue;
            }
            i += nl;
            starts.Add(i);
        }
        _lineStarts = starts;
        return starts;
    }

    // 1-based line
    public int LineOf(int pos)
    {
        var starts = LineStarts();
        int lo = 0;
        int hi = starts.Count - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (starts[mid] <= pos) lo = mid;
            else hi = mid - 1;
        }
        return lo + 1;
    }

    // 1-based column (counted in UTF-8 bytes)
    public int ColumnOf(int pos)
    {
        var starts = LineStarts();
        return pos - starts[LineOf(pos) - 1] + 1;
    }

    public string Slice(int start, int end) => Bytes.Slice(start, end - start).ToString();
}

/// <summary>program の出力: tcs VM の module と C。</summary>
[Flags]
public enum Outputs
{
    Vm = 1,
    C = 2,
    Both = 3,
}

/// <summary>受理する言語が形を断る理由: C# の意味 (実装していない、.NET と動きが違う、C# が断る)、runtime の性質 (IL、VM、C の出力、tcs-runtime が持たない)、自己 compile。</summary>
public enum Reason
{
    Semantic,
    Runtime,
    SelfHost,
}

/// <summary>表の断る行が、断った形について言うこと: 診断の code と message、理由、その形を持てない出力。
/// Undeclared は、断った形が宣言するもの (型、member、基底、operator、params の展開形、pattern の変数、定数の値) を symbol table に置かずに先へ進むこと。</summary>
public sealed record Refusal(string Code, string Message, Reason Reason, Outputs Blocks, bool Undeclared)
{
    /// <summary>受理する言語に無い構文 (TCS1001)。</summary>
    public static Refusal Syntax(string what, Reason reason, Outputs blocks = Outputs.Both) => new Refusal("TCS1001", "unsupported syntax: " + what, reason, blocks, false);

    /// <summary>受理する言語に無い構文 (TCS1001) のうち、宣言するものを symbol table に置かない形。</summary>
    public static Refusal Declaration(string what, Reason reason) => new Refusal("TCS1001", "unsupported syntax: " + what, reason, Outputs.Both, true);

    /// <summary>runtime に無い library の型と member (TCS1002)。</summary>
    public static Refusal Api(string what, Reason reason) => new Refusal("TCS1002", "unsupported API: " + what, reason, Outputs.Both, false);
}

public sealed class Diagnostic
{
    public string Code;
    public string Message;
    public SourceFile? File;
    public int Pos;
    public bool IsError;
    // The row of the subset's table that refused a form C# has (null: C#'s verdict on the program, or a diagnostic of the output)
    public Refusal? Row;

    public Diagnostic(string code, string message, SourceFile? file, int pos, bool isError)
    {
        Code = code;
        Message = message;
        File = file;
        Pos = pos;
        IsError = isError;
    }

    // A diagnostic that is only text: no code, no position (a failed export, an internal error, an entry class error)
    public static Diagnostic Plain(string message)
    {
        return new Diagnostic("", message, null, 0, true);
    }

    // The error a refusal gives at a position
    public static Diagnostic Of(Refusal r, SourceFile? file, int pos)
    {
        var d = new Diagnostic(r.Code, r.Message, file, pos, true);
        d.Row = r;
        return d;
    }

    // A refusal leaves the program C#: its bodies can still be lowered
    public bool IsRefusal => Row != null;

    // The outputs the error stops. Only a refusal of a form that one output can have stops fewer than both
    public Outputs Blocks => Row == null ? Outputs.Both : Row.Blocks;

    // Whether the diagnostic stops the output: an error that blocks it
    public bool Stops(Outputs output) => IsError && (Blocks & output) != 0;

    public string Path => File == null ? "" : File.Path;
    public int Line => File == null ? 0 : File.LineOf(Pos);
    public int Column => File == null ? 0 : File.ColumnOf(Pos);

    public override string ToString()
    {
        if (Code == "" && File == null) return Message;
        string where = "";
        if (File != null) where = File.Path + "(" + File.LineOf(Pos) + "," + File.ColumnOf(Pos) + "): ";
        string sev = IsError ? "error" : "warning";
        return where + sev + " " + Code + ": " + Message;
    }
}

public sealed class Diagnostics
{
    public List<Diagnostic> Items = new List<Diagnostic>();
    public int ErrorCount;

    public void Error(string code, string message, SourceFile? file, int pos)
    {
        Items.Add(new Diagnostic(code, message, file, pos, true));
        ErrorCount++;
    }

    public void Refuse(Refusal r, SourceFile? file, int pos)
    {
        Add(Diagnostic.Of(r, file, pos));
    }

    public void Add(Diagnostic d)
    {
        Items.Add(d);
        if (d.IsError) ErrorCount++;
    }

    /// <summary>どの出力も止める error があるか。</summary>
    public bool StopsEveryOutput()
    {
        foreach (var d in Items)
        {
            if (d.Stops(Outputs.Vm) && d.Stops(Outputs.C)) return true;
        }
        return false;
    }

    /// <summary>mark 番目から後に、C# の error (subset が断ったのではない error) があるか。</summary>
    public bool CSharpErrorSince(int mark)
    {
        for (int i = mark; i < Items.Count; i++)
        {
            if (Items[i].IsError && !Items[i].IsRefusal) return true;
        }
        return false;
    }

    // Discard the diagnostics from a trial binding
    public void Truncate(int count)
    {
        while (Items.Count > count)
        {
            if (Items[Items.Count - 1].IsError) ErrorCount--;
            Items.RemoveAt(Items.Count - 1);
        }
    }

    public void Warning(string code, string message, SourceFile? file, int pos)
    {
        Items.Add(new Diagnostic(code, message, file, pos, false));
    }

    /// <summary>報告する診断: (file の番号、位置、code、message) の順に並べ、まったく同じものは 1 つにする。
    /// 並びは program だけで決まり、どの層がどの順に出したかに依らない。file の無い診断は file のある診断の後に置く。</summary>
    public List<Diagnostic> Sorted()
    {
        var sorted = new List<Diagnostic>();
        foreach (var d in Items) sorted.Add(d);
        MergeSort(sorted, new List<Diagnostic>(), 0, sorted.Count);
        var kept = new List<Diagnostic>();
        foreach (var d in sorted)
        {
            if (kept.Count == 0 || !Same(kept[kept.Count - 1], d)) kept.Add(d);
        }
        return kept;
    }

    private static void MergeSort(List<Diagnostic> items, List<Diagnostic> scratch, int lo, int hi)
    {
        if (hi - lo < 2) return;
        int mid = (lo + hi) / 2;
        MergeSort(items, scratch, lo, mid);
        MergeSort(items, scratch, mid, hi);
        scratch.Clear();
        int i = lo;
        int j = mid;
        while (i < mid || j < hi)
        {
            if (j >= hi || i < mid && !Before(items[j], items[i])) scratch.Add(items[i++]);
            else scratch.Add(items[j++]);
        }
        for (int k = 0; k < scratch.Count; k++) items[lo + k] = scratch[k];
    }

    // A diagnostic without a file comes after every file
    private static int FileIndex(Diagnostic d) => d.File == null ? int.MaxValue : d.File.Id;

    private static bool Before(Diagnostic a, Diagnostic b)
    {
        if (FileIndex(a) != FileIndex(b)) return FileIndex(a) < FileIndex(b);
        if (a.Pos != b.Pos) return a.Pos < b.Pos;
        if (a.Code != b.Code) return string.CompareOrdinal(a.Code, b.Code) < 0;
        return string.CompareOrdinal(a.Message, b.Message) < 0;
    }

    private static bool Same(Diagnostic a, Diagnostic b) => a.File == b.File && a.Pos == b.Pos && a.Code == b.Code && a.Message == b.Message && a.IsError == b.IsError;
}
