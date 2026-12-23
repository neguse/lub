// With NamedNorth.cs.
using Lub;

namespace South;

class TestNamed : IGame
{
    public void Init() => Console.WriteLine("named: South.TestNamed");
    public void Frame(float dt) => Check.Pass();
}

class TestNamedAlone : IGame
{
    public void Init() => Console.WriteLine("named: South.TestNamedAlone");
    public void Frame(float dt) => Check.Pass();
}

// The other TestArgs has no namespace.
class TestArgs : IGame
{
    public void Init() => Console.WriteLine("named: South.TestArgs");
    public void Frame(float dt) => Check.Pass();
}
