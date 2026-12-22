using Il;
using Shapes;

namespace Bind;

// Names that C# gives by itself, and names of .NET that would win over an extension method.
static class Reserved
{
    static readonly HashSet<string> OfEvery = ["ToString", "Equals", "GetHashCode", "GetType", "ReferenceEquals", "MemberwiseClone", "Finalize"];
    static readonly HashSet<string> OfValue = ["Deconstruct", "PrintMembers", "Clone"];
    static readonly HashSet<string> OfTuple = ["ToString", "Equals", "GetHashCode", "CompareTo", "Deconstruct", "Rest"];
    // What a .NET string has: s.PadLeft(3) means that one, whatever a program declares.
    static readonly HashSet<string> OfString = [
        "Clone", "CompareTo", "Contains", "CopyTo", "EndsWith", "EnumerateRunes", "GetEnumerator", "GetPinnableReference", "GetTypeCode", "IndexOf",
        "IndexOfAny", "Insert", "IsNormalized", "LastIndexOf", "LastIndexOfAny", "Normalize", "PadLeft", "PadRight", "Remove", "Replace",
        "ReplaceLineEndings", "Split", "StartsWith", "Substring", "ToCharArray", "ToLower", "ToLowerInvariant", "ToLowerOrdinal", "ToUpper",
        "ToUpperInvariant", "ToUpperOrdinal", "Trim", "TrimEnd", "TrimStart", "TryCopyTo"];

    static readonly HashSet<string> OfFunc = ["BeginInvoke", "Clone", "DynamicInvoke", "EndInvoke", "GetInvocationList", "GetObjectData", "Invoke"];

    public static bool IsMember(string name, TypeKind kind) =>
        OfEvery.Contains(name) || name.StartsWith("get_") || name.StartsWith("set_") || name.StartsWith("op_") || kind switch
        {
            TypeKind.Value => OfValue.Contains(name),
            TypeKind.Union => name == "Value",
            TypeKind.Class or TypeKind.Enum or TypeKind.Interface => false,
        };

    // A type, or a T. Where C# has a member of that name it does not look for the type.
    public static bool IsType(string name) => IsMember(name, TypeKind.Value) || IsMember(name, TypeKind.Union);

    // The parts Item1, Item2, ... are the names that C# gives itself.
    public static bool IsTuplePart(string name) => OfTuple.Contains(name) || name.StartsWith("Item") && name.Slice(4).ToIntOrNull() != null;

    // Whether .NET has an instance method of this name on what an extension method extends. It is the same with the ? of an object.
    public static bool IsExtension(string name, Contents contents, TypeId extended)
    {
        var bare = contents.Bare(extended);
        if (bare == Types.String) return OfString.Contains(name);
        if (contents.IsEnum(bare)) return name == "CompareTo" || name == "GetTypeCode" || name == "HasFlag";
        var kind = contents.ContainerOf(bare);
        return contents.Table.Of(bare) switch
        {
            Maybe => name == "GetValueOrDefault",
            Plain => name == "CompareTo" || name == "GetTypeCode" || name == "TryFormat",
            Callable => OfFunc.Contains(name),
            Declared => kind != ContainerKind.None && (name == "GetEnumerator" || name == "Storage" || name == "Add" && kind == ContainerKind.Dictionary),
            Tuple or Variable or Missing => false,
        };
    }
}
