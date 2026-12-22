//---- 15.7.1, 15.7.3.1, 15.7.3.2, 15.7.3.3, 15.7.4, 15.7.5: properties
class Player
{
    int hp = 3;
    public int Hp { get; set; } //! propert
    public int Left { get; private set; } //! propert
    public int Most { get; } = 5; //! propert
    public int Half => hp / 2; //! propert
    public int Next { get => hp; set => hp = value; } //! propert
    public int Start { get; init; } //! propert
    public int Kept { get => field; set => field = value; } //! propert
}
//---- 15.7.1: attributes of a property and what is behind it
class Player
{
    [property: Slow] public int Hp { get; set; } //! attribute //! propert
    [field: Slow] public int Left { get; set; } //! attribute //! propert
    public int Next { [System.Obsolete] get { return 3; } } //! propert
    public int Last { got; } //! propert
}
//---- 15.7.1: a property in two parts
partial class Player //! partial
{
    public partial int Hp { get; } //! partial //! propert
}
//---- 15.7.2: a property of the type
class Player { public static int Count { get; set; } } //! properties
//---- 15.7.6: a property that others write over
class Actor { public virtual int Hp { get; set; } } //! there is no virtual //! properties
//---- 15.8.2, 15.8.3: events
class Player
{
    public event Step Died; //! event
    public event Step Hit { add { } remove { } } //! event
}
//---- 15.8.1: events and constructors in two parts
partial class Player //! partial
{
    partial event Step Died; //! partial //! events
    partial Player() { } //! partial //! constructors
}
//---- 15.8.4: an event of the type
class Player { public static event System.Action Died; } //! events
//---- 15.8.5: an event that others write over
class Actor { public virtual event System.Action Died; } //! there is no virtual //! events
//---- 15.9.1: indexers
class Bag
{
    List<int> sizes = [];
    public int this[int at] => sizes[at]; //! indexers
    public int this[string name] { get { return sizes[0]; } } //! indexers
}
//---- 15.9.2: a property and an indexer for one list
class Bag
{
    List<int> sizes = [];
    public int First => sizes[0]; //! properties
    public int this[int at] => sizes[at]; //! indexers
}
