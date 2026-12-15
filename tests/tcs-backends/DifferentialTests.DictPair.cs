namespace TinyCs.Backends.Tests;

// A KeyValuePair is a value of a struct of its key and its value: what a foreach reads from the slot of a Dictionary is the pair the slot holds then,
// and a copy of it, a parameter, an element of a List, a field, a `T?` and a closure that captures it keep that pair when the Dictionary writes the slot again.
// The expected values are the stdout of running the same program on CoreCLR
public class DictPairDifferentialTests
{
    [CFact]
    public void Pairs_KeepTheEntryTheyWereReadFrom()
    {
        var output = Backends.AssertParity("""
            using System;
            using System.Collections.Generic;
            public struct Pt { public int X; public string N; }
            public class Box { public KeyValuePair<string, Pt> Held; }
            public struct Slot { public KeyValuePair<int, string> P; public int Tag; }
            public class P
            {
                static KeyValuePair<string, Pt> Bumped(KeyValuePair<string, Pt> p, Dictionary<string, Pt> d)
                {
                    d[p.Key] = new Pt { X = p.Value.X + 100, N = p.Value.N + "!" };
                    return p;
                }
                static string Show(KeyValuePair<string, Pt> p) { return p.Key + "=" + p.Value.X + p.Value.N; }
                public static void Main()
                {
                    var d = new Dictionary<string, Pt>();
                    d["a"] = new Pt { X = 1, N = "x" };
                    d["b"] = new Pt { X = 2, N = "y" };
                    var kept = new List<KeyValuePair<string, Pt>>();
                    var box = new Box();
                    var readers = new List<Func<string>>();
                    foreach (var kv in d)
                    {
                        var copy = kv;
                        var back = Bumped(kv, d);
                        kept.Add(kv);
                        box.Held = kv;
                        readers.Add(() => Show(kv) + "/" + Show(copy));
                        Console.WriteLine(Show(kv) + " " + Show(copy) + " " + Show(back) + " " + d[kv.Key].X);
                    }
                    foreach (var r in readers) Console.WriteLine(r());
                    foreach (var p in kept) Console.WriteLine(Show(p));
                    Console.WriteLine(Show(box.Held));
                    var nested = new Dictionary<string, Dictionary<int, Pt>>();
                    nested["p"] = new Dictionary<int, Pt>();
                    nested["p"][1] = new Pt { X = 10, N = "i" };
                    nested["q"] = new Dictionary<int, Pt>();
                    nested["q"][2] = new Pt { X = 20, N = "j" };
                    var sums = new List<Func<int>>();
                    foreach (var outer in nested)
                        foreach (var inner in outer.Value)
                        {
                            outer.Value[inner.Key] = new Pt { X = inner.Value.X * 3, N = inner.Value.N };
                            sums.Add(() => inner.Key + inner.Value.X + outer.Value[inner.Key].X);
                            Console.WriteLine(outer.Key + inner.Key + inner.Value.N + inner.Value.X);
                        }
                    foreach (var s in sums) Console.WriteLine(s());
                    var slots = new Dictionary<int, string> { [5] = "five", [6] = "six" };
                    var structs = new List<Slot>();
                    foreach (var kv in slots) structs.Add(new Slot { P = kv, Tag = kv.Key * 2 });
                    slots[5] = "changed";
                    foreach (var s in structs) Console.WriteLine(s.P.Key + s.P.Value + s.Tag);
                    KeyValuePair<int, string>? maybe = null;
                    foreach (var kv in slots) if (kv.Key == 6) maybe = kv;
                    slots[6] = "gone";
                    Console.WriteLine(maybe.HasValue ? maybe.Value.Value : "none");
                }
            }
            """, "P");
        Assert.Equal("""
            a=1x a=1x a=1x 101
            b=2y b=2y b=2y 102
            a=1x/a=1x
            b=2y/b=2y
            a=1x
            b=2y
            b=2y
            p1i10
            q2j20
            41
            82
            5five10
            6six12
            six
            """.ReplaceLineEndings("\n"), output);
    }

    // Pairs a closure captures and a List keeps live across frame boundaries, where the GC runs (with GC stress, at every boundary),
    // while the Dictionary they were read from writes and removes their entries
    [CFact]
    public void Pairs_SurviveFrameBoundaries()
    {
        var output = Backends.AssertParityLib("""
            using System;
            using System.Collections.Generic;
            public struct Rec { public string S; public int N; }
            public class Key { public string Name; public Key(string name) { Name = name; } }
            public static class L
            {
                static Dictionary<Key, Rec> D;
                static List<Func<string>> Readers;
                static List<KeyValuePair<Key, Rec>> Kept;
                static int Frames;
                public static void Setup()
                {
                    D = new Dictionary<Key, Rec>();
                    Readers = new List<Func<string>>();
                    Kept = new List<KeyValuePair<Key, Rec>>();
                }
                public static void Frame()
                {
                    Frames++;
                    D[new Key("k" + Frames)] = new Rec { S = "s" + Frames, N = Frames };
                    foreach (var kv in D)
                    {
                        if (kv.Value.N == Frames)
                        {
                            Readers.Add(() => kv.Key.Name + ":" + kv.Value.S);
                            Kept.Add(kv);
                        }
                        D[kv.Key] = new Rec { S = kv.Value.S + ".", N = kv.Value.N };
                    }
                    if (Frames % 4 == 0) D.Remove(Kept[Frames / 4 - 1].Key);
                }
                public static void Report()
                {
                    var line = "";
                    foreach (var r in Readers) line += r() + ",";
                    Console.WriteLine(line);
                    line = "";
                    foreach (var p in Kept) line += p.Key.Name + p.Value.S + ",";
                    Console.WriteLine(line);
                    line = "";
                    foreach (var kv in D) line += kv.Key.Name + kv.Value.S + ",";
                    Console.WriteLine(D.Count + " " + line);
                }
            }
            """, "L", 12);
        Assert.Equal("""
            k1:s1,k2:s2,k3:s3,k4:s4,k5:s5,k6:s6,k7:s7,k8:s8,k9:s9,k10:s10,k11:s11,k12:s12,
            k1s1,k2s2,k3s3,k4s4,k5s5,k6s6,k7s7,k8s8,k9s9,k10s10,k11s11,k12s12,
            9 k4s4.........,k5s5........,k6s6.......,k7s7......,k8s8.....,k9s9....,k10s10...,k11s11..,k12s12.,
            """.ReplaceLineEndings("\n"), output);
    }
}
