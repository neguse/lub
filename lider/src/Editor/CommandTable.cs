// Table of named commands.
// Besides the commands inside the editor (Commands), lider operations are also listed here, and the key table (Keymap) and search call them by the same names.

namespace LiderEditor;

class Command
{
    // Name in the table ("window:close"). Search looks things up by this text
    public string Name = "";
    // What it does (shown in search and help)
    public string Label = "";
    // If it applies to the current focus, runs it and returns true; otherwise false (the key table tries the next command)
    // TODO(tcs): a function cannot be kept: an enum with a switch, or an interface
    public Func<bool> Run = () => false;
    // Whether it repeats while the key is held
    public bool Repeats = false;
    // Whether it also works while the editor's input fields (CommandView, NagView) are shown
    public bool OverModal = false;
}

static class CommandTable
{
    public static readonly List<Command> All = [];
    static readonly Dictionary<string, Command> byName = [];
    // Whether the current key is a repeat while held (decided by whoever passes the key)
    public static bool Repeated = false;

    public static Command Register(string name, string label, Func<bool> run)
    {
        var command = new Command { Name = name, Label = label, Run = run };
        if (byName.GetOrNull(name) is { } old)
            All.Remove(old);
        byName[name] = command;
        All.Add(command);
        return command;
    }

    public static Command? Find(string name)
    {
        return byName.GetOrNull(name);
    }

    // Runs the named command (false if it is not in the table or does not apply)
    public static bool Run(string name)
    {
        return Find(name) is { } command && command.Run();
    }
}
