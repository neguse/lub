using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TcsSpec;

// What only the inside of the C# compiler knows: the names of its lists, and which of them a piece of source uses.
static class Compiler
{
    const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    const string Prefix = "IDS_";
    const string FeaturePrefix = Prefix + "Feature";

    static readonly Type MessageId = Internal("MessageID");
    static readonly Type BoundNode = Internal("BoundNode");
    static readonly MethodInfo GetMemberModel = Internal("CSharpSemanticModel").GetMethods(Any)
        .Single(m => m.Name == "GetMemberModel" && m.GetParameters() is [{ ParameterType.Name: nameof(SyntaxNode) }]);
    static readonly MethodInfo GetBoundRoot = Internal("MemberSemanticModel").GetMethod("GetBoundRoot", Any)!;

    static Type Internal(string name) => typeof(SyntaxKind).Assembly.GetType($"Microsoft.CodeAnalysis.CSharp.{name}", throwOnError: true)!;

    public static IReadOnlyList<string> SyntaxKinds { get; } = Enum.GetNames<SyntaxKind>();
    public static IReadOnlyList<string> ConversionKinds { get; } = Enum.GetNames(Internal("ConversionKind"));
    public static IReadOnlyList<string> BoundKinds { get; } = Enum.GetNames(Internal("BoundKind"));

    // The name of each feature with the version of C# that brought it.
    public static IReadOnlyDictionary<string, LanguageVersion> Features { get; } = Enum.GetNames(MessageId).Select(name => (Name: name, Version: VersionOf(name)))
        .Where(feature => feature.Version != null).ToDictionary(feature => NameOf(feature.Name), feature => feature.Version!.Value);

    // A few of the features have a name that does not say so (IDS_TopLevelStatements). What is no feature has no version.
    static string NameOf(string id) => id.StartsWith(FeaturePrefix) ? id[FeaturePrefix.Length..] : id[Prefix.Length..];

    static LanguageVersion? VersionOf(string id)
    {
        try { return (LanguageVersion)Internal("MessageIDExtensions").GetMethod("RequiredVersion", Any)!.Invoke(null, [Enum.Parse(MessageId, id)])!; }
        catch (TargetInvocationException) { return null; }
    }

    // The features for which the compiler has a message of its own, by its number.
    public static IReadOnlyDictionary<string, string[]> OwnMessages { get; } = new Dictionary<string, string[]>
    {
        ["CS0120"] = ["ImprovedOverloadCandidates"],
        ["CS0136"] = ["NameShadowingInNestedFunctions"],
        ["CS0171"] = ["AutoDefaultStructs"],
        ["CS1984"] = ["AwaitInCatchAndFinally"],
        ["CS8704"] = ["ImplicitImplementationOfNonPublicMembers"],
        ["CS0853"] = ["ExpressionOptionalAndNamedArguments"],
        ["CS1738"] = ["NonTrailingNamedArguments"],
        ["CS8306"] = ["InferredTupleNames"],
        ["CS8314"] = ["GenericPatternMatching"],
        ["CS8371"] = ["AttributesOnBackingFields"],
        ["CS8401"] = ["AltInterpolatedVerbatimStrings"],
        ["CS8703"] = ["PartialProperties"],
        ["CS8904"] = ["VarianceSafetyForStaticInterfaceMembers"],
        ["CS8957"] = ["TargetTypedConditional"],
        ["CS8967"] = ["NewLinesInInterpolations"],
    };

    // The features that no message tells of, or that one names for something else, with the kind of syntax or of conversion that they brought.
    public static IReadOnlyDictionary<string, string> OwnKinds { get; } = new Dictionary<string, string>
    {
        ["ModuleAttrLoc"] = "ModuleKeyword",
        ["Dynamic"] = "ImplicitDynamic",
        ["TopLevelStatements"] = "GlobalStatement",
        ["FieldKeyword"] = "FieldExpression",
        ["ImprovedInterpolatedStrings"] = "InterpolatedStringHandler",
        ["FirstClassSpan"] = "ImplicitSpan",
        ["SwitchExpression"] = "SwitchExpression",
        ["Unions"] = "UnionDeclaration",
    };

    // The features that the compiler names in its messages ("... is not available in C# 7").
    public static IEnumerable<string> FeaturesIn(Diagnostic diagnostic)
    {
        var info = diagnostic.GetType().GetProperty("Info", Any)?.GetValue(diagnostic);
        if (info?.GetType().GetProperty("Arguments", Any)?.GetValue(info) is not object[] arguments) yield break;
        foreach (var argument in arguments)
        {
            var id = argument?.GetType().GetFields(Any).FirstOrDefault(f => f.FieldType == MessageId)?.GetValue(argument)?.ToString();
            if (id != null && id.StartsWith(Prefix) && Features.ContainsKey(NameOf(id)) && !OwnKinds.ContainsKey(NameOf(id))) yield return NameOf(id);
        }
    }

    // Every node of the bound trees of the file: what the compiler takes the source to mean, before it rewrites it.
    public static IEnumerable<object> BoundNodes(SemanticModel model)
    {
        var roots = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var node in model.SyntaxTree.GetRoot().DescendantNodes())
        {
            if (node is not (BlockSyntax or ArrowExpressionClauseSyntax or EqualsValueClauseSyntax or AttributeSyntax or PrimaryConstructorBaseTypeSyntax)) continue;
            // The model is asked by a node inside the part that is bound on its own
            var inside = node is ArrowExpressionClauseSyntax or EqualsValueClauseSyntax ? node.ChildNodes().First() : node;
            if (GetMemberModel.Invoke(model, [inside]) is { } member && GetBoundRoot.Invoke(member, []) is { } root) roots.Add(root);
        }
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var open = new Stack<object>(roots);
        while (open.TryPop(out var node))
        {
            if (!seen.Add(node)) continue;
            yield return node;
            foreach (var property in PropertiesOf(node.GetType()))
            {
                if (property.GetValue(node) is not { } value) continue;
                if (BoundNode.IsInstanceOfType(value)) open.Push(value);
                else if (!IsEmpty(value)) foreach (var item in (IEnumerable)value) if (item != null) open.Push(item);
            }
        }
    }

    public static string KindOf(object boundNode) => BoundNode.GetProperty("Kind", Any)!.GetValue(boundNode)!.ToString()!;

    // The kind of the conversion that the node stands for.
    public static string? ConversionOf(object boundNode) => boundNode.GetType().GetProperty("ConversionKind", Any)?.GetValue(boundNode)?.ToString();

    public static string KindOf(Conversion conversion) => typeof(Conversion).GetProperty("Kind", Any)!.GetValue(conversion)!.ToString()!;

    static bool IsEmpty(object array) => (bool)array.GetType().GetProperty("IsDefaultOrEmpty")!.GetValue(array)!;

    static readonly ConcurrentDictionary<Type, PropertyInfo[]> properties = [];

    static PropertyInfo[] PropertiesOf(Type type) =>
        properties.GetOrAdd(type, type => [.. type.GetProperties(Any).Where(p => p.GetIndexParameters().Length == 0 && HoldsNodes(p.PropertyType))]);

    // The decisions that the compiler has worked out for a pattern are not a part of the source.
    static bool HoldsNodes(Type type) =>
        type.Name != "BoundDecisionDag" && BoundNode.IsAssignableFrom(type) || type.IsGenericType && type.Name == "ImmutableArray`1" && BoundNode.IsAssignableFrom(type.GenericTypeArguments[0]);
}
