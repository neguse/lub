namespace Tcs;

/// <summary>program が始まる所 (entry)。`static void Main()` を持つ class の名前で表す。引数も戻り値も渡さないので、ほかの形の Main は entry にならない (top-level の文が値を返すときの Main は int を返すが、その値は渡さない)。</summary>
public static class IlEntry
{
    /// <summary>entry の class の名前。無ければ ""。requested ("" は指定なし) の class に無いときと、指定なしで複数あるときは、error に理由を入れる。
    /// top-level の文があれば、指定が無い限りそれが entry になる。</summary>
    public static string Find(ExportResult program, string requested, out string error)
    {
        error = "";
        // The Main of the top-level statements returns int when a statement returns a value. The value is not passed on
        var labels = program.Labels;
        if (program.TopLevel != null)
        {
            var top = labels.Name(program.TopLevel);
            if (requested == "" || requested == top) return top;
        }
        string found = "";
        int count = 0;
        foreach (var c in program.Classes)
        {
            var name = labels.Name(c.Id);
            if (requested != "" && name != requested) continue;
            foreach (var m in c.Methods)
            {
                if (labels.Name(m.Id) != "Main()" || !m.IsStatic || m.Parameters.Count != 0 || m.ReturnType.Kind != IlTypeKind.Void) continue;
                found = name;
                count++;
            }
        }
        if (count == 1) return found;
        if (count > 1) error = "multiple Main entry points; pass --entry CLASS";
        else if (requested != "") error = "no static void Main() entry point in " + requested;
        return "";
    }
}
