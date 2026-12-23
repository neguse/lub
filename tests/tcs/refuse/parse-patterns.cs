//---- patterns in a switch
class A
{
    static int B(int c) => c switch { > 1 => 1, _ => 2 }; //! no patterns with < and >
    static int C(int c) => c switch { 1 and 2 => 1, _ => 2 }; //! there is no and
    static int D(int c) => c switch { not 1 => 1, _ => 2 }; //! there is no not in a switch
    static int E(int c) => c switch { 1 when c > 1 => 1, _ => 2 }; //! there is no when
    static int F(int c) => c switch { 1.5 => 1, _ => 2 }; //! a switch takes no float
    static int G(int c) => c switch { -1.5f => 1, _ => 2 }; //! a switch takes no float
    static int H(int c) => c switch { $"a" => 1, _ => 2 }; //! a pattern is a constant
    static int I(int c) => c switch { Hit { X: 1 } => 1, _ => 2 }; //! expected =>
    static int J(int c) => c switch { Hit(1) => 1, _ => 2 }; //! expected =>
    static int K(int c) => c switch { [1, 2] => 1, _ => 2 }; //! no patterns for a List
    static int L(int c) => c switch { Hit h or Miss => 1, _ => 2 }; //! gives no name
    static int M(int c) => c switch { Miss or Hit h => 1, _ => 2 }; //! gives no name
    static int N(int c) => c switch { 1 or var d => 1, _ => 2 }; //! gives no name
    static int O(int c) => c switch { (var d, 1) or (2, 3) => 1, _ => 2 }; //! gives no name
    static int P(int c) => c switch { var (d, e) => 1, _ => 2 }; //! each name has a var of its own
    static int Q(int c) => c switch { var _ => 1, _ => 2 }; //! without var
    static int R(int c) => c switch { (1) => 1, _ => 2 }; //! two parts or more
    static int S(int c) => c switch { { } => 1, _ => 2 }; //! behind { } stands a name
    static int T(int c) => c switch { Hit _ => 1, _ => 2 }; //! leave out the _
    static int U(int c) => c switch { - => 1, _ => 2 }; //! a whole number
    static int V(int c) => c switch { 1 + 2 => 1, _ => 2 }; //! expected =>
    static int W(int c) => c switch { int.MaxValue => 1, _ => 2 }; //! a name of its own with const
    static int X(int c) => c switch { 2147483648 => 1, _ => 2 }; //! does not fit into an int
    static int Y(int c) => c switch { A.B.C => 1, _ => 2 }; //! expected =>
    static int Z(int c) => c switch { }; //! expected a type
    static int Aa(int c) => c switch { A. => 1, _ => 2 }; //! expected the name of a constant
}
//---- or in front of a number below 0
class A
{
    static int B(int c) => c switch { Most or -1 => 1, _ => 2 }; //! C# reads this `or` as a name
    static int C(int c) => c switch { Limits.Most or -1 => 1, _ => 2 }; //! C# reads this `or` as a name
    static int D(Datum c) => c switch { long or -1 => 1, _ => 2 }; //! C# reads this `or` as a name
    static int E(int c) => c switch { 1 or Most or 2 or Most or -1 or -2 => 1, _ => 2 }; //! C# reads this `or` as a name
    static int F(int c) => c switch { (1, 2) or -1 => 1, _ => 2 }; //! C# reads this `or` as a name
    static int G(int c) => c switch { (Most or -1, 2) => 1, _ => 2 }; //! C# reads this `or` as a name
}
//---- the arms of a switch
class A
{
    static int B(int c) => c switch { 1 => 1; _ => 2 }; //! expected }
    static int C(int c) => c switch { 1: 1, _ => 2 }; //! expected =>
    static int D(int c) => c switch { 1 => { return 1; }, _ => 2 }; //! expected a value
    static int E(int c) => c switch { 1 => 1, , _ => 2 }; //! expected a type
    static int F(int c) => switch (c) { _ => 2 }; //! expected a value
    static int G(int c) => c switch (c) { _ => 2 }; //! expected {
    static int H(int c) => c switch { case 1: 2 }; //! expected a type
    static int I(int c) => c switch { default => 2 }; //! expected a type
}
