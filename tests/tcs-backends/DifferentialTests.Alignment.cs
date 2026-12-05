namespace TinyCs.Backends.Tests;

// The alignment of an interpolation hole (`{x,width}`) pads with spaces to the width counted as .NET counts it (UTF-16 code units),
// on the left for a positive width and on the right for a negative one. The same program runs on .NET, C and the tcs VM
public class AlignmentDifferentialTests
{
    [CFact]
    public void Alignment_MatchesDotnet()
    {
        var output = Backends.AssertParity("""
            using System;
            public enum Color { Red, Blue }
            public static class P
            {
                public static void Main()
                {
                    string s = "ab";
                    string n = null;
                    int i = -42;
                    float f = 1.5f;
                    Console.WriteLine($"[{s,5}][{s,-5}][{s,2}][{s,1}][{s,0}][{s,-1}]");
                    Console.WriteLine($"[{"あ",5}][{"あ",-5}][{"aあb",4}][{"é",3}]");
                    Console.WriteLine($"[{"😀",4}][{"😀",-4}][{"😀",2}][{"😀",1}]");
                    Console.WriteLine($"[{n,3}][{"",3}][{"",-2}]");
                    Console.WriteLine($"[{i,6}][{i,-6}][{i,6:D4}][{f,6}][{f,-8:F2}][{true,6}][{'c',3}][{Color.Blue,-6}]");
                    Console.WriteLine($"[{s,100}]".Replace(" ", ".") + $"[{s,-100}]".Replace(" ", "."));
                }
            }
            """, "P");
        Assert.Equal("""
            [   ab][ab   ][ab][ab][ab][ab]
            [    あ][あ    ][ aあb][  é]
            [  😀][😀  ][😀][😀]
            [   ][   ][  ]
            [   -42][-42   ][ -0042][   1.5][1.50    ][  True][  c][Blue  ]
            EXPECTED_WIDE
            """.Replace("EXPECTED_WIDE", "[" + new string('.', 98) + "ab][ab" + new string('.', 98) + "]"), output);
    }
}
