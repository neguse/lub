using System.Collections.Generic;

namespace TcsVm;

/// <summary>What a reload needs from the compiler because it takes both versions (docs/tcs/object-model.md §6): the restart reasons (ReloadRules),
/// which are the plan bytes, and the statics the new version adds. How types, fields and closures of the old version map to the new one is
/// decided by the VM from the two modules (runtime/model/tcs_migrate).</summary>
public static class ReloadPlan
{
    /// <summary>The statics ("type\nfield") that the new version has and the old version does not.</summary>
    public static HashSet<string> AddedStatics(List<StaticKey> oldStatics, List<StaticKey> newStatics)
    {
        var old = new HashSet<string>();
        foreach (var s in oldStatics) old.Add(s.Owner + "\n" + s.Field);
        var added = new HashSet<string>();
        foreach (var s in newStatics)
        {
            string key = s.Owner + "\n" + s.Field;
            if (!old.Contains(key)) added.Add(key);
        }
        return added;
    }

    /// <summary>The plan bytes (v2): the restart reasons as one string table (u32 count, then a u32 length and the UTF-8 bytes for each).</summary>
    public static List<int> Write(List<string> reasons)
    {
        var w = new List<int>();
        VBytes.I32(w, reasons.Count);
        foreach (var r in reasons)
        {
            var b = VBytes.Utf8(r);
            VBytes.I32(w, b.Count);
            VBytes.Bytes(w, b);
        }
        return w;
    }
}
