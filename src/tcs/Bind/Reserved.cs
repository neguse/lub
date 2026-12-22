namespace Bind;

// Names that C# gives to members by itself, and names of .NET that would win over an extension method.
static class Reserved
{
    static readonly HashSet<string> OfEvery = ["ToString", "Equals", "GetHashCode", "GetType", "ReferenceEquals", "MemberwiseClone", "Finalize"];
    static readonly HashSet<string> OfTuple = ["ToString", "Equals", "GetHashCode", "CompareTo", "Deconstruct", "Rest"];

    // The instance methods of a .NET string: s.PadLeft(3) means the one of .NET whatever a program declares.
    static readonly HashSet<string> OfString = [
        "Clone", "CompareTo", "Contains", "CopyTo", "EndsWith", "EnumerateLines", "EnumerateRunes", "GetEnumerator", "GetPinnableReference", "GetTypeCode",
        "IndexOf", "IndexOfAny", "Insert", "IsNormalized", "LastIndexOf", "LastIndexOfAny", "Normalize", "PadLeft", "PadRight", "Remove", "Replace",
        "ReplaceLineEndings", "Split", "StartsWith", "Substring", "ToCharArray", "ToLower", "ToLowerInvariant", "ToUpper", "ToUpperInvariant", "Trim",
        "TrimEnd", "TrimStart", "TryCopyTo"];
    static readonly HashSet<string> OfValue = [
        "CompareTo", "GetTypeCode", "TryFormat", "HasFlag", "GetEnumerator", "Storage", "Each", "HasValue", "GetValueOrDefault", "Deconstruct",
        "PrintMembers"];

    public static bool IsMember(string name) => OfEvery.Contains(name);

    // The parts Item1, Item2, ... are the names that C# gives itself.
    public static bool IsTuplePart(string name) =>
        OfTuple.Contains(name) || name.StartsWith("Item") && name.Replace("Item", "").ToIntOrNull() != null;

    // Whether .NET has an instance method of this name on what an extension method extends.
    public static bool IsExtension(string name, bool isString) => isString ? OfString.Contains(name) : OfValue.Contains(name);
}
