using System.Collections.Generic;

namespace Tcs;

/// <summary>
/// IL と export が identity で名指す entity の text (label)。backend が書く名前 (C の識別子、tcs VM の関数と型の名前) の元と、型の C# の表示である。
/// label は参照ではない: IL と export は entity を identity で指し、backend は code を identity で結ぶ。text は Names.cs (名前の text を作る唯一の module) が作り、
/// IL を作る段がここに入れる。
/// </summary>
public sealed class Labels
{
    // The owner of each member (the name of the entry of its type, "" for a member of a built-in type) and its name in the owner;
    // of a type, its name is the name of its entry and Shown how C# shows it
    private readonly Dictionary<EntityId, string> _owners = new Dictionary<EntityId, string>();
    private readonly Dictionary<EntityId, string> _names = new Dictionary<EntityId, string>();
    private readonly Dictionary<EntityId, string> _shown = new Dictionary<EntityId, string>();
    // The name a member has in C# (`Add` of `Add(int,int)`): what a host names a method by
    private readonly Dictionary<EntityId, string> _short = new Dictionary<EntityId, string>();

    /// <summary>member id の持ち主の text と、持ち主の中の名前 (method は parameter の型を含む text)。</summary>
    public void Member(EntityId id, string owner, string name)
    {
        _owners[id] = owner;
        _names[id] = name;
    }

    /// <summary>method id の C# の名前。</summary>
    public void Short(EntityId id, string name)
    {
        _short[id] = name;
    }

    /// <summary>型 id の export の項の名前と、C# の表示。</summary>
    // A type is its own owner: a cast names it by its owner as a member names its type
    public void Type(EntityId id, string name, string shown)
    {
        _owners[id] = name;
        _names[id] = name;
        _shown[id] = shown;
    }

    public bool Has(EntityId id) => _names.ContainsKey(id);

    public string Owner(EntityId id) => _owners[id];

    public string Name(EntityId id) => _names[id];

    /// <summary>Owner.Name: 関数の項の名前、host の値の名前。</summary>
    public string Full(EntityId id) => _owners[id] + "." + _names[id];

    /// <summary>型の C# の表示 (無ければ項の名前)。</summary>
    public string Shown(EntityId id)
    {
        string? s;
        return _shown.TryGetValue(id, out s) ? s : _names[id];
    }

    /// <summary>member の C# の名前 (無ければ持ち主の中の名前)。</summary>
    public string ShortName(EntityId id)
    {
        string? s;
        return _short.TryGetValue(id, out s) ? s : _names[id];
    }
}
