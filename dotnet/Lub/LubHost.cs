// Runs a game on .NET: the loop of include/lub/lub_host.h around the class that is an IGame.

namespace Lub;

using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using TinySystem;

static unsafe partial class LubNative
{
    // LubHostOpts of include/lub/lub_host.h
    internal struct LubHostOpts
    {
        public LubStr backend;
        public float fixed_dt;
        public LubStr capture_path;
        public int capture_frame;
        public bool digest;
        public bool readback_fixed_latency;
        public bool headless;
        public LubStr state_dir;
        public bool state_dir_temporary;
        public bool debug;
        public LubStr root;
        public LubStr mounts;
        public LubStr project;
        public LubStr args;
        public void* root_pack;
        public nuint root_pack_size;
        public LubStr defaults;
        public LubStr game;
    }

    internal enum LubHostStep { Frame = 0, Wait = 1, Restart = 2, End = 3 }

    [DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void* lub_host_create(LubHostOpts* opts);

    [DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int lub_host_start(void* ctx);

    [DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)]
    internal static extern LubHostStep lub_host_frame_begin(void* ctx, float* dt);

    [DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void lub_host_frame_end(void* ctx);

    [DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void lub_host_stopped(void* ctx, byte* @in, LubStr why);

    [DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool lub_host_control(void* ctx, delegate* unmanaged[Cdecl]<void*, byte> frame, void* user);

    [DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool lub_host_command(void* ctx);

    [DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void lub_host_wrote(void* ctx, LubStr text);

    [DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int lub_host_exit_code(void* ctx);

    [DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void lub_host_destroy(void* ctx);
}

static unsafe class LubHost
{
    // The arguments are those of the player (--entry, --backend, --fixed-dt, --capture, --capture-frame, --digest, --readback-fixed-latency,
    // --headless, --state-dir, --mount, --control), and what follows "--" is the game's.
    // Returns the exit code of the game, or 1 for arguments that the player would refuse.
    internal static int Run(string[] args)
    {
        LubLibrary.Find();
        string? entry = null;
        System.Type? game = null;
        var isControlled = false;
        void* host;
        using (var call = LubCall.Begin())
        {
            LubNative.LubHostOpts options = default;
            var project = System.AppContext.GetData("Lub.Project") as string;
            if ((Read(args, call, ref options, ref entry, ref isControlled) ?? Entry(entry, Path.GetFileNameWithoutExtension(project), out game)) is { } wrong)
            {
                System.Console.Error.WriteLine("lub: " + wrong);
                return 1;
            }
            if (File.Exists(project))
            {
                options.project = call.Text(project);
                options.root = call.Text(Path.GetDirectoryName(project)!);
            }
            host = LubNative.lub_host_create(&options);
        }
        if (host == null) return 1;
        LubCall.Host = host;
        return Loop(host, game!, isControlled);
    }

    static IGame? running;

    static int Loop(void* host, System.Type game, bool isControlled)
    {
        try
        {
            if (isControlled)
            {
                if (!LubNative.lub_host_control(host, &ControlledFrame, host)) return 1;
                System.Console.SetOut(new ControlledOutput(host));
            }
            if (!Call(host, "the initial values", () => Make(game))) return 1;
            _ = Call(host, "Init", running!.Init);
            if (LubNative.lub_host_start(host) != 0) return LubNative.lub_host_exit_code(host);
            while (true)
            {
                if (isControlled && LubNative.lub_host_command(host)) continue;
                switch (Step(host))
                {
                    case LubNative.LubHostStep.Frame:
                        break;
                    case LubNative.LubHostStep.Wait:
                        System.Threading.Thread.Sleep(5);
                        break;
                    default:
                        return LubNative.lub_host_exit_code(host);
                }
            }
        }
        finally
        {
            LubNative.lub_host_destroy(host);
            LubCall.Host = null;
        }
    }

    static void Make(System.Type game)
    {
        TinyInside.Statics.Make(game.Assembly.GetTypes());
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        running = (IGame)System.Activator.CreateInstance(game, Any | BindingFlags.DoNotWrapExceptions, null, null, null)!;
    }

    // One frame, or what stands in its place.
    static LubNative.LubHostStep Step(void* host)
    {
        float dt;
        var step = LubNative.lub_host_frame_begin(host, &dt);
        if (step != LubNative.LubHostStep.Frame) return step;
        var seconds = dt;
        _ = Call(host, "Frame", () => running!.Frame(seconds));
        LubNative.lub_host_frame_end(host);
        return step;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    static byte ControlledFrame(void* host) => Step(host) == LubNative.LubHostStep.Frame ? (byte)1 : (byte)0;

    // Whether it went to its end. A game that stops for a bug goes on with its next frame, as it does in the player.
    static bool Call(void* host, string hook, System.Action run)
    {
        try
        {
            run();
            return true;
        }
        catch (System.Exception stop)
        {
            using var call = LubCall.Begin();
            LubNative.lub_host_stopped(host, call.Text(hook + "\0").ptr, call.Text(stop.ToString()));
            return false;
        }
    }

    // The game to run: the class that --entry names, or else the only one, or with several the one that is called as the project. A class of that name comes before one that has it in a
    // namespace, and of those there may be only one. The rule and the errors are those of the player (src/player.c). The result is what is wrong.
    static string? Entry(string? given, string? project, out System.Type? game)
    {
        var all = System.Array.FindAll(typeof(LubHost).Assembly.GetTypes(), type => type.IsClass && typeof(IGame).IsAssignableFrom(type));
        var name = given ?? project;
        var found = given == null && all.Length == 1 ? all : System.Array.FindAll(all, type => type.FullName == name);
        if (found.Length == 0) found = System.Array.FindAll(all, type => type.Name == name);
        game = found.Length == 1 ? found[0] : null;
        if (game != null) return null;
        if (all.Length == 0) return "there is no game in the program, a class : IGame";
        if (found.Length > 1) return $"there are several classes {name} : IGame, and --entry says which one to run: {Names(found)}";
        return given != null ? $"there is no class {name} : IGame. The games of the program: {Names(all)}"
            : $"the program has several games, and none is called {name}: --entry says which one to run: {Names(all)}";
    }

    static string Names(System.Type[] games) => string.Join(", ", System.Array.ConvertAll(games, game => game.FullName));

    // Reads the arguments into options, with the rule and the errors of the player (src/player_args.c). The result is what is wrong.
    static string? Read(string[] args, LubCall call, ref LubNative.LubHostOpts options, ref string? entry, ref bool isControlled)
    {
        var seen = new System.Collections.Generic.HashSet<string>();
        var mounts = "";
        for (var i = 0; i < args.Length; i++)
        {
            var option = args[i];
            if (option == "--")
            {
                var rest = "";
                foreach (var word in args[(i + 1)..]) rest += word + "\0";
                options.args = call.Text(rest);
                break;
            }
            var takes = option switch
            {
                "--entry" => "CLASS",
                "--mount" => "PREFIX=DIR",
                "--backend" => "<backend>[:<device>]",
                "--fixed-dt" => "S",
                "--capture" => "PNG",
                "--capture-frame" => "N",
                "--state-dir" => "DIR",
                "--digest" or "--readback-fixed-latency" or "--headless" or "--control" => "",
                _ => null,
            };
            if (takes == null) return "unknown argument " + option;
            var value = "";
            if (takes != "")
            {
                if (i + 1 >= args.Length || args[i + 1] == "" || args[i + 1][0] == '-') return $"{option} needs {takes}";
                value = args[++i];
            }
            if (!seen.Add(option) && option != "--mount") return option + " is given twice";
            switch (option)
            {
                case "--entry": entry = value; break;
                case "--mount": mounts += value + "\n"; break;
                case "--backend": options.backend = call.Text(value); break;
                case "--fixed-dt":
                    if (!float.TryParse(value, CultureInfo.InvariantCulture, out options.fixed_dt) || !(options.fixed_dt > 0 && options.fixed_dt <= 0.25f)) return $"--fixed-dt needs 0 < S <= 0.25, not {value}";
                    break;
                case "--capture": options.capture_path = call.Text(value); break;
                case "--capture-frame":
                    if (!int.TryParse(value, CultureInfo.InvariantCulture, out options.capture_frame) || options.capture_frame <= 0) return $"--capture-frame needs N > 0, not {value}";
                    break;
                case "--state-dir": options.state_dir = call.Text(value); break;
                case "--digest": options.digest = true; break;
                case "--readback-fixed-latency": options.readback_fixed_latency = true; break;
                case "--headless": options.headless = true; break;
                case "--control": isControlled = true; break;
            }
        }
        if (mounts != "") options.mounts = call.Text(mounts);
        if (seen.Contains("--capture") && options.capture_frame == 0) options.capture_frame = 30;
        return isControlled && seen.Contains("--capture") ? "under --control the command run captures, not --capture" : null;
    }
}

// What the game writes, on its way to the program that drives it.
sealed unsafe class ControlledOutput(void* host) : TextWriter
{
    public override System.Text.Encoding Encoding => System.Text.Encoding.UTF8;

    public override void Write(char value) => Write(value.ToString());

    public override void Write(string? value)
    {
        using var call = LubCall.Begin();
        LubNative.lub_host_wrote(host, call.Text(value ?? ""));
    }
}
