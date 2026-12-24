//---- 15.10.1: operators with the type on either side
record struct Vec2(float X, float Y)
{
    public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Y + b.Y);
    public static Vec2 operator *(Vec2 a, float b) => new Vec2(a.X * b, a.Y * b);
    public static Vec2 operator *(float a, Vec2 b) => b * a;
}
//---- 15.10.1: the operators of a class
class Player { public static Player operator +(Player a, Player b) => a; } //! operator
//---- 15.10.1: an operator between two other types
record struct Money(long Cents) { public static int operator +(int a, int b) => a - b; } //! Money
//---- 15.10.2: - in front
record struct Money(long Cents)
{
    public static Money operator -(Money a) => new Money(-a.Cents);
    static Money Debt(Money a) => -a;
}
//---- 15.10.2, 15.10.3: operators that are not there
record struct Money(long Cents)
{
    public static bool operator <(Money a, Money b) => a.Cents < b.Cents; //! + - * / and %
    public static bool operator >(Money a, Money b) => a.Cents > b.Cents; //! + - * / and %
    public static Money operator ++(Money a) => new Money(a.Cents + 1); //! + - * / and %
    public static bool operator !(Money a) => a.Cents == 0; //! + - * / and %
    public static Money operator +(Money a) => a; //! two parameters
    public void operator +=(Money a) { } //! public static //! + - * / and %
    public static Money operator checked +(Money a, Money b) => a; //! + - * / and %
    public static Money operator <<(Money a, Money b) => a; //! + - * / and %
}
//---- 15.10.2: ~, true and false
record struct Money(long Cents)
{
    public static Money operator ~(Money a) => a; //! + - * / and %
    public static bool operator true(Money a) => a.Cents > 0; //! + - * / and %
    public static bool operator false(Money a) => a.Cents <= 0; //! + - * / and %
}
//---- 15.10.3: the five between two sides
record struct Money(long Cents)
{
    public static Money operator +(Money a, Money b) => new Money(a.Cents + b.Cents);
    public static Money operator -(Money a, Money b) => new Money(a.Cents - b.Cents);
    public static Money operator *(Money a, long b) => new Money(a.Cents * b);
    public static long operator /(Money a, Money b) => a.Cents / b.Cents;
    public static Money operator %(Money a, long b) => new Money(a.Cents % b);
}
//---- 15.10.3: == and !=
record struct Money(long Cents)
{
    public static bool operator ==(Money a, Money b) => a.Cents == b.Cents; //! + - * / and %
    public static bool operator !=(Money a, Money b) => a.Cents != b.Cents; //! + - * / and %
}
//---- 15.10.3: operators that differ in nothing but a ?
class Bat { }
record struct Spot(int X)
{
    public static Spot operator +(Spot a, Bat b) => a;
    public static Spot operator +(Spot a, Bat? b) => a; //! there is already a +
    public static Spot operator *(Spot a, List<Bat> b) => a;
    public static Spot operator *(Spot a, List<Bat?> b) => a; //! there is already a *
    public static Spot operator -(Spot a, int b) => a;
    public static Spot operator -(Spot a, int? b) => a;
}
//---- 15.10.4: operators that change a type
record struct Money(long Cents)
{
    public static implicit operator Money(long cents) => new Money(cents); //! converts
    public static explicit operator long(Money money) => money.Cents; //! converts
}
