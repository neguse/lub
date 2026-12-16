using System.Collections.Generic;

namespace Tcs;

// The syntax tree of one file: what is written, and nothing else. The parser makes it, and nothing writes to it afterwards.
// What a name means, the type of an expression and the value of a constant are in the symbol table and in the bound tree (Bound.cs).
// The records here are the definition of the tree: gen-syntaxnodes.py reads them and generates SyntaxNodes.cs (the children of each node,
// the token each node is reported at, and the check that each child's tokens are inside its parent's).
//
// Positions. First and Last are the indices of the first and the last token of a node in the TokenList of its file (SyntaxFile.Tokens), inclusive.
// A node the parser made where nothing could be read has Last = First - 1. A node is reported at the start of its First token, unless the line before
// its record says `// At: <field>`: a declaration with attributes is reported where its modifiers start (Head), a qualified type name at its last name.
// A list that can be empty is null when it is: the parser allocates no empty list.
// Text. A name, an operator and the value of a literal are kept as the text the lexer read (TokenList.Text); a node keeps no other text.

public interface Syntax
{
    int First { get; }
    int Last { get; }
}

public interface ExprSyntax : Syntax
{
}

public interface StmtSyntax : Syntax
{
}

public interface TypeSyntax : Syntax
{
}

public interface PatternSyntax : Syntax
{
}

// A namespace, a type, or a member of a type
public interface MemberSyntax : Syntax
{
}

// A part of an interpolated string: its text, or a hole
public interface InterpPartSyntax : Syntax
{
}

// A label of a switch section
public interface SwitchLabelSyntax : Syntax
{
}

// Kinds of type declarations (the Value of TypeDecl)
public static class DeclKinds
{
    public const int Class = 0;
    public const int Struct = 1;
    public const int Interface = 2;
    public const int Enum = 3;
    public const int RecordClass = 4;
    public const int RecordStruct = 5;
}

// ---- declarations ----

// The file: its using directives, its namespaces and types, and its top-level statements
public sealed record CompilationUnitSyntax(int First, int Last, List<UsingSyntax>? Usings, List<MemberSyntax>? Members, List<StmtSyntax>? Statements) : Syntax;

// `using A.B;`, `using static A.B;`, `using X = A.B;`, `global using ...`. Name is the dotted name; Alias is "" without one.
// TypeArgs: the type arguments of the name an alias names (`using L = List<int>;`)
public sealed record UsingSyntax(int First, int Last, string Alias, string Name, bool Static, bool Global, List<TypeSyntax>? TypeArgs) : Syntax;

// `namespace A.B { ... }`, or `namespace A.B;` (FileScoped)
public sealed record NamespaceSyntax(int First, int Last, string Name, bool FileScoped, List<UsingSyntax>? Usings, List<MemberSyntax>? Members) : MemberSyntax;

// `[A.B(x, y)]`: the dotted name and the argument expressions (a named argument's name is not kept)
public sealed record AttributeSyntax(int First, int Last, string Name, List<ExprSyntax>? Args) : Syntax;

// class, struct, interface, enum, record class, record struct (Kind: DeclKinds), and a delegate (Mods has Mods.Delegate; Name is "" when it could not be read).
// Members: the members, or an enum's EnumMemberSyntax. Positional: the parameter list of a record. Bases: the base types written after `:`
// At: Head
public sealed record TypeDeclSyntax(int First, int Last, int Head, int Mods, List<AttributeSyntax>? Attrs, int Kind, string Name, List<TypeParamSyntax>? TypeParams,
    ParamListSyntax? Positional, List<TypeSyntax>? Bases, List<ConstraintSyntax>? Constraints, List<MemberSyntax>? Members,
    TypeSyntax? DelegateReturn, ParamListSyntax? DelegateParams) : MemberSyntax;

// A type parameter of a type or a method; Variance is Mods.In, Mods.Out or 0
public sealed record TypeParamSyntax(int First, int Last, string Name, int Variance) : Syntax;

// `where T : A, B, class, struct, new()`: Flags has 1 (class), 2 (struct), 4 (new())
public sealed record ConstraintSyntax(int First, int Last, string Name, int Flags, List<TypeSyntax>? Types) : Syntax;

// A parenthesized parameter list (of a record or a delegate): null Params is `()`
public sealed record ParamListSyntax(int First, int Last, List<ParamSyntax>? Params) : Syntax;

public sealed record EnumMemberSyntax(int First, int Last, string Name, ExprSyntax? Value) : MemberSyntax;

// A field declaration: the type and the declarators (`int a = 1, b;`)
// At: Head
public sealed record FieldSyntax(int First, int Last, int Head, int Mods, List<AttributeSyntax>? Attrs, TypeSyntax Type, List<VarDeclaratorSyntax> Vars) : MemberSyntax;

// A declarator of a field or of a local: the name and the initializer
public sealed record VarDeclaratorSyntax(int First, int Last, string Name, ExprSyntax? Init) : Syntax;

// A property: with accessors, or expression-bodied (`T P => e;`, a Get whose body is the expression). Init is the initializer after the accessors.
// Interface: the interface an explicit implementation names (`T I.P { get; }`)
// At: Head
public sealed record PropertySyntax(int First, int Last, int Head, int Mods, TypeSyntax Type, TypeNameSyntax? Interface, string Name, AccessorSyntax? Get, AccessorSyntax? Set,
    ExprSyntax? Init, bool ExpressionBodied) : MemberSyntax;

// get, set or init, and add or remove (Keyword), from its keyword: its modifiers come before it
public sealed record AccessorSyntax(int First, int Last, int Mods, string Keyword, BodySyntax? Body) : Syntax;

// A method. Interface: the interface an explicit implementation names (`void I.M()`)
// At: Head
public sealed record MethodSyntax(int First, int Last, int Head, int Mods, List<AttributeSyntax>? Attrs, TypeSyntax Return, TypeNameSyntax? Interface, string Name,
    List<TypeParamSyntax>? TypeParams, List<ParamSyntax>? Params, List<ConstraintSyntax>? Constraints, BodySyntax? Body) : MemberSyntax;

// At: Head
public sealed record CtorSyntax(int First, int Last, int Head, int Mods, string Name, List<ParamSyntax>? Params, CtorInitSyntax? Init, BodySyntax? Body) : MemberSyntax;

// A destructor (`~C() { }`), reported at its `~`
// At: Tilde
public sealed record DestructorSyntax(int First, int Last, int Head, int Mods, int Tilde, string Name, List<ParamSyntax>? Params, BodySyntax? Body) : MemberSyntax;

// `: this(...)` or `: base(...)` (Keyword is "" when neither was written), from the `:`
public sealed record CtorInitSyntax(int First, int Last, string Keyword, List<ArgSyntax>? Args) : Syntax;

// A user-defined operator (`public static V operator +(V a, V b)`), and a conversion operator (`public static implicit operator V(int n)`), whose Op is
// `implicit` or `explicit` and whose Return is the type it converts to
// At: Head
public sealed record OperatorSyntax(int First, int Last, int Head, int Mods, TypeSyntax Return, string Op, List<ParamSyntax>? Params, BodySyntax? Body) : MemberSyntax;

// An event: `event D A = x, B;` declares each of Vars with its initial value, `event D E { add { } remove { } }` declares one, whose accessors are Add and Remove.
// Interface: the interface an explicit implementation names (`event D I.E { ... }`)
// At: Head
public sealed record EventSyntax(int First, int Last, int Head, int Mods, TypeSyntax Type, TypeNameSyntax? Interface, List<VarDeclaratorSyntax> Vars,
    AccessorSyntax? Add, AccessorSyntax? Remove) : MemberSyntax;

// An indexer (`T this[int i] { get; set; }`, and `T this[int i] => e;`, a Get whose body is the expression), reported at its `this`.
// Interface: the interface an explicit implementation names (`T I.this[int i]`)
// At: ThisToken
public sealed record IndexerSyntax(int First, int Last, int Head, int Mods, int ThisToken, TypeSyntax Type, TypeNameSyntax? Interface, List<ParamSyntax>? Params,
    AccessorSyntax? Get, AccessorSyntax? Set) : MemberSyntax;

// A parameter of a method, a constructor, an operator, a record, a delegate or a lambda (Type is null for a lambda parameter without one),
// and an element of a tuple type (Name is "" when it has none). Mods has out, ref, in, this, params, readonly
// At: Head
public sealed record ParamSyntax(int First, int Last, int Head, int Mods, List<AttributeSyntax>? Attrs, TypeSyntax? Type, string Name, ExprSyntax? Default) : Syntax;

// The body of a method, a constructor, an operator or an accessor: a block, or the expression after `=>` (Arrow). It does not have the `=>` and the `;`
// A body that is missing (neither a body nor `;` is written where it goes) has neither and no tokens: the parser reported it, and the member is not one without a body
public sealed record BodySyntax(int First, int Last, BlockSyntax? Block, ExprSyntax? Arrow) : Syntax;

// ---- types ----

// A type by name: `A`, `A<T>`, `A.B` (Qualifier is A), `global::A` (Rooted), `S::A` (Qualifier is the alias S)
// At: NameToken
public sealed record TypeNameSyntax(int First, int Last, int NameToken, string Name, TypeNameSyntax? Qualifier, List<TypeSyntax>? Args, bool Rooted) : TypeSyntax;

// int, float, string, ... and void; "?" where a type was expected and none could be read
public sealed record PredefTypeSyntax(int First, int Last, string Name) : TypeSyntax;

// `T[]`; MultiDim for `T[,]`. A multidimensional type is reported where it is written: at its first token, or at the comma of `new T[n, m]` (At)
// At: AtToken
public sealed record ArrayTypeSyntax(int First, int Last, TypeSyntax Elem, bool MultiDim, int AtToken) : TypeSyntax;

// At: Elem
public sealed record NullableTypeSyntax(int First, int Last, TypeSyntax Elem) : TypeSyntax;

// `(int a, string b)`: each element is a ParamSyntax
public sealed record TupleTypeSyntax(int First, int Last, List<ParamSyntax> Elems) : TypeSyntax;

// `T*`, the type of the variables of a fixed statement
public sealed record PointerTypeSyntax(int First, int Last, TypeSyntax Elem) : TypeSyntax;

// `ref T` and `ref readonly T` (Readonly): the type of a ref local and of what a ref return gives
public sealed record RefTypeSyntax(int First, int Last, bool Readonly, TypeSyntax Elem) : TypeSyntax;

// `scoped T`, of a local or a parameter (`scoped ref T` is scoped of a ref type)
public sealed record ScopedTypeSyntax(int First, int Last, TypeSyntax Elem) : TypeSyntax;

// ---- statements ----

public sealed record BlockSyntax(int First, int Last, List<StmtSyntax>? Stmts) : StmtSyntax;

public sealed record LocalDeclSyntax(int First, int Last, bool Const, TypeSyntax Type, List<VarDeclaratorSyntax> Vars) : StmtSyntax;

// `(a, var b, (c, d)) = e` and `var (a, b) = e` (Var): the targets are expressions, DeclPatternSyntax, DiscardPatternSyntax, and nested
// DeconstructSyntax (which have no Value)
public sealed record DeconstructSyntax(int First, int Last, bool Var, List<Syntax>? Targets, ExprSyntax? Value) : StmtSyntax;

public sealed record ExprStmtSyntax(int First, int Last, ExprSyntax Expr) : StmtSyntax;

public sealed record IfSyntax(int First, int Last, ExprSyntax Cond, StmtSyntax Then, StmtSyntax? Else) : StmtSyntax;

public sealed record WhileSyntax(int First, int Last, ExprSyntax Cond, StmtSyntax Body) : StmtSyntax;

public sealed record DoSyntax(int First, int Last, StmtSyntax Body, ExprSyntax Cond) : StmtSyntax;

// Init: a LocalDeclSyntax, or ExprStmtSyntax of each expression
public sealed record ForSyntax(int First, int Last, List<StmtSyntax>? Init, ExprSyntax? Cond, List<ExprSyntax>? Updates, StmtSyntax Body) : StmtSyntax;

// `foreach (T x in e)`; `foreach (var (a, b) in e)` (Var, Targets) and `foreach ((int a, int b) in e)` (Targets). Await: `await foreach`, which enumerates asynchronously
public sealed record ForeachSyntax(int First, int Last, TypeSyntax? Type, string Name, bool Var, List<TargetSyntax>? Targets, ExprSyntax Collection, StmtSyntax Body, bool Await) : StmtSyntax;

// A name a foreach deconstructs into, with its type when one is written
public sealed record TargetSyntax(int First, int Last, TypeSyntax? Type, string Name) : Syntax;

public sealed record BreakSyntax(int First, int Last) : StmtSyntax;

public sealed record ContinueSyntax(int First, int Last) : StmtSyntax;

public sealed record ReturnSyntax(int First, int Last, ExprSyntax? Value) : StmtSyntax;

public sealed record SwitchSyntax(int First, int Last, ExprSyntax Value, List<SwitchSectionSyntax>? Sections) : StmtSyntax;

public sealed record SwitchSectionSyntax(int First, int Last, List<SwitchLabelSyntax> Labels, List<StmtSyntax>? Stmts) : Syntax;

public sealed record CaseLabelSyntax(int First, int Last, PatternSyntax Pattern, ExprSyntax? When) : SwitchLabelSyntax;

public sealed record DefaultLabelSyntax(int First, int Last) : SwitchLabelSyntax;

public sealed record EmptySyntax(int First, int Last) : StmtSyntax;

// `goto L;` (Label), `goto case e;` (Case) and `goto default;` (neither)
public sealed record GotoSyntax(int First, int Last, string Label, ExprSyntax? Case) : StmtSyntax;

// `L: s`. A label right before the end of its block labels an EmptySyntax that has no tokens
public sealed record LabeledSyntax(int First, int Last, string Label, StmtSyntax Stmt) : StmtSyntax;

// `try { } catch (T x) when (e) { } finally { }`
public sealed record TrySyntax(int First, int Last, BlockSyntax Block, List<CatchSyntax>? Catches, BlockSyntax? Finally) : StmtSyntax;

// `catch`, `catch (T)` and `catch (T x)` (Name is "" without a variable), with the filter `when (e)`
public sealed record CatchSyntax(int First, int Last, TypeSyntax? Type, string Name, ExprSyntax? Filter, BlockSyntax Block) : Syntax;

// `throw e;`, and `throw;` (Value null)
public sealed record ThrowSyntax(int First, int Last, ExprSyntax? Value) : StmtSyntax;

// `lock (e) s`
public sealed record LockSyntax(int First, int Last, ExprSyntax Value, StmtSyntax Body) : StmtSyntax;

// `using (T x = e) s` and `using (e) s`, and the declaration `using T x = e;`, which has no Body: Decl is the local declaration, Value the expression.
// Await: `await using`, which disposes asynchronously
public sealed record UsingStmtSyntax(int First, int Last, bool Await, LocalDeclSyntax? Decl, ExprSyntax? Value, StmtSyntax? Body) : StmtSyntax;

// `fixed (T* p = e) s`
public sealed record FixedSyntax(int First, int Last, LocalDeclSyntax Decl, StmtSyntax Body) : StmtSyntax;

// `unsafe { }`
public sealed record UnsafeSyntax(int First, int Last, BlockSyntax Block) : StmtSyntax;

// `checked { }` (Checked) and `unchecked { }`
public sealed record CheckedBlockSyntax(int First, int Last, bool Checked, BlockSyntax Block) : StmtSyntax;

// `yield return e;`, and `yield break;` (Break)
public sealed record YieldSyntax(int First, int Last, bool Break, ExprSyntax? Value) : StmtSyntax;

// A local function, reported at its name
// At: NameToken
public sealed record LocalFunctionSyntax(int First, int Last, int NameToken, MethodSyntax Function) : StmtSyntax;

// An expression the parser could not read, which it reported: a missing operand or argument, a token that starts no expression, a creation without its type
public sealed record MissingSyntax(int First, int Last) : ExprSyntax;

// ---- expressions ----

// Text: the digits without '_', with the suffix
public sealed record IntLiteralSyntax(int First, int Last, string Text) : ExprSyntax;

public sealed record FloatLiteralSyntax(int First, int Last, string Text) : ExprSyntax;

public sealed record StringLiteralSyntax(int First, int Last, string Value) : ExprSyntax;

public sealed record CharLiteralSyntax(int First, int Last, int Value) : ExprSyntax;

public sealed record BoolLiteralSyntax(int First, int Last, bool Value) : ExprSyntax;

public sealed record NullLiteralSyntax(int First, int Last) : ExprSyntax;

// `default` and `default(T)`
public sealed record DefaultSyntax(int First, int Last, TypeSyntax? Type) : ExprSyntax;

// `$"..."`: its text and its holes
public sealed record InterpolatedSyntax(int First, int Last, List<InterpPartSyntax>? Parts) : ExprSyntax;

public sealed record InterpTextSyntax(int First, int Last, string Value) : InterpPartSyntax;

// `{e,align:format}`, from its opening braces; it is reported where they end (SyntaxFile.Pos). Format is "" when there is none
public sealed record InterpHoleSyntax(int First, int Last, ExprSyntax Expr, ExprSyntax? Align, string Format) : InterpPartSyntax;

// A simple name, with the type arguments written after it. Predef: a predefined type's keyword in an expression (`int.Parse`)
public sealed record NameSyntax(int First, int Last, string Name, List<TypeSyntax>? TypeArgs, bool Predef) : ExprSyntax;

// `e.Name`, `e?.Name` (Conditional)
public sealed record MemberAccessSyntax(int First, int Last, ExprSyntax Receiver, string Name, List<TypeSyntax>? TypeArgs, bool Conditional) : ExprSyntax;

public sealed record CallSyntax(int First, int Last, ExprSyntax Callee, List<ArgSyntax>? Args) : ExprSyntax;

// An argument: an expression, or for `out` a DeclPatternSyntax (`out var x`, `out int x`) or a DiscardPatternSyntax. Mods: Mods.Out, Mods.Ref, Mods.In.
// Name: the name of a named argument (`count: 5`, from the name), or ""
public sealed record ArgSyntax(int First, int Last, string Name, int Mods, Syntax Value) : Syntax;

// `e[i]`, `e?[i]` (Conditional)
public sealed record IndexSyntax(int First, int Last, ExprSyntax Receiver, List<ExprSyntax> Indices, bool Conditional) : ExprSyntax;

// `new T(args) { init }`, `new(args)` (Type null), `new T { init }` (no Parens)
public sealed record NewSyntax(int First, int Last, TypeSyntax? Type, List<ArgSyntax>? Args, ExprSyntax? Init, bool Parens) : ExprSyntax;

// `new { A = 1, x.B }`, reported at its brace: each member is a MemberInitSyntax or the expression whose name it takes
// At: Brace
public sealed record AnonymousObjectSyntax(int First, int Last, int Brace, List<Syntax>? Members) : ExprSyntax;

// `stackalloc T[n] { ... }`, `stackalloc[] { ... }` (Elem null)
public sealed record StackallocSyntax(int First, int Last, TypeSyntax? Elem, ExprSyntax? Length, ArrayInitSyntax? Init) : ExprSyntax;

// `new T[n]`, `new T[] { ... }`, `new[] { ... }` (Elem null)
public sealed record NewArraySyntax(int First, int Last, TypeSyntax? Elem, ExprSyntax? Length, ArrayInitSyntax? Init) : ExprSyntax;

// `{ a, b }` of an array, and the `{ k, v }` of one Add of a collection initializer
public sealed record ArrayInitSyntax(int First, int Last, List<ExprSyntax>? Elems) : ExprSyntax;

// `{ X = 1, [k] = v }`: MemberInitSyntax and IndexInitSyntax
public sealed record ObjectInitSyntax(int First, int Last, List<Syntax>? Members) : ExprSyntax;

public sealed record MemberInitSyntax(int First, int Last, string Name, ExprSyntax Value) : Syntax;

public sealed record IndexInitSyntax(int First, int Last, ExprSyntax Key, ExprSyntax Value) : Syntax;

// `{ a, b, { k, v } }`
public sealed record CollectionInitSyntax(int First, int Last, List<ExprSyntax>? Elems) : ExprSyntax;

// `[a, b]`
public sealed record CollectionExprSyntax(int First, int Last, List<ExprSyntax>? Elems) : ExprSyntax;

// `..e`, an element of a collection expression
public sealed record SpreadSyntax(int First, int Last, ExprSyntax Value) : ExprSyntax;

// `-e`, `+e`, `!e`, `~e`, and `^e` (from the end), `&e` (an address), `*e` (what a pointer points at)
public sealed record UnarySyntax(int First, int Last, string Op, ExprSyntax Operand) : ExprSyntax;

// `a..b`, `..b`, `a..` and `..`, reported at its operator
// At: OpToken
public sealed record RangeSyntax(int First, int Last, ExprSyntax? Left, int OpToken, ExprSyntax? Right) : ExprSyntax;

// `++e`, `--e`
public sealed record PrefixSyntax(int First, int Last, string Op, ExprSyntax Operand) : ExprSyntax;

// `e++`, `e--`
public sealed record PostfixSyntax(int First, int Last, string Op, ExprSyntax Operand) : ExprSyntax;

public sealed record BinarySyntax(int First, int Last, string Op, ExprSyntax Left, ExprSyntax Right) : ExprSyntax;

// `=`, and the compound assignments
public sealed record AssignSyntax(int First, int Last, string Op, ExprSyntax Target, ExprSyntax Value) : ExprSyntax;

public sealed record ConditionalSyntax(int First, int Last, ExprSyntax Cond, ExprSyntax WhenTrue, ExprSyntax WhenFalse) : ExprSyntax;

// `e is pattern`; TypeTest for a type alone outside parentheses (`x is T`)
public sealed record IsSyntax(int First, int Last, ExprSyntax Value, PatternSyntax Pattern, bool TypeTest) : ExprSyntax;

public sealed record AsSyntax(int First, int Last, ExprSyntax Value, TypeSyntax Type) : ExprSyntax;

public sealed record CastSyntax(int First, int Last, TypeSyntax Type, ExprSyntax Value) : ExprSyntax;

// A lambda: its body is an expression or a block
public sealed record LambdaSyntax(int First, int Last, bool Static, List<ParamSyntax>? Params, ExprSyntax? Expr, BlockSyntax? Block) : ExprSyntax;

public sealed record ThisSyntax(int First, int Last) : ExprSyntax;

public sealed record BaseSyntax(int First, int Last) : ExprSyntax;

public sealed record SwitchExprSyntax(int First, int Last, ExprSyntax Value, List<SwitchArmSyntax>? Arms) : ExprSyntax;

public sealed record SwitchArmSyntax(int First, int Last, PatternSyntax Pattern, ExprSyntax? When, ExprSyntax Value) : Syntax;

// `(a, b)`, `(x: a, b)`: Names has an element's name, or ""
public sealed record TupleSyntax(int First, int Last, List<ExprSyntax> Elems, List<string> Names) : ExprSyntax;

public sealed record ParenSyntax(int First, int Last, ExprSyntax Inner) : ExprSyntax;

// `e with { ... }`
public sealed record WithSyntax(int First, int Last, ExprSyntax Value, ExprSyntax Init) : ExprSyntax;

public sealed record TypeofSyntax(int First, int Last, TypeSyntax Type) : ExprSyntax;

public sealed record SizeofSyntax(int First, int Last, TypeSyntax Type) : ExprSyntax;

// `delegate (int x) { }`, and `delegate { }` (Params null)
public sealed record AnonymousMethodSyntax(int First, int Last, ParamListSyntax? Params, BlockSyntax Block) : ExprSyntax;

// `throw e` as an expression
public sealed record ThrowExprSyntax(int First, int Last, ExprSyntax Value) : ExprSyntax;

// `ref e`, which a ref local, a ref return and a ref assignment take
public sealed record RefExprSyntax(int First, int Last, ExprSyntax Value) : ExprSyntax;

// `from x in xs where ... select ...`: its clauses in order
public sealed record QuerySyntax(int First, int Last, List<QueryClauseSyntax> Clauses) : ExprSyntax;

// A clause of a query, from its keyword: `from T x in e`, `let x = e`, `where e`, `join T x in e on e equals e into y`, `orderby e ascending, e`, `select e`,
// `group e by e`, `into x`. Name is the variable it declares ("" for none), Into the name after `into` of a join ("" for none), Exprs its expressions in order
public sealed record QueryClauseSyntax(int First, int Last, string Keyword, TypeSyntax? Type, string Name, List<ExprSyntax>? Exprs, string Into) : Syntax;

// `await e`
public sealed record AwaitSyntax(int First, int Last, ExprSyntax Operand) : ExprSyntax;

// `checked(e)` (Checked) and `unchecked(e)`
public sealed record CheckedSyntax(int First, int Last, bool Checked, ExprSyntax Inner) : ExprSyntax;

// ---- patterns ----

public sealed record ConstPatternSyntax(int First, int Last, ExprSyntax Value) : PatternSyntax;

// A type, or a constant written as a name: `case Color.Red:` reads as a type until binding finds no type of that name. Value is the same tokens read as
// the expression of a constant (null when the type is not a name), without `global::`
// At: Type
public sealed record TypePatternSyntax(int First, int Last, TypeSyntax Type, ExprSyntax? Value) : PatternSyntax;

// `T x`, `var x` (the type is the name var). Also a target of a deconstruction and an `out` argument, which are reported at their first token,
// where a pattern is reported where its type is
// At: AtToken
public sealed record DeclPatternSyntax(int First, int Last, int AtToken, TypeSyntax Type, string Name) : PatternSyntax;

// `var x` as a pattern
public sealed record VarPatternSyntax(int First, int Last, string Name) : PatternSyntax;

public sealed record DiscardPatternSyntax(int First, int Last) : PatternSyntax;

// A tuple pattern `(p, Name: q)`, or a list pattern `[p, .. q]` (List): their subpatterns (a slice is its pattern, or a discard).
// Elements the parser could not read as patterns are skipped, and the pattern has none of them
public sealed record ElementsPatternSyntax(int First, int Last, bool List, List<PatternSyntax>? Elems) : PatternSyntax;

// `< e`, `<= e`, `> e`, `>= e`
public sealed record RelPatternSyntax(int First, int Last, string Op, ExprSyntax Value) : PatternSyntax;

public sealed record NotPatternSyntax(int First, int Last, PatternSyntax Inner) : PatternSyntax;

// At: Left
public sealed record AndPatternSyntax(int First, int Last, PatternSyntax Left, PatternSyntax Right) : PatternSyntax;

// At: Left
public sealed record OrPatternSyntax(int First, int Last, PatternSyntax Left, PatternSyntax Right) : PatternSyntax;

// `T { A: p, B.C: q } x`: Type null without a type, Name "" without a designation
// At: Type
public sealed record PropertyPatternSyntax(int First, int Last, TypeSyntax? Type, List<SubpatternSyntax>? Subs, string Name) : PatternSyntax;

// `A: p`, `B.C: q` (Name is the dotted name)
public sealed record SubpatternSyntax(int First, int Last, string Name, PatternSyntax Pattern) : Syntax;

// One parsed file: its tokens and its tree. Parser.Parse makes it from the text of the source alone, and nothing writes to it afterwards.
//
// Hashes. The signature of a declaration and each body have a hash of their tokens: of the kind and the text as written of each token, in order,
// without trivia and without positions, so an edit of whitespace or comments changes none of them. Whitespace is not trivia between `>` and `>` or `>=`
// and between `?` and `[`: the parser joins adjacent ones into one operator, so a `>` or a `?` that touches such a next token is hashed as joined.
// The tokens of a declaration's signature (SigHash) are its tokens without those of its bodies and of the declarations inside it.
// Constant initializers, default parameter values, enum member values, attribute arguments and a constructor's `: this(...)` are signature tokens.
// The bodies are the bodies of methods, constructors, operators and accessors (BodySyntax), field and property initializers, and the top-level statements.
// The hashes are computed when asked: hashing every token of a compile costs more than the parse.
public sealed class SyntaxFile
{
    // The seed of the hashes: the version of what they hash. Change it when that changes
    private const int HashFormat = 1;

    public readonly SourceFile Source;
    public readonly TokenList Tokens;
    public readonly CompilationUnitSyntax Root;
    // Every declaration (MemberSyntax: namespaces, types, members, enum members) in pre-order: what a position of a declaration indexes
    public readonly List<MemberSyntax> Decls = new List<MemberSyntax>();
    // Malformed text, and what the lexer's tables do not have (directives, the values of literals)
    public readonly List<Diagnostic> Diagnostics;

    public SyntaxFile(SourceFile source, TokenList tokens, CompilationUnitSyntax root, List<Diagnostic> diagnostics)
    {
        Source = source;
        Tokens = tokens;
        Root = root;
        Diagnostics = diagnostics;
        AddDecls(root.Members);
    }

    private void AddDecls(List<MemberSyntax>? members)
    {
        if (members == null) return;
        foreach (var m in members)
        {
            Decls.Add(m);
            AddDecls(Inner(m));
        }
    }

    // The declarations written inside d (null: none)
    private static List<MemberSyntax>? Inner(MemberSyntax d)
    {
        if (d is NamespaceSyntax n) return n.Members;
        if (d is TypeDeclSyntax t) return t.Members;
        return null;
    }

    // The ordinal in Decls of the declaration that follows d (at ordinal) and every declaration inside it.
    // A walk over a list of declarations finds the ordinal of each with it, as Decls is in pre-order
    public static int After(MemberSyntax d, int ordinal)
    {
        int next = ordinal + 1;
        var inner = Inner(d);
        if (inner == null) return next;
        foreach (var m in inner) next = After(m, next);
        return next;
    }

    // The hash of the signature of a declaration
    public Hash128 SigHash(MemberSyntax d)
    {
        var h = new Hasher(HashFormat);
        HashRange(h, d.First, d.Last, Excluded(d));
        return h.Finish();
    }

    // The hash of a body: a BodySyntax, or the initializer of a field or a property
    public Hash128 BodyHash(Syntax body)
    {
        var h = new Hasher(HashFormat);
        HashRange(h, body.First, body.Last, null);
        return h.Finish();
    }

    // The hash of the top-level statements of the file, as one body
    public Hash128 StatementsHash()
    {
        var h = new Hasher(HashFormat);
        if (Root.Statements != null)
        {
            foreach (var st in Root.Statements) HashRange(h, st.First, st.Last, null);
        }
        return h.Finish();
    }

    // The hash of every signature of the file: the tokens outside every declaration and body (the using directives), then the signature of each declaration in Decls order
    public Hash128 SignatureHash()
    {
        var h = new Hasher(HashFormat);
        var outside = new List<Syntax>();
        if (Root.Members != null)
        {
            foreach (var m in Root.Members) outside.Add(m);
        }
        if (Root.Statements != null)
        {
            foreach (var st in Root.Statements) outside.Add(st);
        }
        HashRange(h, Root.First, Root.Last, outside);
        foreach (var d in Decls) h.Hash(SigHash(d));
        return h.Finish();
    }

    // Whether a and b have the same signatures as Declare and the constants pass read them: the same declarations in the same order, each with the same signature
    // tokens (SameToken; a declaration's tokens without those of its bodies and of the declarations inside it), the same tokens outside every declaration and body
    // (the using directives), and the same nullable context (which the constants pass reads). The trivia between the tokens is not compared, and a directive counts
    // by the tokens it gives: #define and #if decide which tokens there are. When they are the same, the declarations are the same in number and order, and the
    // ordinal of each signature token is the same
    public static bool SameSignatures(SyntaxFile a, SyntaxFile b)
    {
        if (a.Decls.Count != b.Decls.Count || a.NullableEnabled != b.NullableEnabled) return false;
        var ra = a.SignatureRuns();
        var rb = b.SignatureRuns();
        if (ra.Count != rb.Count) return false;
        for (int i = 0; i < ra.Count; i += 2)
        {
            // Where the runs of one declaration start
            if (ra[i] < 0 || rb[i] < 0)
            {
                if (ra[i] != rb[i]) return false;
                continue;
            }
            if (!SameTokens(a, ra[i], ra[i + 1], b, rb[i], rb[i + 1])) return false;
        }
        return true;
    }

    // Whether the tokens first to last of a are the tokens bFirst to bLast of b, one for one (SameToken)
    public static bool SameTokens(SyntaxFile a, int first, int last, SyntaxFile b, int bFirst, int bLast)
    {
        if (last - first != bLast - bFirst) return false;
        for (int k = 0; k <= last - first; k++)
        {
            if (!a.SameToken(first + k, b, bFirst + k)) return false;
        }
        return true;
    }

    // Whether token i of this parse is token j of other as the parser gave it and the layers after it read it: its kind, its text, its bytes as written
    // (a verbatim name's @), and whether it touches a next token the parser joins it with into one operator (Joins). What lies between tokens (whitespace,
    // comments, directives, the branch of #if not taken) is not compared: it is no token
    public bool SameToken(int i, SyntaxFile other, int j)
    {
        var t = Tokens;
        var u = other.Tokens;
        if (t.Kind[i] != u.Kind[j] || t.Text[i] != u.Text[j]) return false;
        int start = t.Start[i];
        int n = t.End[i] - start;
        int otherStart = u.Start[j];
        if (u.End[j] - otherStart != n) return false;
        var a = Source.Bytes;
        var b = other.Source.Bytes;
        for (int k = 0; k < n; k++)
        {
            if (a[start + k] != b[otherStart + k]) return false;
        }
        return Joins(i) == other.Joins(j);
    }

    // The signature tokens, as runs (first and last token) of tokens with nothing the signature leaves out between them: those outside every declaration,
    // then those of each declaration in Decls order, each declaration's after a (-1, -1)
    private List<int> SignatureRuns()
    {
        var runs = new List<int>();
        var outside = new List<Syntax>();
        if (Root.Members != null)
        {
            foreach (var m in Root.Members) outside.Add(m);
        }
        if (Root.Statements != null)
        {
            foreach (var st in Root.Statements) outside.Add(st);
        }
        Runs(Root.First, Root.Last, outside, runs);
        foreach (var d in Decls)
        {
            runs.Add(-1);
            runs.Add(-1);
            Runs(d.First, d.Last, Excluded(d), runs);
        }
        return runs;
    }

    // Adds the runs of the tokens first to last without the tokens of the nodes of skip (inside the range, not overlapping)
    private void Runs(int first, int last, List<Syntax> skip, List<int> runs)
    {
        var sorted = new List<Syntax>();
        foreach (var x in skip)
        {
            if (x.Last < x.First) continue;
            int at = sorted.Count;
            while (at > 0 && sorted[at - 1].First > x.First) at--;
            sorted.Insert(at, x);
        }
        int k = 0;
        int i = first;
        int start = -1;
        while (i <= last)
        {
            if (k < sorted.Count && sorted[k].First == i)
            {
                if (start >= 0)
                {
                    runs.Add(start);
                    runs.Add(i - 1);
                    start = -1;
                }
                i = sorted[k].Last + 1;
                k++;
                continue;
            }
            if (start < 0) start = i;
            i++;
        }
        if (start >= 0)
        {
            runs.Add(start);
            runs.Add(last);
        }
    }

    // The bodies of a declaration: each is hashed by BodyHash, and its tokens are not in the declaration's signature
    public List<Syntax> Bodies(MemberSyntax d)
    {
        var r = new List<Syntax>();
        if (d is MethodSyntax m && m.Body != null) r.Add(m.Body);
        else if (d is CtorSyntax c && c.Body != null) r.Add(c.Body);
        else if (d is OperatorSyntax o && o.Body != null) r.Add(o.Body);
        else if (d is DestructorSyntax x && x.Body != null) r.Add(x.Body);
        else if (d is EventSyntax ev)
        {
            foreach (var v in ev.Vars)
            {
                if (v.Init != null) r.Add(v.Init);
            }
            if (ev.Add != null && ev.Add.Body != null) r.Add(ev.Add.Body);
            if (ev.Remove != null && ev.Remove.Body != null) r.Add(ev.Remove.Body);
        }
        else if (d is IndexerSyntax ix)
        {
            if (ix.Get != null && ix.Get.Body != null) r.Add(ix.Get.Body);
            if (ix.Set != null && ix.Set.Body != null) r.Add(ix.Set.Body);
        }
        else if (d is PropertySyntax p)
        {
            if (p.Get != null && p.Get.Body != null) r.Add(p.Get.Body);
            if (p.Set != null && p.Set.Body != null) r.Add(p.Set.Body);
            if (p.Init != null) r.Add(p.Init);
        }
        else if (d is FieldSyntax f && (f.Mods & Mods.Const) == 0)
        {
            foreach (var v in f.Vars)
            {
                if (v.Init != null) r.Add(v.Init);
            }
        }
        return r;
    }

    // The tokens of the bodies of the file (Bodies of every declaration, and the top-level statements), as first and last token of each, in token order.
    // Every other token is a signature token (SignatureTokens)
    public List<int> BodyRanges()
    {
        var bodies = new List<Syntax>();
        foreach (var d in Decls)
        {
            foreach (var b in Bodies(d)) bodies.Add(b);
        }
        if (Root.Statements != null)
        {
            foreach (var st in Root.Statements) bodies.Add(st);
        }
        var sorted = new List<Syntax>();
        foreach (var x in bodies)
        {
            if (x.Last < x.First) continue;
            int at = sorted.Count;
            while (at > 0 && sorted[at - 1].First > x.First) at--;
            sorted.Insert(at, x);
        }
        var r = new List<int>();
        foreach (var x in sorted)
        {
            r.Add(x.First);
            r.Add(x.Last);
        }
        return r;
    }

    // The parts of a declaration that its signature leaves out, in source order: its bodies and the declarations inside it
    private List<Syntax> Excluded(MemberSyntax d)
    {
        var inner = Inner(d);
        var r = Bodies(d);
        if (inner != null)
        {
            foreach (var m in inner) r.Add(m);
        }
        return r;
    }

    // Hashes the tokens first to last, without the tokens of the nodes of skip (which are inside the range and do not overlap)
    private void HashRange(Hasher h, int first, int last, List<Syntax>? skip)
    {
        var sorted = new List<Syntax>();
        if (skip != null)
        {
            foreach (var x in skip)
            {
                if (x.Last < x.First) continue;
                int at = sorted.Count;
                while (at > 0 && sorted[at - 1].First > x.First) at--;
                sorted.Insert(at, x);
            }
        }
        int k = 0;
        int i = first;
        while (i <= last)
        {
            if (k < sorted.Count && sorted[k].First == i)
            {
                i = sorted[k].Last + 1;
                k++;
                continue;
            }
            HashToken(h, i);
            i++;
        }
    }

    private void HashToken(Hasher h, int i)
    {
        h.Int((int)Tokens.Kind[i]);
        int start = Tokens.Start[i];
        int end = Tokens.End[i];
        h.Int(end - start);
        var b = Source.Bytes;
        for (int p = start; p < end; p++) h.Byte(b[p]);
        if (Joins(i)) h.Int(1);
    }

    // Whether token i is a `>` the parser joins with the `>` or `>=` right after it, or a `?` it joins with the `[` right after it
    private bool Joins(int i)
    {
        int next = i + 1;
        if (Tokens.Kind[i] != TokenKind.Punct || next >= Tokens.Count || Tokens.Kind[next] != TokenKind.Punct || Tokens.SpaceBefore(next)) return false;
        if (Tokens.Text[i] == ">") return Tokens.Text[next] == ">" || Tokens.Text[next] == ">=";
        return Tokens.Text[i] == "?" && Tokens.Text[next] == "[";
    }

    // `#nullable enable` is written in the file
    public bool NullableEnabled => Tokens.NullableEnabled;

    // The byte offset a node is reported at: the start of its token (SyntaxNodes.At), and for a hole of an interpolated string where its braces end
    public int Pos(Syntax n)
    {
        int at = SyntaxNodes.At(n);
        return (n is InterpHoleSyntax) ? Tokens.End[at] : Tokens.Start[at];
    }

    // The byte offset where a node ends: the end of its last token (of the token before it when it has none)
    public int End(Syntax n) => n.Last >= 0 ? Tokens.End[n.Last] : Pos(n);

    // The text of a node as written, from where it is reported to its end
    public string Text(Syntax n) => Source.Slice(Pos(n), End(n));

    // Whether a name is written as a verbatim identifier (`@name`). Its text is the same either way; only a rule that depends on how the name is spelled reads this
    public bool Verbatim(NameSyntax n) => Source.Bytes[Tokens.Start[n.First]] == '@';

    // What a simple name of an expression is qualified with: `global` for `global::N`, the alias A for `A::N` (the parser reads the name alone and refuses an alias), "" for none
    public string AliasQualifier(NameSyntax n) => n.First >= 2 && Tokens.Kind[n.First - 1] == TokenKind.Punct && Tokens.Text[n.First - 1] == "::" ? Tokens.Text[n.First - 2] : "";

    // Whether the null-forgiving `x!` is written right after the expression. It has no runtime meaning; it is kept for the C# rules on where `!` may be written.
    // It follows a primary or a postfix expression: after an operator's expression, the `!` is its last operand's
    public bool NullForgiving(Syntax e)
    {
        if (e is UnarySyntax || e is PrefixSyntax || e is CastSyntax || e is BinarySyntax || e is AssignSyntax || e is ConditionalSyntax || e is IsSyntax
            || e is AsSyntax || e is LambdaSyntax) return false;
        int next = e.Last + 1;
        return e.Last >= e.First && next < Tokens.Count && Tokens.Kind[next] == TokenKind.Punct && Tokens.Text[next] == "!";
    }

    // The expression that carries the null-forgiving `!` of e, looking through parentheses (`(x!)`), or null if there is none
    public Syntax? NullForgivingNode(Syntax e)
    {
        var n = e;
        while (!NullForgiving(n))
        {
            if (n is ParenSyntax p) n = p.Inner;
            else return null;
        }
        return n;
    }
}

// The signature tokens of one parse: the tokens outside every body, counted in order. While the signature text of a file is the same, its k-th signature token is
// the same token in every parse of it, whatever its bodies are, so a position Declare reports is kept as a signature token (AnchorKind.Signature).
// Made from a SyntaxFile on demand, and kept by whoever asks (the parse keeps nothing it computes after it is made)
public sealed class SignatureTokens
{
    private readonly SyntaxFile _file;
    // The first and last token of each body, in token order
    private readonly List<int> _bodies;

    public SignatureTokens(SyntaxFile file)
    {
        _file = file;
        _bodies = file.BodyRanges();
    }

    /// <summary>token が signature の token の何番目か。body の token は -1。</summary>
    public int Ordinal(int token)
    {
        int before = 0;
        for (int i = 0; i < _bodies.Count; i += 2)
        {
            if (_bodies[i] > token) break;
            if (_bodies[i + 1] >= token) return -1;
            before += _bodies[i + 1] - _bodies[i] + 1;
        }
        return token - before;
    }

    // The token that is the ordinal-th signature token
    public int Token(int ordinal)
    {
        int token = ordinal;
        for (int i = 0; i < _bodies.Count; i += 2)
        {
            if (_bodies[i] > token) break;
            token += _bodies[i + 1] - _bodies[i] + 1;
        }
        return token;
    }
}

// The constraints a declaration writes on its type parameters (`where T : ...`), read as those of each parameter.
// As C# does, the clauses of a name go to the last type parameter of that name
public static class Constraints
{
    // class (1), struct (2) and new() (4) written on the type parameter at index i
    public static int Flags(List<TypeParamSyntax>? typeParams, List<ConstraintSyntax>? constraints, int i)
    {
        int flags = 0;
        if (constraints == null || !IsLastOfName(typeParams!, i)) return 0;
        foreach (var c in constraints)
        {
            if (c.Name == typeParams![i].Name) flags |= c.Flags;
        }
        return flags;
    }

    // The constraint types written on the type parameter at index i, in the order written (null when none)
    public static List<TypeSyntax>? Types(List<TypeParamSyntax>? typeParams, List<ConstraintSyntax>? constraints, int i)
    {
        List<TypeSyntax>? types = null;
        if (constraints == null || !IsLastOfName(typeParams!, i)) return null;
        foreach (var c in constraints)
        {
            if (c.Name != typeParams![i].Name || c.Types == null) continue;
            if (types == null) types = new List<TypeSyntax>();
            foreach (var t in c.Types) types.Add(t);
        }
        return types;
    }

    private static bool IsLastOfName(List<TypeParamSyntax> typeParams, int i)
    {
        for (int j = i + 1; j < typeParams.Count; j++)
        {
            if (typeParams[j].Name == typeParams[i].Name) return false;
        }
        return true;
    }
}
