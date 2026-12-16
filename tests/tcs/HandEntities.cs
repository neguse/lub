using Tcs;

namespace TinyCs.Tests;

// The entities of IL and of an export a test writes by hand. Only an Identity makes an EntityId, and what reads an export (the checks, the backends)
// takes the text of an entity from the labels of the export, so each entity is made by one Identity and labeled as the compiler labels it:
// a type by its name, a member by its owner and its name in it.
// A test class holds one, and xUnit runs the tests of a class one at a time
public sealed class HandEntities
{
    private readonly Identity _ids = new Identity();
    // The labels of every export made here, so that an entity made before its export has its text in it
    public readonly Labels Labels = new Labels();

    public ExportResult Export() => new ExportResult(_ids, Labels);

    public EntityId Type(string name)
    {
        var id = _ids.Type(null, name, 0);
        Labels.Type(id, name, name);
        return id;
    }

    // A test names one method of a name in a type, so the identity has no parameters
    public EntityId Method(string owner, string name) => Member(_ids.Method(Type(owner), name, 0, new List<ParamKey>()), owner, name);

    public EntityId Field(string owner, string name) => Member(_ids.Field(Type(owner), name), owner, name);

    public EntityId Ctor(string owner) => Member(_ids.Ctor(Type(owner), new List<ParamKey>()), owner, Names.New);

    // The ordinal-th function value made in the method owner.method, labeled as the compiler labels it
    public EntityId Lambda(string owner, string method, int ordinal) => Member(_ids.Lambda(Method(owner, method), ordinal), owner, Names.Lambda(method, ordinal));

    private EntityId Member(EntityId id, string owner, string name)
    {
        Labels.Member(id, owner, name);
        return id;
    }
}
