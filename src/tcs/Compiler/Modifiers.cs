namespace Tcs;

// Bits for the modifiers and argument modifiers written on a declaration: the syntax reads them, and a symbol keeps those of its declaration (Symbol.Modifiers)
public static class Mods
{
    public const int Public = 1;
    public const int Private = 2;
    public const int Protected = 4;
    public const int Internal = 8;
    public const int Static = 16;
    public const int Readonly = 32;
    public const int Const = 64;
    public const int Sealed = 128;
    public const int Abstract = 256;
    public const int Override = 512;
    public const int Virtual = 1024;
    public const int Partial = 2048;
    public const int New = 4096;
    public const int Extern = 8192;
    public const int Out = 16384;
    public const int Ref = 32768;
    public const int In = 65536;
    public const int This = 131072;
    public const int Params = 262144;
    public const int Required = 524288;
    public const int Unsafe = 1048576;
    public const int Async = 2097152;
    public const int Volatile = 4194304;
    public const int Implicit = 8388608;
    public const int Explicit = 16777216;
    public const int Event = 33554432;
    // Delegate type declaration (outside the subset; only the name is declared as a class, used for type-checking diagnostics)
    public const int Delegate = 67108864;
}
