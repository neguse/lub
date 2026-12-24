// With NamedSouth.cs: classes that share a name, for the tests of --entry (backend.entry.*). Each says who it is.
using Lub;

namespace North;

class TestNamed : IGame
{
    public void Init() => Console.WriteLine("named: North.TestNamed");
    public void Frame(float dt) => Check.Pass();
}
