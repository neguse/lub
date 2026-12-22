using Il;
using Shapes;
using Syntax;

namespace Bind;

// Names that C# gives by itself, and names of .NET that would win over an extension method.
static class Reserved
{
    static readonly HashSet<string> ofEvery = ["ToString", "Equals", "GetHashCode", "GetType", "ReferenceEquals", "MemberwiseClone", "Finalize"];
    static readonly HashSet<string> ofValue = ["Deconstruct", "PrintMembers", "Clone"];
    static readonly HashSet<string> ofTuple = ["ToString", "Equals", "GetHashCode", "CompareTo", "Deconstruct", "Rest"];
    // What a .NET string has: s.PadLeft(3) means that one, whatever a program declares.
    static readonly HashSet<string> ofString = [
        "Clone", "CompareTo", "Contains", "CopyTo", "EndsWith", "EnumerateRunes", "GetEnumerator", "GetPinnableReference", "GetTypeCode", "IndexOf",
        "IndexOfAny", "Insert", "IsNormalized", "LastIndexOf", "LastIndexOfAny", "Normalize", "PadLeft", "PadRight", "Remove", "Replace",
        "ReplaceLineEndings", "Split", "StartsWith", "Substring", "ToCharArray", "ToLower", "ToLowerInvariant", "ToLowerOrdinal", "ToUpper",
        "ToUpperInvariant", "ToUpperOrdinal", "Trim", "TrimEnd", "TrimStart", "TryCopyTo"];

    public static bool IsMember(string name, Declaration declaration) =>
        ofEvery.Contains(name) || name.StartsWith("get_") || name.StartsWith("set_") || name.StartsWith("op_") || declaration switch
        {
            ValueDeclaration => ofValue.Contains(name),
            UnionDeclaration => name == "Value",
            ClassDeclaration or EnumDeclaration or InterfaceDeclaration => false,
        };

    // The parts Item1, Item2, ... are the names that C# gives itself.
    public static bool IsTuplePart(string name) => ofTuple.Contains(name) || name.StartsWith("Item") && name.Replace("Item", "").ToIntOrNull() != null;

    // Whether .NET has an instance method of this name on what an extension method extends.
    public static bool IsExtension(string name, Contents contents, TypeId extended)
    {
        if (contents.Table.InMaybe(extended) is { } inside) return name == "GetValueOrDefault" && inside != Types.String && !contents.IsClass(inside) && !contents.IsInterface(inside);
        if (extended == Types.String) return ofString.Contains(name);
        if (contents.Table.Of(extended) is Plain) return name == "CompareTo" || name == "GetTypeCode" || name == "TryFormat";
        if (contents.EnumOf(extended) != null) return name == "CompareTo" || name == "GetTypeCode" || name == "HasFlag";
        var kind = contents.ContainerOf(extended);
        return kind != ContainerKind.None && (name == "GetEnumerator" || name == "Storage" || name == "Add" && kind == ContainerKind.Dictionary);
    }
}
