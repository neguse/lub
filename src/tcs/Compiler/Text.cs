using System;
using System.Collections.Generic;
using TinySystem.Text;

namespace Tcs;

// What a file is to a compile: the user's source, a --ref file read for its declarations only, or a library shipped with tcs (declared by every compile, output only when used)
public enum SourceRole
{
    User,
    Reference,
    Library,
}

// The starts of the lines of a file, split at any C# newline (CR, LF, CRLF, U+0085, U+2028, U+2029), as the lexer splits them.
// Line and column are computed only when a position is shown
public sealed class LineTable
{
    private readonly List<int> _starts = new List<int>();

    public LineTable(Utf8Bytes b)
    {
        _starts.Add(0);
        int n = b.Length;
        int i = 0;
        while (i < n)
        {
            int nl = SourceFile.NewLineLength(b, i, n);
            if (nl == 0)
            {
                i++;
                continue;
            }
            i += nl;
            _starts.Add(i);
        }
    }

    // 1-based line
    public int LineOf(int pos)
    {
        int lo = 0;
        int hi = _starts.Count - 1;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            if (_starts[mid] <= pos) lo = mid;
            else hi = mid - 1;
        }
        return lo + 1;
    }

    // 1-based column (counted in UTF-8 bytes)
    public int ColumnOf(int pos) => pos - _starts[LineOf(pos) - 1] + 1;
}

// One input file, as the host gave it. Positions are UTF-8 byte offsets, converted to line and column only when reported in diagnostics.
// Nothing writes it after it is made: what a compile decides about the file (its place among the files) is the compile's
public sealed class SourceFile
{
    public readonly string Path;
    public readonly string Text;
    public readonly Utf8Bytes Bytes;
    public readonly SourceRole Role;
    public readonly LineTable Lines;

    public SourceFile(string path, string text, SourceRole role)
    {
        Path = path;
        Text = text;
        Bytes = new Utf8Bytes(text);
        Role = role;
        Lines = new LineTable(Bytes);
    }

    // A file read for declarations only (--ref). No IL is emitted
    public bool IsRef => Role == SourceRole.Reference;

    // A library shipped with tcs (TinySystem/Linq.cs). Every compile declares it; its bodies are bound and output only when the program uses it (Compilation.UsedLibraries)
    public bool IsLibrary => Role == SourceRole.Library;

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

    // 1-based line
    public int LineOf(int pos) => Lines.LineOf(pos);

    // 1-based column (counted in UTF-8 bytes)
    public int ColumnOf(int pos) => Lines.ColumnOf(pos);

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

/// <summary>表の断る行が、断った形について言うこと: 診断の code と message、理由、その形を持てない出力。</summary>
public sealed record Refusal(string Code, string Message, Reason Reason, Outputs Blocks)
{
    /// <summary>受理する言語に無い構文 (TCS1001)。</summary>
    public static Refusal Syntax(string what, Reason reason, Outputs blocks = Outputs.Both) => new Refusal("TCS1001", "unsupported syntax: " + what, reason, blocks);

    /// <summary>runtime に無い library の型と member (TCS1002)。</summary>
    public static Refusal Api(string what, Reason reason) => new Refusal("TCS1002", "unsupported API: " + what, reason, Outputs.Both);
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

// What a position kept from one compile to the next is relative to: a point of the parse that the compile that shows the position finds again in its own parse.
// A layer the session keeps (Declare and the constants pass, the bind of a site) holds a position as an Anchor and a byte offset from it, never as an offset in a file,
// so an edit that moves the code leaves what the layer gave as it was; the layers after them, which run each compile, report at the anchors of what they read.
// File indexes the files of the compile, as a declaration position (DeclRef) does: a kept value is used only by a compile with the same files in the same order.
public enum AnchorKind
{
    // Where nothing is written (a diagnostic about the program)
    None,
    // Token Index of file File counted among its signature tokens, the tokens outside every body (SignatureTokens). Declare and the constants pass read
    // signature tokens only, and what they give is kept while the signature text of every file is the same
    Signature,
    // Where the declaration position (File, Index, Part) is reported (DeclPlaces.Pos of the DeclRef)
    Declared,
    // The first token of the declaration Decls[Index] of file File: the site a member is bound in. The bind keeps what it gives while the text of the declaration is the same
    Site,
    // The first top-level statement of file File. The bind of the top-level statements keeps what it gives while their text is the same
    Statements,
}

public readonly record struct Anchor(AnchorKind Kind, int File, int Index, int Part);

// A diagnostic as a layer the session keeps reports it: Offset bytes from At, an anchor the compile that shows it finds in its own parse (Compilation.Shown)
public sealed class Remark
{
    public readonly string Code;
    public readonly string Message;
    public readonly bool IsError;
    // The row of the subset's table that refused a form C# has (null: C#'s verdict on the program)
    public readonly Refusal? Row;
    public readonly Anchor At;
    public readonly int Offset;

    public Remark(string code, string message, bool isError, Refusal? row, Anchor at, int offset)
    {
        Code = code;
        Message = message;
        IsError = isError;
        Row = row;
        At = at;
        Offset = offset;
    }

    public bool IsRefusal => Row != null;

    public Outputs Blocks => Row == null ? Outputs.Both : Row.Blocks;

    public bool Stops(Outputs output) => IsError && (Blocks & output) != 0;

    public override string ToString() => At.Kind + " " + At.File + ":" + At.Index + "." + At.Part + "+" + Offset + ": " + (IsError ? "error" : "warning") + " " + Code + ": " + Message;
}

// The remarks of a layer the session keeps, in the order they were made
public sealed class Remarks
{
    public List<Remark> Items = new List<Remark>();

    public void Add(Remark r) => Items.Add(r);

    /// <summary>mark 番目から後に、C# の error (subset が断ったのではない error) があるか。</summary>
    public bool CSharpErrorSince(int mark)
    {
        for (int i = mark; i < Items.Count; i++)
        {
            if (Items[i].IsError && !Items[i].IsRefusal) return true;
        }
        return false;
    }

    // Discard the remarks from a trial binding
    public void Truncate(int count)
    {
        while (Items.Count > count) Items.RemoveAt(Items.Count - 1);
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

    /// <summary>報告する診断: (file の番号、位置、code、message) の順に並べ、まったく同じものは 1 つにする。file の番号は files の中の順。
    /// 並びは program だけで決まり、どの層がどの順に出したかに依らない。file の無い診断は file のある診断の後に置く。</summary>
    public List<Diagnostic> Sorted(List<SourceFile> files)
    {
        var order = new Dictionary<SourceFile, int>();
        for (int i = 0; i < files.Count; i++) order[files[i]] = i;
        var sorted = new List<Diagnostic>();
        foreach (var d in Items) sorted.Add(d);
        MergeSort(sorted, new List<Diagnostic>(), order, 0, sorted.Count);
        var kept = new List<Diagnostic>();
        foreach (var d in sorted)
        {
            if (kept.Count == 0 || !Same(kept[kept.Count - 1], d)) kept.Add(d);
        }
        return kept;
    }

    private static void MergeSort(List<Diagnostic> items, List<Diagnostic> scratch, Dictionary<SourceFile, int> order, int lo, int hi)
    {
        if (hi - lo < 2) return;
        int mid = (lo + hi) / 2;
        MergeSort(items, scratch, order, lo, mid);
        MergeSort(items, scratch, order, mid, hi);
        scratch.Clear();
        int i = lo;
        int j = mid;
        while (i < mid || j < hi)
        {
            if (j >= hi || i < mid && !Before(items[j], items[i], order)) scratch.Add(items[i++]);
            else scratch.Add(items[j++]);
        }
        for (int k = 0; k < scratch.Count; k++) items[lo + k] = scratch[k];
    }

    // A diagnostic without a file comes after every file
    private static int FileIndex(Diagnostic d, Dictionary<SourceFile, int> order) => d.File == null ? int.MaxValue : order[d.File];

    private static bool Before(Diagnostic a, Diagnostic b, Dictionary<SourceFile, int> order)
    {
        int fa = FileIndex(a, order);
        int fb = FileIndex(b, order);
        if (fa != fb) return fa < fb;
        if (a.Pos != b.Pos) return a.Pos < b.Pos;
        if (a.Code != b.Code) return string.CompareOrdinal(a.Code, b.Code) < 0;
        return string.CompareOrdinal(a.Message, b.Message) < 0;
    }

    private static bool Same(Diagnostic a, Diagnostic b) => a.File == b.File && a.Pos == b.Pos && a.Code == b.Code && a.Message == b.Message && a.IsError == b.IsError;
}
