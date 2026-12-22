using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Lub;

static class Layout
{
    static void Main()
    {
        System.Console.WriteLine("#include \"lub/lub_host.h\"\n#include <stddef.h>");
        var all = new System.Collections.Generic.HashSet<Type>();
        foreach (var function in typeof(LubNative).GetMethods(BindingFlags.Static | BindingFlags.NonPublic))
            foreach (var parameter in function.GetParameters()) Gather(parameter.ParameterType, all);
        foreach (var type in all) Compare(type.Name.StartsWith("Lub") ? type.Name : "Lub" + type.Name, type);
    }

    static FieldInfo[] Fields(Type type) => type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    // The structs that a function of C gets or gives, and those in them: the ones of LubNative, and the record structs that go across as they are
    static void Gather(Type type, System.Collections.Generic.HashSet<Type> into)
    {
        while (type.IsPointer) type = type.GetElementType()!;
        if (!type.IsValueType || type.IsPrimitive || type.IsEnum || type == typeof(void)) return;
        // The cases of a union, and the lists among them, have no name in C
        var named = !type.IsGenericType && type.DeclaringType?.DeclaringType == null;
        if (named && !into.Add(type)) return;
        foreach (var one in Fields(type)) Gather(one.FieldType, into);
    }

    // The part `ViewProjection` of a record struct is `view_projection` in C
    static string Name(FieldInfo field) => !field.Name.StartsWith('<') ? field.Name
        : string.Concat(field.Name[1..field.Name.IndexOf('>')].Select((c, i) => char.IsUpper(c) ? (i > 0 ? "_" : "") + char.ToLowerInvariant(c) : c.ToString()));

    static void Compare(string c, Type type)
    {
        var size = (int)typeof(Unsafe).GetMethod("SizeOf")!.MakeGenericMethod(type).Invoke(null, null)!;
        System.Console.WriteLine($"_Static_assert(sizeof({c}) == {size}, \"{c}\");");
        foreach (var one in Fields(type))
            System.Console.WriteLine($"_Static_assert(offsetof({c}, {Name(one)}) == {Offset(type, one)}, \"{c}.{Name(one)}\");");
    }

    static int Offset(Type type, FieldInfo field)
    {
        var method = new DynamicMethod("offset", typeof(int), [type.MakeByRefType()], typeof(Layout).Module, skipVisibility: true);
        var il = method.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldflda, field);
        il.Emit(OpCodes.Conv_I);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Conv_I);
        il.Emit(OpCodes.Sub);
        il.Emit(OpCodes.Conv_I4);
        il.Emit(OpCodes.Ret);
        return (int)method.Invoke(null, [Activator.CreateInstance(type)])!;
    }
}
