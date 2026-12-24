//---- 17.2.2: the class behind every array
class Bag { static int Count(System.Array sizes) => sizes.Length; } //! one word
//---- 17.2.3: a list of .NET that can be an array
class Bag { static int First(System.Collections.Generic.IList<int> sizes) => sizes[0]; } //! one word
//---- 17.3: an array of a size
class Bag { static void Fill() { var sizes = new int[3]; } } //! Lists.Repeat(0, 10)
//---- 17.6: an array that is cast to a part of it
static class Bags { static void Show(object[] things) { _ = (System.Span<string>)things; } } //! object //! cast
//---- 17.6: an array of objects as one of their interface
interface IActor { }
class Bat : IActor { }
class Cave { static IActor[] All(Bat[] bats) => bats; } //! there are no arrays //! there are no arrays
//---- 17.7: the values of an array in { }
class Bag { static void Fill() { int[] sizes = { 1, 2 }; } } //! there are no arrays //! expected a value
