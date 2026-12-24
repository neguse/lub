// What the C# compiler alone would only warn about, and tcs-system.props makes an error: every line with //! and no other. A line with //? stays
// a warning.
using Refused;
using Refused; //!

namespace Refused;

enum Kind { A, B }
record struct Title();
record struct Run(int Step);
union Scene(Title, Run);

class Bat
{
    public required string Name;
    public Bat? Friend = null;
    public int Hp = 1;
    public string Say() => "x";
}

record struct cell(int X); //!

class NoValue
{
    public string Name; //!
}

static class Program
{
    static void Main() { }

    static int Next() => 1;

    static int NamesLeftOut(Kind kind) => kind switch { Kind.A => 1 }; //?
    static int CasesLeftOut(Scene scene) => scene switch { Title => 1 }; //?
    static int NullLeftOut(Scene? scene) => scene switch { Title => 1, Run => 2 }; //?
    static List<Bat?> OfOthers(List<Bat> bats) => bats; //?
    static List<Bat> OfAll(List<Bat?> bats) => OfSome(bats); //?
    static List<Bat> OfSome(List<Bat> bats) => bats;
    static int Used(Bat? bat) => bat.Hp; //!
    static string Given(string? text) => text; //!
    static bool NeverNull(int n) => n == null; //!
    static bool NeverNullEither(Run run) => run == null; //!
    static bool LessThanNull(int? n) => n < null; //!
    static bool AlwaysInt(int n) => n is int; //!

    static void Statements(bool a, List<Bat> bats)
    {
        if (a = true) Console.WriteLine("x"); //!
        if (a) ; //!
        var x = 10l; //!
        switch (x) { } //!
        List<string> names = [null]; //!
        Bat first = bats.FirstOrNull(bat => bat.Hp == 1); //!
        first.Friend.Say(); //!
        Next(); //!
        _ = Next();
    }
}
