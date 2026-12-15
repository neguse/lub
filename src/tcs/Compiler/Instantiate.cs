using System.Collections.Generic;

namespace Tcs;

// The instantiate pass: every generic type and method is bound once, with its type parameters open, and each body is lowered once for each instance it is
// the body of (Assemble.cs says which exist and makes them). This pass substitutes the type arguments of the instance into the bound tree, and names
// the closed instances assemble made. Nothing here reads syntax, looks a name up or resolves an overload, and nothing is refused: what has no form for
// a type argument was refused by assemble, and the program is not lowered then.
//
// What depends on the type argument in a body, and how substitution gives it its form. The binder decides on the open body what C# decides there:
// the overload a call names, the operator, the conversions that exist. Those stay as bound. What C# leaves to the type argument is in the tree as a node on a type parameter,
// and is given its form for the argument here:
//   - the default value (BoundDefault of T): the literal of the argument (0, false, null), or the default value of a struct;
//   - `new T()` (BoundNew of T with no constructor): a new object by the constructor with no parameter, or the default value of a struct;
//   - the text of a value of T (HeldToText on T): the text conversion of the argument, or the call of the ToString() it declares;
//   - a conversion from or to T (to object, to an interface, a cast): the conversion between the closed types (a box, a reference, an unbox, a cast, or nothing);
//   - a member called or read on a value of T (a member of an interface T is limited to): the member of the argument that implements it;
//   - `==` and `!=` between two values of T (C# allows them for `where T : class`): the identity of the two objects, whatever the argument declares;
//   - a tuple (BoundTuple, an element): the constructor and the fields of the closed ValueTuple struct.
// Everything else that depends on a type reads the type where it is used (which values are copied, how a pattern tests, what a collection holds, a lifted operator):
// those passes run on the closed tree, after this one, and see only closed types.
//
// A body that names no generic is not built again: every part of a tree is the part itself when nothing in it changes.

// The bound tree of one body with the type arguments of an instance substituted (typeArgs: those of the type the body is a member of, methodArgs: those of the generic method
// it is the body of; each null when there is none), and with every generic it names replaced by its closed instance. A body that is not of a generic is given the same way
// with no type argument: what it names is closed. See the comment at the top of the file for what is decided here.
public sealed class Instantiator : TempSource
{
    private readonly Instances _instances;
    private readonly List<TypeSym>? _typeArgs;
    private readonly List<TypeSym>? _methodArgs;
    private readonly bool _substitutes;
    // The locals of the body whose type changes, and what stands for each in the closed body
    private Dictionary<LocalSym, LocalSym>? _locals;
    // The types substituted so far
    private Dictionary<TypeSym, TypeSym>? _substituted;
    private int _temps;
    // What has no form here though assemble let the program through: a bug of the compiler (assemble decides the same with the same tables)
    public readonly List<string> Broken = new List<string>();

    // temps is how many temporaries the builder made in the open body
    public Instantiator(Instances instances, List<TypeSym>? typeArgs, List<TypeSym>? methodArgs, int temps)
    {
        _temps = temps;
        _instances = instances;
        _typeArgs = typeArgs;
        _methodArgs = methodArgs;
        _substitutes = typeArgs != null || methodArgs != null;
    }

    public BoundBlock Body(BoundBlock body)
    {
        return Block(body);
    }

    public BoundExpr Value(BoundExpr value)
    {
        return Expr(value);
    }

    public TypeSym Type(TypeSym t)
    {
        if (t.Args == null && t.Ret == null && t.Kind != TypeKind.TypeParam) return t;
        if (!_substitutes) return _instances.Close(t);
        if (_substituted == null) _substituted = new Dictionary<TypeSym, TypeSym>();
        TypeSym? r;
        if (_substituted.TryGetValue(t, out r)) return r;
        r = _instances.Apply(t, _typeArgs, _methodArgs);
        _substituted[t] = r;
        return r;
    }

    private List<TypeSym> Types(List<TypeSym> list)
    {
        var r = new List<TypeSym>();
        foreach (var t in list) r.Add(Type(t));
        return r;
    }

    public LocalSym Local(LocalSym l)
    {
        var t = Type(l.Type);
        if (t == l.Type) return l;
        if (_locals == null) _locals = new Dictionary<LocalSym, LocalSym>();
        LocalSym? r;
        if (_locals.TryGetValue(l, out r)) return r;
        r = new LocalSym(l.Name, t);
        r.IlName = l.IlName;
        r.IsParam = l.IsParam;
        r.IsOut = l.IsOut;
        r.IsConst = l.IsConst;
        r.ConstVal = l.ConstVal;
        r.Tracked = l.Tracked;
        r.Captured = l.Captured;
        r.Depth = l.Depth;
        r.Ordinal = l.Ordinal;
        r.Function = l.Function;
        r.CapturedAndWritten = l.CapturedAndWritten;
        r.WrittenAfterInit = l.WrittenAfterInit;
        _locals[l] = r;
        return r;
    }

    // ---- Members ----

    // A static member of a type: the member of the closed type when the type that declares it is generic (ownerArgs is its type arguments as the open body names them)
    private Symbol Static(Symbol s, List<TypeSym>? ownerArgs)
    {
        if (s.Owner == null || s.Owner.TypeParams.Count == 0 || ownerArgs == null) return s;
        return _instances.Static(s, Types(ownerArgs));
    }

    // A member read or called on a value: the member of the closed type of the value (Instances.MemberOn)
    private Symbol Instance(Symbol s, TypeSym on, TypeSym closed)
    {
        return _instances.MemberOn(s, on, closed);
    }

    // ---- Statements ----

    private BoundBlock Block(BoundBlock block)
    {
        var stats = Stats(block.Stats);
        return stats == block.Stats ? block : new BoundBlock(stats);
    }

    private BoundBlock? BlockOrNull(BoundBlock? block)
    {
        return block != null ? Block(block) : null;
    }

    private List<BoundStat> Stats(List<BoundStat> list)
    {
        List<BoundStat>? r = null;
        for (int i = 0; i < list.Count; i++)
        {
            var x = Stat(list[i]);
            if (r == null)
            {
                if (x == list[i]) continue;
                r = new List<BoundStat>();
                for (int j = 0; j < i; j++) r.Add(list[j]);
            }
            r.Add(x);
        }
        return r != null ? r : list;
    }

    private BoundStat Stat(BoundStat s)
    {
        if (s is BoundExprStat stat)
        {
            var e = Expr(stat.E);
            return e == stat.E ? s : stat with { E = e };
        }
        if (s is BoundLocalDecl decl)
        {
            var local = Local(decl.Local);
            var init = decl.Init != null ? Expr(decl.Init) : null;
            var type = Type(decl.DeclaredType);
            // A `var` of a type parameter shows the `?` of its context on the parameter, not on the argument
            if (decl.DeclaredType.Kind == TypeKind.TypeParam && decl.DeclaredType.Annotated && !decl.Local.Type.Annotated) type = local.Type;
            return local == decl.Local && init == decl.Init && type == decl.DeclaredType ? s : new BoundLocalDecl(local, init, type, decl.Pos);
        }
        if (s is BoundIf branch)
        {
            var cond = Expr(branch.Cond);
            var then = Block(branch.Then);
            var otherwise = BlockOrNull(branch.Else);
            return cond == branch.Cond && then == branch.Then && otherwise == branch.Else ? s : new BoundIf(cond, then, otherwise, branch.Pos);
        }
        if (s is BoundReturn ret)
        {
            var value = ret.Value != null ? Expr(ret.Value) : null;
            return value == ret.Value ? s : new BoundReturn(value, ret.Pos);
        }
        if (s is BoundWhile loop)
        {
            var cond = Expr(loop.Cond);
            var body = Block(loop.Body);
            var step = BlockOrNull(loop.Step);
            return cond == loop.Cond && body == loop.Body && step == loop.Step ? s : new BoundWhile(cond, body, step, loop.Pos);
        }
        if (s is BoundDoWhile repeat)
        {
            var body = Block(repeat.Body);
            var cond = Expr(repeat.Cond);
            return cond == repeat.Cond && body == repeat.Body ? s : new BoundDoWhile(body, cond, repeat.Pos);
        }
        if (s is BoundScope scope)
        {
            var body = Block(scope.Body);
            return body == scope.Body ? s : new BoundScope(body, scope.Pos);
        }
        if (s is BoundForeach each)
        {
            var local = Local(each.Local);
            var collection = Expr(each.Collection);
            var body = Block(each.Body);
            return local == each.Local && collection == each.Collection && body == each.Body ? s : new BoundForeach(local, collection, body, each.Pos);
        }
        if (s is BoundDeconstruct multi)
        {
            var targets = Places(multi.Targets);
            var before = Block(multi.Before);
            var values = Exprs(multi.Values);
            return targets == multi.Targets && before == multi.Before && values == multi.Values ? s : new BoundDeconstruct(targets, before, values, multi.Pos);
        }
        if (s is BoundSwitch sw)
        {
            var input = Expr(sw.Input);
            List<BoundSwitchSection>? sections = null;
            for (int i = 0; i < sw.Sections.Count; i++)
            {
                var x = Section(sw.Sections[i], sw.Input.Type, input.Type);
                if (sections == null)
                {
                    if (x == sw.Sections[i]) continue;
                    sections = new List<BoundSwitchSection>();
                    for (int j = 0; j < i; j++) sections.Add(sw.Sections[j]);
                }
                sections.Add(x);
            }
            return input == sw.Input && sections == null ? s : new BoundSwitch(input, sections != null ? sections : sw.Sections, sw.Pos);
        }
        return s;
    }

    private BoundSwitchSection Section(BoundSwitchSection section, TypeSym on, TypeSym input)
    {
        List<BoundCase>? cases = null;
        for (int i = 0; i < section.Cases.Count; i++)
        {
            var x = Case(section.Cases[i], on, input);
            if (cases == null)
            {
                if (x == section.Cases[i]) continue;
                cases = new List<BoundCase>();
                for (int j = 0; j < i; j++) cases.Add(section.Cases[j]);
            }
            cases.Add(x);
        }
        var body = Block(section.Body);
        return cases == null && body == section.Body ? section : new BoundSwitchSection(cases != null ? cases : section.Cases, section.Default, body, section.Pos);
    }

    private BoundCase Case(BoundCase c, TypeSym on, TypeSym input)
    {
        var pattern = Pattern(c.Pattern, on, input);
        var local = c.Local != null ? Local(c.Local) : null;
        var when = c.When != null ? Expr(c.When) : null;
        return pattern == c.Pattern && local == c.Local && when == c.When ? c : new BoundCase(pattern, local, when);
    }

    // A pattern on an input the open body has as the type on, and this body as the type input
    private BoundPattern Pattern(BoundPattern p, TypeSym on, TypeSym input)
    {
        if (p is BoundConstPattern constant)
        {
            var value = (BoundConst)Expr(constant.Value);
            return value == constant.Value ? p : new BoundConstPattern(value, constant.Pos);
        }
        if (p is BoundRelationalPattern relational)
        {
            var value = (BoundConst)Expr(relational.Value);
            return value == relational.Value ? p : new BoundRelationalPattern(relational.Op, value, relational.Pos);
        }
        if (p is BoundTypePattern typed)
        {
            var target = Type(typed.Target);
            return target == typed.Target ? p : new BoundTypePattern(target, typed.Pos);
        }
        if (p is BoundPropertyPattern property)
        {
            var target = property.Target != null ? Type(property.Target) : null;
            var ownerOn = property.Target != null ? property.Target : on;
            var owner = target != null ? target : input;
            List<BoundMemberPattern>? members = null;
            for (int i = 0; i < property.Members.Count; i++)
            {
                var m = property.Members[i];
                var member = Instance(m.Member, ownerOn, owner);
                var type = Type(m.Type);
                var inner = Pattern(m.Pattern, m.Type, type);
                var x = member == m.Member && type == m.Type && inner == m.Pattern ? m : new BoundMemberPattern(member, m.Accessed, type, inner);
                if (members == null)
                {
                    if (x == m) continue;
                    members = new List<BoundMemberPattern>();
                    for (int j = 0; j < i; j++) members.Add(property.Members[j]);
                }
                members.Add(x);
            }
            return target == property.Target && members == null ? p : new BoundPropertyPattern(target, members != null ? members : property.Members, property.Pos);
        }
        if (p is BoundNotPattern negated)
        {
            var inner = Pattern(negated.Pattern, on, input);
            return inner == negated.Pattern ? p : new BoundNotPattern(inner, negated.Pos);
        }
        if (p is BoundAndPattern both)
        {
            var left = Pattern(both.Left, on, input);
            var narrowed = both.Narrowed != null ? Type(both.Narrowed) : null;
            var right = Pattern(both.Right, both.Narrowed != null ? both.Narrowed : on, narrowed != null ? narrowed : input);
            return left == both.Left && right == both.Right && narrowed == both.Narrowed ? p : new BoundAndPattern(left, right, narrowed, both.Pos);
        }
        if (p is BoundOrPattern either)
        {
            var left = Pattern(either.Left, on, input);
            var right = Pattern(either.Right, on, input);
            return left == either.Left && right == either.Right ? p : new BoundOrPattern(left, right, either.Pos);
        }
        return p;
    }

    // ---- Expressions ----

    // ---- Places: a place stays a place, of the closed types ----

    private Place Place(Place p)
    {
        if (p is LocalPlace read) return Read(read);
        if (p is FieldPlace field) return Field(field);
        if (p is StructFieldPlace part) return Part(part);
        if (p is PropertyPlace property) return Property(property);
        if (p is StaticPlace stat) return StaticPlaceOf(stat);
        if (p is ElementPlace element) return Element(element);
        if (p is IndexerPlace indexed) return Indexer(indexed);
        if (p is DiscardPlace dropped) return Dropped(dropped);
        if (p is ThisPlace structThis) return Self(structThis);
        return p;
    }

    private List<Place> Places(List<Place> list)
    {
        List<Place>? r = null;
        for (int i = 0; i < list.Count; i++)
        {
            var x = Place(list[i]);
            if (r == null)
            {
                if (x == list[i]) continue;
                r = new List<Place>();
                for (int j = 0; j < i; j++) r.Add(list[j]);
            }
            r.Add(x);
        }
        return r != null ? r : list;
    }

    private LocalPlace Read(LocalPlace read)
    {
        var l = Local(read.Local);
        var t = Type(read.Type);
        return l == read.Local && t == read.Type ? read : new LocalPlace(l, t, read.Pos);
    }

    private ThisPlace Self(ThisPlace structThis)
    {
        var t = Type(structThis.Type);
        return t == structThis.Type ? structThis : new ThisPlace(t, structThis.Pos);
    }

    private FieldPlace Field(FieldPlace field)
    {
        var recv = Expr(field.Recv);
        var s = Instance(field.Field, field.Recv.Type, recv.Type);
        var t = Type(field.Type);
        return recv == field.Recv && s == field.Field && t == field.Type ? field : new FieldPlace(recv, s, t, field.Pos);
    }

    private StructFieldPlace Part(StructFieldPlace part)
    {
        var recv = Expr(part.Recv);
        var s = Instance(part.Field, part.Recv.Type, recv.Type);
        var t = Type(part.Type);
        return recv == part.Recv && s == part.Field && t == part.Type ? part : new StructFieldPlace(recv, s, t, part.Pos);
    }

    // The receiver of a call on a variable of a type parameter: by reference when a struct closes it, and else the object the variable holds
    private BoundExpr Variable(PlaceArg variable)
    {
        var place = Place(variable.Place);
        if (!place.Type.IsValueType) return place;
        return place == variable.Place ? variable : new PlaceArg(place, place.Type, variable.Pos);
    }

    private Place Property(PropertyPlace property)
    {
        var t = Type(property.Type);
        if (property.Recv == null)
        {
            var shared = Static(property.Property, property.TypeArgs);
            return shared == property.Property && t == property.Type ? property : new PropertyPlace(null, shared, null, t, property.Pos);
        }
        var recv = Expr(property.Recv);
        var s = Instance(property.Property, property.Recv.Type, recv.Type);
        // A property of an interface that the argument implements as a field or as a property without accessors is that storage
        if (s != property.Property && property.Recv.Type.Kind == TypeKind.TypeParam && s.Owner != null && !s.Owner.IsInterface && !s.IsCustomProperty)
        {
            var holder = recv is PlaceArg variable ? variable.Place : recv;
            if (holder.Type.IsValueType) return new StructFieldPlace(holder, s, t, property.Pos);
            return new FieldPlace(holder, s, t, property.Pos);
        }
        return recv == property.Recv && s == property.Property && t == property.Type ? property : new PropertyPlace(recv, s, null, t, property.Pos);
    }

    private StaticPlace StaticPlaceOf(StaticPlace stat)
    {
        var s = Static(stat.Field, stat.TypeArgs);
        var t = Type(stat.Type);
        return s == stat.Field && t == stat.Type ? stat : new StaticPlace(s, null, t, stat.Pos);
    }

    private ElementPlace Element(ElementPlace element)
    {
        var recv = Expr(element.Recv);
        var index = Expr(element.Index);
        var t = Type(element.Type);
        return recv == element.Recv && index == element.Index && t == element.Type ? element : new ElementPlace(recv, index, t, element.Pos);
    }

    private IndexerPlace Indexer(IndexerPlace indexed)
    {
        var recv = Expr(indexed.Recv);
        var index = Expr(indexed.Index);
        var t = Type(indexed.Type);
        return recv == indexed.Recv && index == indexed.Index && t == indexed.Type ? indexed : new IndexerPlace(recv, index, t, indexed.Pos);
    }

    private DiscardPlace Dropped(DiscardPlace dropped)
    {
        var t = Type(dropped.Type);
        return t == dropped.Type ? dropped : new DiscardPlace(t, dropped.Pos);
    }

    private List<BoundExpr> Exprs(List<BoundExpr> list)
    {
        List<BoundExpr>? r = null;
        for (int i = 0; i < list.Count; i++)
        {
            var x = Expr(list[i]);
            if (r == null)
            {
                if (x == list[i]) continue;
                r = new List<BoundExpr>();
                for (int j = 0; j < i; j++) r.Add(list[j]);
            }
            r.Add(x);
        }
        return r != null ? r : list;
    }

    private List<Symbol> Members(List<Symbol> list, TypeSym on, TypeSym closed)
    {
        List<Symbol>? r = null;
        for (int i = 0; i < list.Count; i++)
        {
            var x = Instance(list[i], on, closed);
            if (r == null)
            {
                if (x == list[i]) continue;
                r = new List<Symbol>();
                for (int j = 0; j < i; j++) r.Add(list[j]);
            }
            r.Add(x);
        }
        return r != null ? r : list;
    }

    private BoundExpr Expr(BoundExpr e)
    {
        // The nodes a body is mostly made of come first
        if (e is BoundConst lit)
        {
            var t = Type(lit.Type);
            return t == lit.Type ? e : lit with { Type = t };
        }
        if (e is LocalPlace read) return Read(read);
        if (e is ThisValue me)
        {
            var t = Type(me.Type);
            return t == me.Type ? e : new ThisValue(t, me.Pos);
        }
        if (e is FieldPlace field) return Field(field);
        if (e is BoundCall call) return Call(call);
        if (e is BoundBinary binary)
        {
            bool concat = binary.Op == BoundBinaryOp.StringConcat;
            var l = concat ? ConcatOperand(binary.L) : Expr(binary.L);
            var r = concat ? ConcatOperand(binary.R) : Expr(binary.R);
            var t = Type(binary.Type);
            // `==` between two values of a type parameter is the identity of the two objects, also when the argument is a record (whose own == compares members)
            if ((binary.Op == BoundBinaryOp.RefEq || binary.Op == BoundBinaryOp.RefNe) && binary.L.Type.Kind == TypeKind.TypeParam && binary.R.Type.Kind == TypeKind.TypeParam)
            {
                bool leftNull = l is BoundConst ll && ll.Value.Kind == ConstKind.Null;
                bool rightNull = r is BoundConst rl && rl.Value.Kind == ConstKind.Null;
                if (leftNull || rightNull)
                {
                    // A value of a value type compared with null is compared as the `T?` that has it (it is never null)
                    var held = leftNull ? r : l;
                    if (held.Type.IsValueType && held.Type.Kind != TypeKind.Nullable)
                    {
                        var wide = _instances.Interner.NullableOf(held.Type);
                        BoundExpr value = new BoundConversion(BoundConversionKind.ToNullable, held, wide, held.Pos);
                        BoundExpr none = new BoundConst(new ConstValue(ConstKind.Null), wide, binary.Pos);
                        return new BoundLifted(binary.Op == BoundBinaryOp.RefEq ? BoundBinaryOp.IntEq : BoundBinaryOp.IntNe, leftNull ? none : value, leftNull ? value : none, t, binary.Pos);
                    }
                }
                else
                {
                    l = AsObject(l);
                    r = AsObject(r);
                }
            }
            return l == binary.L && r == binary.R && t == binary.Type ? e : new BoundBinary(binary.Op, l, r, t, binary.Pos);
        }
        if (e is BoundConversion conv) return Conversion(conv);
        if (e is BoundCoalesce either)
        {
            var l = Expr(either.L);
            var r = Expr(either.R);
            var t = Type(either.Type);
            return l == either.L && r == either.R && t == either.Type ? e : new BoundCoalesce(l, r, t, either.Pos);
        }
        if (e is BoundAssign assign)
        {
            var target = Place(assign.Target);
            var value = Expr(assign.Value);
            var t = Type(assign.Type);
            return target == assign.Target && value == assign.Value && t == assign.Type ? e : new BoundAssign(target, value, t, assign.Pos);
        }
        if (e is BoundNonNull check)
        {
            var inner = Expr(check.E);
            var t = Type(check.Type);
            // A value of a value type is never null. The value of the variable a call would run on is its value
            if (check.E.Type.Kind == TypeKind.TypeParam && inner.Type.IsValueType && inner.Type.Kind != TypeKind.Nullable) return inner is PlaceArg receiver ? receiver.Place : inner;
            return inner == check.E && t == check.Type ? e : new BoundNonNull(inner, t, check.Pos);
        }
        if (e is PropertyPlace property) return Property(property);
        if (e is PlaceArg variable) return Variable(variable);
        if (e is StructFieldPlace structField) return Part(structField);
        if (e is StaticPlace stat) return StaticPlaceOf(stat);
        if (e is BoundConditional choice)
        {
            var cond = Expr(choice.Cond);
            var a = Expr(choice.WhenTrue);
            var b = Expr(choice.WhenFalse);
            var t = Type(choice.Type);
            return cond == choice.Cond && a == choice.WhenTrue && b == choice.WhenFalse && t == choice.Type ? e : new BoundConditional(cond, a, b, t, choice.Pos);
        }
        if (e is ElementPlace element) return Element(element);
        if (e is IndexerPlace indexed) return Indexer(indexed);
        if (e is ThisPlace structThis) return Self(structThis);
        if (e is BoundBuiltinMember member)
        {
            var recv = Expr(member.Recv);
            var t = Type(member.Type);
            return recv == member.Recv && t == member.Type ? e : new BoundBuiltinMember(recv, member.Member, t, member.Pos);
        }
        if (e is BoundBuiltinCall builtin)
        {
            var recv = builtin.Recv != null ? Expr(builtin.Recv) : null;
            var args = Exprs(builtin.Args);
            var t = Type(builtin.Type);
            return recv == builtin.Recv && args == builtin.Args && t == builtin.Type ? e : new BoundBuiltinCall(recv, builtin.Method, args, builtin.Facade, t, builtin.Pos);
        }
        if (e is BoundUnary unary)
        {
            var inner = Expr(unary.E);
            var t = Type(unary.Type);
            return inner == unary.E && t == unary.Type ? e : new BoundUnary(unary.Op, inner, t, unary.Pos);
        }
        if (e is BoundNew made) return New(made);
        if (e is BoundOutCall outs)
        {
            var inner = Expr(outs.Call);
            var places = Places(outs.Outs);
            var t = Type(outs.Type);
            return inner == outs.Call && places == outs.Outs && t == outs.Type ? e : new BoundOutCall(inner, places, t, outs.Pos);
        }
        if (e is DiscardPlace dropped) return Dropped(dropped);
        if (e is BoundRecord record)
        {
            var values = Exprs(record.Values);
            return values == record.Values ? e : record with { Values = values };
        }
        if (e is BoundHostOperator computed)
        {
            var operands = Exprs(computed.Operands);
            return operands == computed.Operands ? e : computed with { Operands = operands };
        }
        if (e is BoundWith copied)
        {
            var src = Expr(copied.Src);
            var members = Members(copied.Members, copied.Type, src.Type);
            var values = Exprs(copied.Values);
            var t = Type(copied.Type);
            return src == copied.Src && members == copied.Members && values == copied.Values && t == copied.Type ? e : new BoundWith(src, members, values, t, copied.Pos);
        }
        if (e is BoundNewCollection collection)
        {
            var t = Type(collection.Type);
            return t == collection.Type ? e : new BoundNewCollection(t, collection.Pos);
        }
        if (e is BoundItems items)
        {
            var list = Exprs(items.Items);
            var t = Type(items.Type);
            return list == items.Items && t == items.Type ? e : new BoundItems(list, t, items.Pos);
        }
        if (e is BoundEntries pairs)
        {
            var list = Exprs(pairs.Pairs);
            var t = Type(pairs.Type);
            return list == pairs.Pairs && t == pairs.Type ? e : new BoundEntries(list, t, pairs.Pos);
        }
        if (e is BoundListCopy copy)
        {
            var source = Expr(copy.Source);
            var t = Type(copy.Type);
            return source == copy.Source && t == copy.Type ? e : new BoundListCopy(source, t, copy.Pos);
        }
        if (e is BoundNewArray array)
        {
            var length = Expr(array.Length);
            var t = Type(array.Type);
            return length == array.Length && t == array.Type ? e : new BoundNewArray(length, t, array.Pos);
        }
        if (e is BoundLifted lifted)
        {
            var l = Expr(lifted.L);
            var r = Expr(lifted.R);
            var t = Type(lifted.Type);
            return l == lifted.L && r == lifted.R && t == lifted.Type ? e : new BoundLifted(lifted.Op, l, r, t, lifted.Pos);
        }
        if (e is BoundLiftedUnary lone)
        {
            var inner = Expr(lone.E);
            var t = Type(lone.Type);
            return inner == lone.E && t == lone.Type ? e : new BoundLiftedUnary(lone.Op, inner, t, lone.Pos);
        }
        if (e is BoundFormat format)
        {
            var inner = Expr(format.E);
            return inner == format.E ? e : format with { E = inner };
        }
        if (e is BoundCompoundAssign compound)
        {
            var target = Place(compound.Target);
            var value = compound.Op == BoundBinaryOp.StringConcat ? ConcatOperand(compound.Value) : Expr(compound.Value);
            var t = Type(compound.Type);
            var op = compound.Operator != null ? Static(compound.Operator, TypeFacts.UnwrapNullable(compound.Target.Type).Args) : null;
            return target == compound.Target && value == compound.Value && t == compound.Type && op == compound.Operator ? e : new BoundCompoundAssign(compound.Op, target, value, op, compound.ValueIsOld, t, compound.Pos);
        }
        if (e is BoundTypeTest test)
        {
            var inner = Expr(test.E);
            var target = Type(test.Target);
            return inner == test.E && target == test.Target ? e : new BoundTypeTest(inner, target, test.Type, test.Pos);
        }
        if (e is BoundLambda function)
        {
            List<LocalSym>? parameters = null;
            for (int i = 0; i < function.Params.Count; i++)
            {
                var x = Local(function.Params[i]);
                if (parameters == null)
                {
                    if (x == function.Params[i]) continue;
                    parameters = new List<LocalSym>();
                    for (int j = 0; j < i; j++) parameters.Add(function.Params[j]);
                }
                parameters.Add(x);
            }
            var body = Block(function.Body);
            var t = Type(function.Type);
            return parameters == null && body == function.Body && t == function.Type ? e : new BoundLambda(function.Lambda, parameters != null ? parameters : function.Params, body, t, function.Pos);
        }
        if (e is BoundMethodGroup group)
        {
            var m = Closed(Static(group.Method, group.OwnerArgs), group.TypeArgs);
            var t = Type(group.Type);
            return m == group.Method && t == group.Type ? e : new BoundMethodGroup(m, null, null, t, group.Pos);
        }
        if (e is BoundTuple tuple)
        {
            var list = Exprs(tuple.Items);
            var t = Type(tuple.Type);
            // A tuple is a value of the closed ValueTuple struct, made by its constructor
            if (t.Kind == TypeKind.Struct && t.Decl != null && t.Decl.Ctors.Count > 0) return new BoundNew(t.Decl.Ctors[0], list, t, tuple.Pos);
            return list == tuple.Items && t == tuple.Type ? e : new BoundTuple(list, t, tuple.Pos);
        }
        if (e is BoundDefault zero)
        {
            var t = Type(zero.Type);
            if (t == zero.Type) return e;
            var value = BoundTypes.DefaultFor(t, zero.Pos);
            if (value != null) return value;
            Broken.Add("default of " + t.Name);
            return e;
        }
        if (e is BoundCopy own)
        {
            var inner = Expr(own.E);
            var t = Type(own.Type);
            return inner == own.E && t == own.Type ? e : new BoundCopy(inner, t, own.Pos);
        }
        if (e is BoundInvoke invoke)
        {
            var callee = Expr(invoke.Callee);
            var args = Exprs(invoke.Args);
            var t = Type(invoke.Type);
            return callee == invoke.Callee && args == invoke.Args && t == invoke.Type ? e : new BoundInvoke(callee, args, t, invoke.Pos);
        }
        if (e is BoundSequence seq)
        {
            var before = Stats(seq.Before);
            var value = Expr(seq.Value);
            var t = Type(seq.Type);
            return before == seq.Before && value == seq.Value && t == seq.Type ? e : new BoundSequence(before, value, t, seq.Pos);
        }
        if (e is BoundIsPattern matched)
        {
            var input = Expr(matched.Input);
            var pattern = Pattern(matched.Pattern, matched.Input.Type, input.Type);
            var local = matched.Local != null ? Local(matched.Local) : null;
            return input == matched.Input && pattern == matched.Pattern && local == matched.Local ? e : new BoundIsPattern(input, pattern, local, matched.Type, matched.Pos);
        }
        if (e is BoundSwitchExpr sx)
        {
            var input = Expr(sx.Input);
            List<BoundSwitchArm>? arms = null;
            for (int i = 0; i < sx.Arms.Count; i++)
            {
                var arm = sx.Arms[i];
                var c = Case(arm.Case, sx.Input.Type, input.Type);
                var value = Expr(arm.Value);
                var x = c == arm.Case && value == arm.Value ? arm : new BoundSwitchArm(c, value);
                if (arms == null)
                {
                    if (x == arm) continue;
                    arms = new List<BoundSwitchArm>();
                    for (int j = 0; j < i; j++) arms.Add(sx.Arms[j]);
                }
                arms.Add(x);
            }
            var t = Type(sx.Type);
            return input == sx.Input && arms == null && t == sx.Type ? e : new BoundSwitchExpr(input, arms != null ? arms : sx.Arms, t, sx.Pos);
        }
        if (e is BoundConditionalAccess access)
        {
            var recv = Expr(access.Recv);
            var hole = Local(access.Hole);
            var value = Expr(access.WhenNotNull);
            var t = Type(access.Type);
            return recv == access.Recv && hole == access.Hole && value == access.WhenNotNull && t == access.Type ? e : new BoundConditionalAccess(recv, hole, value, t, access.Pos);
        }
        if (e is BoundObjectInit created)
        {
            var source = Expr(created.Source);
            var hole = Local(created.Hole);
            var inits = Stats(created.Inits);
            var t = Type(created.Type);
            return source == created.Source && hole == created.Hole && inits == created.Inits && t == created.Type ? e : new BoundObjectInit(source, hole, inits, t, created.Pos);
        }
        if (e is BoundInterpolation text)
        {
            var parts = Exprs(text.Parts);
            return parts == text.Parts ? e : new BoundInterpolation(parts, text.Type, text.Pos);
        }
        if (e is BoundInterpHole part)
        {
            var value = Expr(part.Value);
            return value == part.Value ? e : part with { Value = value };
        }
        return e;
    }

    // A generic method closed with its type arguments (the method itself when it is not generic)
    private Symbol Closed(Symbol method, List<TypeSym>? typeArgs)
    {
        if (typeArgs == null || method.TypeParams == null) return method;
        var closed = _instances.Method(method, Types(typeArgs));
        return closed != null ? closed : method;
    }

    private BoundExpr Call(BoundCall call)
    {
        var recv = call.Recv != null ? Expr(call.Recv) : null;
        var args = Exprs(call.Args);
        var t = Type(call.Type);
        var m = recv != null ? Instance(call.Method, call.Recv!.Type, recv.Type) : Static(call.Method, call.OwnerArgs);
        m = Closed(m, call.TypeArgs);
        if (recv == call.Recv && args == call.Args && t == call.Type && m == call.Method) return call;
        return new BoundCall(recv, m, args, null, null, t, call.Pos);
    }

    private BoundExpr New(BoundNew made)
    {
        var args = Exprs(made.Args);
        var t = Type(made.Type);
        if (made.Type.Kind == TypeKind.TypeParam)
        {
            // `new T()`: the default value of a struct, or a new object by the constructor with no parameter
            if (t.IsValueType)
            {
                var value = BoundTypes.DefaultFor(t, made.Pos);
                if (value != null) return value;
            }
            else if (t.Kind == TypeKind.Class && t.Decl != null)
            {
                Symbol? ctor = null;
                foreach (var c in t.Decl.Ctors)
                {
                    if (c.ParamCount == 0 && !c.IsPositional) ctor = c;
                }
                return new BoundNew(ctor, args, t, made.Pos);
            }
            Broken.Add("new of " + t.Name);
            return made;
        }
        var ctorOf = made.Ctor;
        if (ctorOf != null && t.Decl != null && t.Decl.Open != null && t.Decl.Open == ctorOf.Owner) ctorOf = t.Decl.Ctors[ctorOf.Slot];
        return args == made.Args && t == made.Type && ctorOf == made.Ctor ? made : new BoundNew(ctorOf, args, t, made.Pos);
    }

    // A value of a reference type as an object
    private static BoundExpr AsObject(BoundExpr value)
    {
        if (value.Type.Kind == TypeKind.Object) return value;
        return new BoundConversion(BoundConversionKind.Cast, value, TypeSym.ObjectType, value.Pos);
    }

    // An operand of a concatenation. The text of a value of a type parameter whose argument is string is the string itself there (a null one is the empty text);
    // anywhere else it is a text that is never null (Conversion)
    private BoundExpr ConcatOperand(BoundExpr operand)
    {
        if (_substitutes && operand is BoundConversion conv && conv.Kind == BoundConversionKind.HeldToText && conv.E.Type.Kind == TypeKind.TypeParam)
        {
            var value = Expr(conv.E);
            if (value.Type.Kind == TypeKind.String) return value;
            return Text(conv, value);
        }
        return Expr(operand);
    }

    // A conversion from or to a type parameter is the conversion between the closed types; any other conversion is the same one
    private BoundExpr Conversion(BoundConversion conv)
    {
        // `x.ToString()` on a value of a type parameter (the builder marks the value as not null): the ToString() of the argument
        if (_substitutes && conv.Kind == BoundConversionKind.HeldToText && conv.E is BoundNonNull marked && marked.E.Type.Kind == TypeKind.TypeParam)
        {
            var value = Expr(marked.E);
            var vt = value.Type;
            if (vt.Kind == TypeKind.TypeParam) return conv;
            var declared = BoundTypes.ToStringOf(vt);
            BoundExpr checkedValue = vt.IsValueType ? value : new BoundNonNull(value, vt, marked.Pos);
            if (declared != null) return new BoundCall(checkedValue, declared, new List<BoundExpr>(), null, null, TypeSym.StringType, conv.Pos);
            // The text of any other value is made from its value
            if (value is PlaceArg variable) value = variable.Place;
            if (vt.Kind == TypeKind.String) return checkedValue;
            if (vt.WithoutAnnotation().Kind == TypeKind.Object) return new BoundConversion(BoundConversionKind.HeldToText, checkedValue, TypeSym.StringType, conv.Pos);
            var text = Conversions.TextFor(_instances.Interner, value, conv.Pos, this);
            if (text != null) return text;
            Broken.Add("ToString() of " + vt.Name);
            return conv;
        }
        var inner = Expr(conv.E);
        var t = Type(conv.Type);
        if (!_substitutes || !conv.E.Type.ContainsTypeParam() && !conv.Type.ContainsTypeParam()) return inner == conv.E && t == conv.Type ? conv : new BoundConversion(conv.Kind, inner, t, conv.Pos);
        // null as a value of the type of a cast
        if (inner is BoundConst none && none.Value.Kind == ConstKind.Null) return new BoundConversion(conv.Kind, inner, t, conv.Pos);
        if (conv.Kind == BoundConversionKind.HeldToText || conv.Kind == BoundConversionKind.EnumToText)
        {
            // The text of a string is the string, and of a null one the empty text
            if (inner.Type.Kind == TypeKind.String) return new BoundBinary(BoundBinaryOp.StringConcat, new BoundConst(ConstValue.OfString(""), TypeSym.StringType, conv.Pos), inner, TypeSym.StringType, conv.Pos);
            return Text(conv, inner);
        }
        BoundExpr? closed = null;
        switch (conv.Kind)
        {
            case BoundConversionKind.Reference:
            case BoundConversionKind.Box:
                closed = Conversions.WidenedFor(inner, t, conv.Pos);
                break;
            case BoundConversionKind.Cast:
            case BoundConversionKind.Unbox:
                closed = Conversions.CastFor(inner, t, t, conv.Pos);
                break;
            default:
                closed = new BoundConversion(conv.Kind, inner, t, conv.Pos);
                break;
        }
        if (closed != null) return closed;
        Broken.Add("conversion from " + inner.Type.Name + " to " + t.Name);
        return conv;
    }

    private BoundExpr Text(BoundConversion conv, BoundExpr value)
    {
        var text = Conversions.TextFor(_instances.Interner, value, conv.Pos, this);
        if (text != null) return text;
        Broken.Add("text of " + value.Type.Name);
        return conv;
    }

    /// <summary>この body の新しい temporary に value を置く。宣言は acc に足す。名前は、builder が open な body に作った temporary (`<bN>`) の続き。</summary>
    public BoundExpr Temp(BoundExpr value, List<BoundStat> acc)
    {
        var local = new LocalSym(Names.Temp("b" + _temps), value.Type);
        _temps++;
        acc.Add(new BoundLocalDecl(local, value, value.Type, value.Pos));
        return new LocalPlace(local, value.Type, value.Pos);
    }
}
