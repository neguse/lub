using System.Globalization;
using System.Text;
using Bind;
using Common;
using Il;
using Layers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Shapes;

namespace TcsTests;

// What a program means, as tcs has read it and as the C# compiler has: the type of every expression, the type that it gets from the place where
// it stands, the value of every constant, and the method that every call names.
sealed class Semantics
{
    readonly CSharpCompilation program;
    readonly TypeTable table;
    readonly ILookup<int, Piece> pieces; // by the number of the file. Every piece stands in one file

    // `known` comes from a Binder that IsTold.
    public Semantics(Steps known, CSharpCompilation program)
    {
        this.program = program;
        table = known.Table;
        pieces = known.Pieces().Where(piece => piece.Written is not null).ToLookup(piece => piece.Written!.Name.File);
    }

    public IReadOnlyList<string> Differences(int file, string text, SyntaxTree tree)
    {
        var comparison = new Comparison(table, program.GetSemanticModel(tree), text, tree);
        foreach (var piece in pieces[file]) comparison.Add(piece);
        return comparison.Run();
    }

    sealed class Comparison(TypeTable table, SemanticModel model, string text, SyntaxTree tree)
    {
        readonly Dictionary<Span, (string Type, Constant? Constant)> own = [];
        readonly Dictionary<Span, string> placed = [];
        readonly Dictionary<Span, List<string>> calls = [];
        readonly List<string> differences = [];

        public void Add(Piece piece)
        {
            // It may have been read when it stood somewhere else in the file.
            Span SpanOf(Place then)
            {
                var now = piece.Reading!.Placed(then);
                return new Span(now.Start, now.End);
            }
            foreach (var finding in piece.Written!.Findings ?? [])
            {
                var at = SpanOf(finding.At);
                if (finding.IsPlaced) placed.TryAdd(at, NameOf(finding.Type));
                else own[at] = (NameOf(finding.Type), finding.Constant);
            }
            foreach (var use in piece.Written.Uses)
            {
                if (use.Target is not Method method) continue;
                var at = SpanOf(use.At);
                if (!calls.TryGetValue(at, out var known)) calls[at] = known = [];
                known.Add(NameOf(method, [.. use.Arguments]));
            }
        }

        public List<string> Run()
        {
            var bytes = new int[text.Length + 1];
            for (var i = 0; i < text.Length; i++)
                bytes[i + 1] = bytes[i] + (char.IsLowSurrogate(text[i]) ? 0 : char.IsHighSurrogate(text[i]) ? 4 : Encoding.UTF8.GetByteCount(text.AsSpan(i, 1)));
            foreach (var node in tree.GetRoot().DescendantNodes().OfType<ExpressionSyntax>())
                if (IsValue(node)) Compare(node, new Span(bytes[node.SpanStart], bytes[node.Span.End]));
            return differences;
        }

        // Whether tcs reads it as an expression of its own.
        bool IsValue(ExpressionSyntax node)
        {
            if (node is ParenthesizedExpressionSyntax or LambdaExpressionSyntax or AssignmentExpressionSyntax or ThrowExpressionSyntax or DeclarationExpressionSyntax or InitializerExpressionSyntax) return false;
            if (node is LiteralExpressionSyntax && node.Parent is PrefixUnaryExpressionSyntax minus && minus.IsKind(SyntaxKind.UnaryMinusExpression) && minus.OperatorToken.Span.End == node.SpanStart) return false;
            if (node.Parent is InvocationExpressionSyntax called && called.Expression == node) return false;
            if (node.Parent is ThrowStatementSyntax or ThrowExpressionSyntax) return false;
            if (node is TypeSyntax and not NameSyntax || node is PostfixUnaryExpressionSyntax) return false;
            if (node.Parent is NameColonSyntax or NameEqualsSyntax or QualifiedNameSyntax or UsingDirectiveSyntax or BaseNamespaceDeclarationSyntax or BaseTypeSyntax) return false;
            if (node.Parent is MemberAccessExpressionSyntax member && member.Name == node) return false;
            if (node.Parent is AssignmentExpressionSyntax set && set.Left == node && (set.Parent is InitializerExpressionSyntax || node is IdentifierNameSyntax { Identifier.Text: "_" } or TupleExpressionSyntax)) return false;
            if (node.FirstAncestorOrSelf<PatternSyntax>() != null || node.Parent is CaseSwitchLabelSyntax || node.FirstAncestorOrSelf<AttributeSyntax>() != null) return false;
            // The consts and the default values were read before the bodies.
            if (node.FirstAncestorOrSelf<ParameterSyntax>() != null && node.FirstAncestorOrSelf<LambdaExpressionSyntax>() == null) return false;
            if (node.FirstAncestorOrSelf<EnumMemberDeclarationSyntax>() != null) return false;
            if (node.FirstAncestorOrSelf<FieldDeclarationSyntax>() is { } field && field.Modifiers.Any(SyntaxKind.ConstKeyword)) return false;
            return model.GetSymbolInfo(node).Symbol is not (ITypeSymbol or INamespaceSymbol) && (node is InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax || model.GetSymbolInfo(node).Symbol is not IMethodSymbol || node is BinaryExpressionSyntax or PrefixUnaryExpressionSyntax);
        }

        void Compare(ExpressionSyntax node, Span at)
        {
            var info = model.GetTypeInfo(node);
            var theirs = info.Type is { } type && !IsOfNoType(node) ? NameOf(type) : null;
            var our = own.TryGetValue(at, out var known) ? known.Type : null;
            if (theirs == "void" || our == null && (HasNullSide(node) || HasSideOfNoType(node))) theirs = null;
            if (!Same(our, theirs, info.Type)) Differs(node, $"has the type {our ?? "of its place"}, in C# {theirs ?? "the type of its place"}");
            CompareConstant(node, our == null ? null : known.Constant);
            var converted = info.ConvertedType is { } to ? NameOf(to) : null;
            var into = placed.GetValueOrDefault(at) is { } place && place != our ? place : null;
            if (into != null && !IsBesideNull(node) && !Same(into, converted, info.ConvertedType)) Differs(node, $"becomes {into}, in C# {converted ?? "nothing"}");
            if (into == null && converted != null && theirs != null && !Same(theirs, converted, info.ConvertedType) && !IsPartOfOperator(node))
                Differs(node, $"stays {our}, in C# it becomes {converted}");
            CompareCall(node, at);
        }

        // What C# gives a type although it has none of its own in TinyC#: it is read by the place where it stands.
        static bool IsOfNoType(ExpressionSyntax node) =>
            node.IsKind(SyntaxKind.CharacterLiteralExpression) || node is TupleExpressionSyntax || node is CollectionExpressionSyntax;

        // The place says the type of the whole when a side has none of its own. C# makes one out of the others.
        static bool HasSideOfNoType(ExpressionSyntax node) => SidesOf(node).Any(side => IsOfNoType(side) || HasSideOfNoType(side));

        static IEnumerable<ExpressionSyntax> SidesOf(SyntaxNode node) => node switch
        {
            ParenthesizedExpressionSyntax x => [x.Expression],
            ConditionalExpressionSyntax x => [x.WhenTrue, x.WhenFalse],
            SwitchExpressionSyntax x => x.Arms.Select(arm => arm.Expression),
            _ => [],
        };

        // C# lets a null and a value agree on a type; in TinyC# the place says it. Where the two would not give the same value, tcs refuses it.
        static bool HasNullSide(SyntaxNode node) => node is ConditionalExpressionSyntax or SwitchExpressionSyntax && SidesOf(node).Any(IsNull);

        static bool IsNull(ExpressionSyntax node) => node switch
        {
            ParenthesizedExpressionSyntax x => IsNull(x.Expression),
            _ => node.IsKind(SyntaxKind.NullLiteralExpression) || HasNullSide(node),
        };

        static bool IsBesideNull(SyntaxNode node)
        {
            while (node.Parent is ParenthesizedExpressionSyntax or SwitchExpressionArmSyntax) node = node.Parent;
            return node.Parent is { } around && HasNullSide(around);
        }

        // Both sides of a calculation become one kind of number. The operation says it, not the operand. A ? : that is a constant is one of them, and
        // so is a cast of a switch whose rows are constants: C# turns each of them into the kind of number, tcs the one that is chosen.
        bool IsPartOfOperator(SyntaxNode node)
        {
            var isConstant = model.GetConstantValue(node).HasValue;
            while (node.Parent is ParenthesizedExpressionSyntax) node = node.Parent;
            if (isConstant && node.Parent is SwitchExpressionArmSyntax) return IsCast(node.Parent.Parent!);
            return node.Parent is BinaryExpressionSyntax or PrefixUnaryExpressionSyntax or AssignmentExpressionSyntax or CastExpressionSyntax or InterpolationSyntax
                || node.Parent is ConditionalExpressionSyntax choice && model.GetConstantValue(choice).HasValue;
        }

        static bool IsCast(SyntaxNode node)
        {
            while (node.Parent is ParenthesizedExpressionSyntax or SwitchExpressionArmSyntax or SwitchExpressionSyntax) node = node.Parent;
            return node.Parent is CastExpressionSyntax;
        }

        void CompareConstant(ExpressionSyntax node, Constant? ours)
        {
            var theirs = model.GetConstantValue(node);
            if (theirs.HasValue && theirs.Value == null || IsOfNoType(node)) return;
            // null is no constant in TinyC#, so nothing with a null in it is one.
            if (ours == null && node.DescendantNodes().Any(part => part.IsKind(SyntaxKind.NullLiteralExpression))) return;
            var our = ours is { } constant ? Show(constant) : null;
            var their = theirs.HasValue ? Show(theirs.Value!) : null;
            if (our != their) Differs(node, $"is {our ?? "no constant"}, in C# {their ?? "no constant"}");
        }

        static string Show(Constant constant) => constant switch
        {
            bool x => Show((object)x),
            int x => Show((object)x),
            long x => Show((object)x),
            float x => Show((object)x),
            double x => Show((object)x),
            string x => Show((object)x),
            EnumConstant x => Show((object)x.Number),
        };

        static string Show(object value) => value switch
        {
            float x => BitConverter.SingleToInt32Bits(x).ToString("X8"),
            double x => BitConverter.DoubleToInt64Bits(x).ToString("X16"),
            IFormattable x => x.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString()!,
        };

        void CompareCall(ExpressionSyntax node, Span at)
        {
            var symbol = model.GetSymbolInfo(node).Symbol as IMethodSymbol;
            if (symbol == null || symbol.MethodKind is MethodKind.BuiltinOperator or MethodKind.Constructor or MethodKind.DelegateInvoke) return;
            var definition = symbol.ReducedFrom is not { } extension ? symbol : extension.TypeArguments.IsEmpty ? extension : extension.Construct([.. symbol.TypeArguments]);
            var holder = definition.ContainingType;
            if (holder.Name is "List" or "Enum" || holder.SpecialType != SpecialType.None || holder.TypeKind == Microsoft.CodeAnalysis.TypeKind.Interface) return;
            // `==` of a value: the compiler wrote it.
            if (symbol.IsImplicitlyDeclared) return;
            var their = $"{NameOf(holder)}.{Operator(definition)}{InBrackets(definition.TypeArguments)}";
            var ours = calls.GetValueOrDefault(at);
            if (ours == null || !ours.Any(our => IsKnownBetter(our, their))) Differs(node, $"calls {(ours == null ? "nothing" : string.Join(" and ", ours))}, in C# {their}");
        }

        static string Operator(IMethodSymbol method) => method.MethodKind != MethodKind.UserDefinedOperator ? method.Name : $"{SyntaxFacts.GetText(SyntaxFacts.GetOperatorKind(method.Name))}";

        void Differs(ExpressionSyntax node, string how)
        {
            var line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            var source = node.ToString().ReplaceLineEndings(" ");
            differences.Add($"line {line}: `{(source.Length > 70 ? $"{source[..70]}..." : source)}` {how}");
        }

        // C# says of an object whether it may be null here; tcs what was declared. The compiler warns where the two do not go together.
        static bool Same(string? our, string? their, ITypeSymbol? type)
        {
            if (our == null || their == null) return our == their;
            if (type is { IsValueType: false }) (our, their) = (our.TrimEnd('?'), their.TrimEnd('?'));
            return our.EndsWith('?') == their.EndsWith('?') && IsKnownBetter(our, their);
        }

        // Whether it is the same name when some of the ? are left out: C# makes a List<Bat> of a Bat? of which it knows that the Bat is there.
        static bool IsKnownBetter(string our, string their)
        {
            var at = 0;
            foreach (var letter in our)
                if (at < their.Length && their[at] == letter) at++;
                else if (letter != '?') return false;
            return at == their.Length;
        }

        // ---- Names of types, the same from both

        string NameOf(Method method, IReadOnlyList<TypeId> arguments)
        {
            var count = method.Variables.Count - method.OwnVariables;
            var holder = table.WholeNameOf(method.In);
            var name = method.Kind == Syntax.MethodKind.Operator ? method.Name.Split('(')[0] : method.Name;
            return $"{holder}{InBrackets(arguments.Take(count))}.{name}{InBrackets(arguments.Skip(count))}";
        }

        string NameOf(TypeId type) => table.Of(type) switch
        {
            Declared x => $"{table.WholeNameOf(x.Type)}{InBrackets(x.Arguments)}",
            Maybe x => $"{NameOf(x.Of)}?",
            Bind.Tuple x => $"({string.Join(", ", Enumerable.Select(x.Types, part => NameOf(part)))})",
            Callable x => $"Func<{string.Join(", ", Enumerable.Select(x.Parameters, part => NameOf(part)).Append(NameOf(x.Result)))}>",
            _ => table.Whole(type),
        };

        string InBrackets(IEnumerable<TypeId> types)
        {
            var all = string.Join(", ", types.Select(type => NameOf(type)));
            return all == "" ? "" : $"<{all}>";
        }

        static string NameOf(ITypeSymbol type)
        {
            if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } maybe) return $"{NameOf(maybe.TypeArguments[0])}?";
            var name = type switch
            {
                { SpecialType: SpecialType.System_Boolean } => "bool",
                { SpecialType: SpecialType.System_Byte } => "byte",
                { SpecialType: SpecialType.System_Int32 } => "int",
                { SpecialType: SpecialType.System_Int64 } => "long",
                { SpecialType: SpecialType.System_Single } => "float",
                { SpecialType: SpecialType.System_Double } => "double",
                { SpecialType: SpecialType.System_String } => "string",
                { SpecialType: SpecialType.System_Void } => "void",
                INamedTypeSymbol { IsTupleType: true } tuple => $"({string.Join(", ", tuple.TupleElements.Select(part => NameOf(part.Type)))})",
                INamedTypeSymbol { Name: "Func" } func => $"Func{InBrackets(func.TypeArguments)}",
                INamedTypeSymbol named => $"{(named.ContainingNamespace.IsGlobalNamespace ? "" : $"{named.ContainingNamespace.ToDisplayString()}.")}{named.Name}{InBrackets(named.TypeArguments)}",
                _ => type.Name,
            };
            return type is { IsReferenceType: true, NullableAnnotation: NullableAnnotation.Annotated } || type is ITypeParameterSymbol { NullableAnnotation: NullableAnnotation.Annotated } ? $"{name}?" : name;
        }

        static string InBrackets(IEnumerable<ITypeSymbol> types)
        {
            var all = string.Join(", ", types.Select(NameOf));
            return all == "" ? "" : $"<{all}>";
        }
    }
}
