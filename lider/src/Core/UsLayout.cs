// The characters of the keys on a US layout. The on-screen keyboard has this layout, and tests type with it without a keyboard.
// What a real keyboard types depends on its layout and comes with the event (KeyDownEvent.Typed).
using Lub;

namespace LiderCore;

static class UsLayout
{
    // The keys that type a character, and their characters without and with Shift in the same order
    static readonly List<Key> typing = [
        Key.A, Key.B, Key.C, Key.D, Key.E, Key.F, Key.G, Key.H, Key.I, Key.J, Key.K, Key.L, Key.M,
        Key.N, Key.O, Key.P, Key.Q, Key.R, Key.S, Key.T, Key.U, Key.V, Key.W, Key.X, Key.Y, Key.Z,
        Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9, Key.Digit0,
        Key.Space, Key.Minus, Key.Equals, Key.LeftBracket, Key.RightBracket, Key.Backslash,
        Key.Semicolon, Key.Apostrophe, Key.Grave, Key.Comma, Key.Period, Key.Slash,
    ];
    const string Plain = "abcdefghijklmnopqrstuvwxyz1234567890 -=[]\\;'`,./";
    const string Shifted = "ABCDEFGHIJKLMNOPQRSTUVWXYZ!@#$%^&*() _+{}|:\"~<>?";

    // The character the key types (0 for a key without one)
    public static int Code(Key key, bool shift) =>
        typing.IndexOrNull(typed => typed == key) is { } at ? (shift ? Shifted : Plain).ByteAt(at) : 0;
}
