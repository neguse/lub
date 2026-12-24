//---- the way a program begins
static class Program { static int Main() => 3; } //! static void Main()
//---- a start that takes something
static class Program { static void Main(int count) { } } //! static void Main()
//---- a start of an object
class Program { void Main() { } } //! static void Main()
//---- a start with types to fill in
static class Program { static void Main<T>() { } } //! static void Main()
//---- a start in a class with types to fill in
class Program<T> { static void Main() { } } //! static void Main()
//---- two starts
static class One { static void Main() { } }
static class Two { static void Main() { } } //! Main
//---- a start in a value
record struct Program(int X) { static void Main() { } } //! Main
