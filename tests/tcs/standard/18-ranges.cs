//---- 18.1: a place from the end, and an interval
class Bag
{
    static int Last(List<int> sizes) => sizes[^1]; //! write xs[xs.Count - 1]
    static string Rest(string word) => word[1..]; //! write xs.Skip(a).Take(b)
}
//---- 18.2: a place from the end that is kept
class Bag { static int At(List<int> sizes, System.Index at) => sizes[at]; } //! one word
//---- 18.3: an interval that is kept
class Bag { static void Show() { var middle = 1..3; } } //! there are no ranges
//---- 18.4.1, 18.4.2: a place from the end of a type that counts
class Bag
{
    public int Count => 3; //! there are no properties
    public int this[int at] => at; //! there are no indexers
    static int Last(Bag bag) => bag[^1]; //! no ^
}
//---- 18.4.3: an interval of a string
class Words { static string Rest(string word) => word[1..]; } //! there are no ranges
