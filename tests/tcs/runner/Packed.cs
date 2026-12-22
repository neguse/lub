using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Code;
using Pack;
using Reload;
using Module = Code.Module;

namespace TcsTests;

// Pack against the contract. By chapter 7 of docs/tcs/design.md the bytes of a value follow from its type alone, so nothing in here knows an
// instruction, a shape or a plan by its name: programs are made up from the types, Packer writes them, and the types say how to read them back.
static class Packed
{
    static readonly string[] Numbered = ["Files", "Types", "Statics", "Functions", "Homes", "Externals"];

    // Hands a made-up program over, then another one that shares a part of it. Says what is not as it was sent, or null.
    public static string? Difference(int seed)
    {
        var maker = new Maker(new System.Random(seed));
        var first = (Module)maker.Make(typeof(Module));
        // Each function has a Home.
        first.Homes = (TinySystem.List<Common.Home?>)maker.MakeList(first.Homes.GetType(), first.Functions.Count);
        var (second, patch) = maker.Change(first);
        var all = new Dictionary<string, List<int>>();
        foreach (var name in Numbered) all[name] = [.. Enumerable.Range(0, ListOf(first, name).Count)];
        Module? has = null;
        foreach (var (module, numbers, plan) in new[] { (first, all, null), (second, patch, (Plan?)maker.Make(typeof(Plan))) })
        {
            has = Reader.Apply(has, [.. Packer.Pack(PatchOf(module, numbers, plan))], out var gotPlan);
            if ((Unequal(Text(module), Text(has)) ?? Unequal(Text(plan), Text(gotPlan))) is { } difference) return difference;
        }
        return null;
    }

    static Patch PatchOf(Module module, Dictionary<string, List<int>> numbers, Plan? plan)
    {
        return new Patch
        {
            Module = module,
            Files = Of("Files"),
            Types = Of("Types"),
            Statics = Of("Statics"),
            Functions = Of("Functions"),
            Homes = Of("Homes"),
            Externals = Of("Externals"),
            Plan = plan,
        };
        TinySystem.List<int> Of(string name) => [.. numbers[name]];
    }

    static Items ListOf(Module module, string name) => new(typeof(Module).GetField(name)!.GetValue(module)!);

    static string? Unequal(string sent, string got)
    {
        if (sent == got) return null;
        var at = sent.Zip(got).TakeWhile(pair => pair.First == pair.Second).Count();
        return $"sent ...{Around(sent)}\n  got  ...{Around(got)}";
        string Around(string text) => text[Math.Max(0, at - 80)..Math.Min(text.Length, at + 80)];
    }

    // The whole value as text, so that two of them can be compared.
    static string Text(object? value)
    {
        var text = new StringBuilder();
        Write(value);
        return text.ToString();

        void Write(object? value)
        {
            if (value is IUnion union) Write(union.Value);
            else if (value == null) text.Append("null");
            else if (value is string or bool or byte or int or long or System.Enum) text.Append(value);
            // -0 is not 0, but no program can tell one NaN from another.
            else if (value is float or double) text.Append(Convert.ToDouble(value) is double.NaN ? "NaN" : BitConverter.DoubleToInt64Bits(Convert.ToDouble(value)));
            else if (Items.Is(value.GetType()))
            {
                text.Append('[');
                foreach (var item in new Items(value).All()) Write(item);
                text.Append(']');
            }
            else
            {
                text.Append(value.GetType().Name).Append('(');
                foreach (var part in Form.PartsOf(value.GetType()))
                {
                    Write(part.Read(value));
                    text.Append(' ');
                }
                text.Append(')');
            }
        }
    }

    // A List of TinyC# whose type of items is not known here.
    sealed class Items(object list)
    {
        public object List => list;
        public int Count => (int)list.GetType().GetProperty("Count")!.GetValue(list)!;
        public object? this[int at] => list.GetType().GetProperty("Item")!.GetValue(list, [at]);
        public void Add(object? item) => list.GetType().GetMethod("Add")!.Invoke(list, [item]);
        public IEnumerable<object?> All() => Enumerable.Range(0, Count).Select(at => this[at]);

        public static Items New(Type type) => new(Activator.CreateInstance(type)!);
        public static bool Is(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(TinySystem.List<>);
        public static Type ItemOf(Type type) => type.GetGenericArguments()[0];
    }

    sealed record Part(Type Type, Func<object, object?> Read);

    // What a type is made of, in the order in which it is declared.
    static class Form
    {
        public static bool IsUnion(Type type) => typeof(IUnion).IsAssignableFrom(type);
        public static ConstructorInfo[] CasesOf(Type union) =>
            [.. union.GetConstructors().Where(one => one.GetParameters().Length == 1).OrderBy(one => one.MetadataToken)];

        static ConstructorInfo Whole(Type value) => value.GetConstructors().MaxBy(one => one.GetParameters().Length)!;
        static FieldInfo[] FieldsOf(Type type) => [.. type.GetFields(BindingFlags.Instance | BindingFlags.Public).OrderBy(field => field.MetadataToken)];

        public static Part[] PartsOf(Type type) => type.IsValueType
            ? [.. Whole(type).GetParameters().Select(one => new Part(one.ParameterType, type.GetProperty(one.Name!)!.GetValue))]
            : [.. FieldsOf(type).Select(field => new Part(field.FieldType, field.GetValue))];

        public static object Make(Type type, object?[] parts)
        {
            if (type.IsValueType) return Whole(type).Invoke(parts);
            var made = Activator.CreateInstance(type)!;
            foreach (var (field, part) in FieldsOf(type).Zip(parts)) field.SetValue(made, part);
            return made;
        }
    }

    // Values made up from their types.
    sealed class Maker(System.Random random)
    {
        static readonly long[] Longs = [0, 1, -1, 63, 64, -64, -65, 127, 128, 8191, 8192, int.MaxValue, int.MinValue, long.MaxValue, long.MinValue];
        static readonly double[] Reals =
        [
            0, -0.0, 1, -1, 0.1, 1.5, 1e-45, 1e-40, -3e38, float.MaxValue, float.Epsilon, double.MaxValue, double.Epsilon, double.PositiveInfinity,
            double.NegativeInfinity, double.NaN,
        ];
        static readonly string[] Strings = ["", "a", "Cave.Cell", "\"\\\n", "\u65e5\u672c\u8a9e \U0001F600", new('x', 200)];

        T One<T>(T[] all) => all[random.Next(all.Length)];
        long Whole() => random.Next(3) == 0 ? One(Longs) : random.Next(-100, 300);

        public object Make(Type type)
        {
            if (type == typeof(bool)) return random.Next(2) == 1;
            if (type == typeof(int)) return (int)Whole();
            if (type == typeof(long)) return Whole();
            if (type == typeof(float)) return (float)One(Reals);
            if (type == typeof(double)) return One(Reals);
            if (type == typeof(string)) return One(Strings);
            if (type.IsEnum) return One([.. System.Enum.GetValues(type).Cast<object>()]);
            if (Items.Is(type)) return MakeList(type, random.Next(Items.ItemOf(type) == typeof(Instruction) ? 40 : 5));
            if (Form.IsUnion(type))
            {
                var one = One(Form.CasesOf(type));
                return one.Invoke([Make(one.GetParameters()[0].ParameterType)]);
            }
            return Form.Make(type, [.. Form.PartsOf(type).Select(part => MakeOrNull(part.Type))]);
        }

        object? MakeOrNull(Type type) => Nullable.GetUnderlyingType(type) is not { } inside ? Make(type) : random.Next(3) == 0 ? null : Make(inside);

        public object MakeList(Type type, int count)
        {
            var list = Items.New(type);
            for (var i = 0; i < count; i++) list.Add(MakeOrNull(Items.ItemOf(type)));
            return list.List;
        }

        // Another program in which some entries are the same objects as in this one, and the numbers of those that are not.
        public (Module, Dictionary<string, List<int>>) Change(Module module)
        {
            var next = (Module)Make(typeof(Module));
            var numbers = new Dictionary<string, List<int>>();
            var added = random.Next(3);
            foreach (var name in Numbered)
            {
                var (before, field) = (ListOf(module, name), typeof(Module).GetField(name)!);
                var list = Items.New(field.FieldType);
                numbers[name] = [];
                for (var i = 0; i < before.Count + added; i++)
                {
                    var isNew = i >= before.Count || random.Next(3) == 0;
                    if (isNew) numbers[name].Add(i);
                    list.Add(isNew ? MakeOrNull(Items.ItemOf(field.FieldType)) : before[i]);
                }
                field.SetValue(next, list.List);
            }
            return (next, numbers);
        }
    }

    sealed class Reader(byte[] bytes)
    {
        int at = 0;

        // The program that one has who had `has` and takes these bytes.
        public static Module Apply(Module? has, byte[] bytes, out object? plan)
        {
            var reader = new Reader(bytes);
            if (Encoding.ASCII.GetString(reader.Take(4)) != "tcsb") throw new InvalidDataException("no tcsb in front");
            reader.Whole(); // the form
            var module = (Module)Activator.CreateInstance(typeof(Module))!;
            foreach (var field in typeof(Module).GetFields())
                if (Numbered.Contains(field.Name)) field.SetValue(module, reader.Entries(field.FieldType, has == null ? null : ListOf(has, field.Name)));
            foreach (var name in new[] { "StaticOrder", "Games", "Main" })
            {
                var field = typeof(Module).GetField(name)!;
                field.SetValue(module, reader.Read(field.FieldType));
            }
            plan = reader.Read(typeof(bool)) is true ? reader.Read(typeof(Plan)) : null;
            if (reader.at != bytes.Length) throw new InvalidDataException($"{bytes.Length - reader.at} bytes behind the end");
            return module;
        }

        object Entries(Type type, Items? before)
        {
            var count = (int)Whole();
            var named = new Dictionary<int, object?>();
            for (var left = (int)Whole(); left > 0; left--) named.Add((int)Whole(), Read(Items.ItemOf(type)));
            var list = Items.New(type);
            for (var i = 0; i < count; i++) list.Add(named.TryGetValue(i, out var entry) ? entry : before![i]);
            return list.List;
        }

        byte[] Take(int count) => bytes[at..(at += count)];

        long Whole()
        {
            var (bits, shift) = (0UL, 0);
            while (true)
            {
                var one = bytes[at++];
                bits |= (ulong)(one & 127) << shift;
                shift += 7;
                if (one < 128) return (long)(bits >> 1) ^ -(long)(bits & 1);
            }
        }

        object? Read(Type type)
        {
            if (type == typeof(bool)) return Take(1)[0] == 1;
            if (type == typeof(int)) return checked((int)Whole());
            if (type == typeof(long)) return Whole();
            if (type == typeof(float)) return BitConverter.ToSingle(Take(4));
            if (type == typeof(double)) return BitConverter.ToDouble(Take(8));
            if (type == typeof(string)) return Encoding.UTF8.GetString(Take((int)Whole()));
            if (type.IsEnum) return System.Enum.ToObject(type, (int)Whole());
            if (Nullable.GetUnderlyingType(type) is { } inside) return Take(1)[0] == 1 ? Read(inside) : null;
            if (Items.Is(type))
            {
                var list = Items.New(type);
                for (var left = Whole(); left > 0; left--) list.Add(Read(Items.ItemOf(type)));
                return list.List;
            }
            if (Form.IsUnion(type))
            {
                var one = Form.CasesOf(type)[(int)Whole()];
                return one.Invoke([Read(one.GetParameters()[0].ParameterType)]);
            }
            // One after the other: each stands behind the one before it.
            var parts = new List<object?>();
            foreach (var part in Form.PartsOf(type)) parts.Add(Read(part.Type));
            return Form.Make(type, [.. parts]);
        }
    }
}
