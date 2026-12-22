//---- 24.1, 24.2, 24.3.1, 24.3.2, 24.3.4, 24.5.1, 24.6.1, 24.6.4, 24.6.7, 24.7: pointers
class Memory
{
    static unsafe void Read(int* a, void* b, byte* c, Box<int>* d, nint e) //! unsafe //! pointers //! void
    {
        b = a;
        a = null;
        a = (int*)b; //! cast
        c = (byte*)a; //! cast
        a = (int*)e; //! cast
        e = (nint)a; //! cast
        a[1] = *a + a[0]; //! value
        a = a + 1;
        if (a is null) return; //! == null
        fixed (int* at = &size) { } //! fixed
        System.Span<int> parts = stackalloc int[3]; //! one word //! stackalloc
        int* more = stackalloc int[3]; //! pointers //! stackalloc
        fixed (int* at = parts) { } //! fixed
        fixed (char* at = "bat") { } //! fixed
        Look(stackalloc int[3]); //! stackalloc
        delegate*<int, void> call = &Hit; //! delegate
        delegate* managed<int, void> other = call; //! delegate
        call(3);
        head.Parts[a[0]] = 3;
    }

    static int size = 3;
    static Head head; //! initial value
    static void Hit(int x) { }
    static void Look(System.Span<int> parts) { } //! one word
}
struct Box<T> { public T Item; } //! record struct
unsafe struct Head { public fixed int Parts[3]; } //! unsafe //! record struct
//---- 24.3.3: a pointer to a function
class Player { unsafe delegate*<int, void> hit = null; } //! unsafe //! delegate
//---- 24.3.3: a pointer to a function of C
class Player { unsafe delegate* unmanaged[Cdecl]<int, void> hit = null; } //! unsafe //! delegate
//---- 24.3.3: pointers to functions, taken and handed on
static class Hits
{
    static unsafe void Show(delegate*<object, void> hit) //! unsafe //! delegate
    {
        delegate*<string, void> narrow = hit; //! delegate
        var taken = &Hit; //! value
    }

    static void Hit(object thing) { } //! object
}
//---- 24.2: a class, a method and a block without the usual safety
unsafe class Memory { } //! there is no unsafe
class Bag
{
    unsafe void Read() { } //! there is no unsafe
    void Write() { unsafe { } } //! there is no unsafe
}
//---- 24.4: the place of a field, which moves
class Bag
{
    int size = 3;
    void Read() { fixed (int* at = &size) { } } //! there is no fixed
}
//---- 24.5.2: an array of pointers
class Bag { static void Read(int*[] places) { } } //! there are no pointers
//---- 24.6.2: what stands at a place
class Bag { static int Read(int at) => *at; } //! expected a value
//---- 24.6.3: a part of what stands at a place
record struct Cell(int X, int Y);
class Bag { static int Read(Cell cell) => cell->X; } //! there is no ->
//---- 24.6.5: the place of a variable
class Bag { static void Read(int size) { var at = &size; } } //! expected a value
//---- 24.6.6: the next place
class Bag { static void Read(int* at) { at++; } } //! there are no pointers
//---- 24.6.8: which of two places comes first
class Bag { static bool IsBefore(int* a, int* b) => a < b; } //! there are no pointers //! there are no pointers
//---- 24.6.9: the size of a type
class Bag { static int Size() => sizeof(int); } //! there is no sizeof
//---- 24.8.1, 24.8.2: a buffer of a fixed size
struct Head { public unsafe fixed int Parts[3]; } //! struct
//---- 24.8.1: a buffer that is a value
[System.Runtime.CompilerServices.InlineArray(3)] //! attribute
struct Three { int first; } //! record struct
static class Threes
{
    static int Last(Three three) => three[2];
    static System.Span<int> All(ref Three three) => three; //! one word //! ref
}
//---- 24.8.3, 24.8.4: a place in a buffer
class Bag
{
    fixed int sizes[3]; //! there is no fixed
    int First() => sizes[0];
}
//---- 24.9: numbers on the stack
class Bag { static void Fill() { var sizes = stackalloc int[3]; } } //! there is no stackalloc
