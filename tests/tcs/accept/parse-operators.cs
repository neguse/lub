namespace Operators;

static class Order
{
    static int Numbers(int a, int b, int c)
    {
        var x = a + b * c - a / b % c;
        x += a << 1 + b >> 2 >>> 1;
        x -= a & b | c ^ a;
        return -x + ~a - -b;
    }
}
