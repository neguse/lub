// Runs a game on .NET: the loop of include/lub/lub_host.h around the class that is an IGame.

namespace Lub;

using System.Globalization;
using System.IO;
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
    internal static extern void lub_host_stopped(void* ctx, LubStr why);

    [DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int lub_host_exit_code(void* ctx);

    [DllImport(LubLibrary.Name, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void lub_host_destroy(void* ctx);
}

static unsafe class LubHost
{
    // The arguments are those of the player (--entry, --backend, --fixed-dt, --capture, --capture-frame, --digest, --readback-fixed-latency,
    // --headless, --state-dir, --mount), and what follows "--" is the game's.
    // Returns the exit code of the game, or 1 for arguments that the player would refuse.
    internal static int Run(string[] args)
    {
        LubLibrary.Find();
        string? entry = null;
        System.Type? game = null;
        void* host;
        using (var call = LubCall.Begin())
        {
            LubNative.LubHostOpts options = default;
            var project = System.AppContext.GetData("Lub.Project") as string;
            if ((Read(args, call, ref options, ref entry) ?? Entry(entry, Path.GetFileNameWithoutExtension(project), out game)) is { } wrong)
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
        return Loop(host, game!);
    }

    static int Loop(void* host, System.Type game)
    {
        try
        {
            var running = (IGame)System.Activator.CreateInstance(game, nonPublic: true)!;
            Call(host, running.Init);
            if (LubNative.lub_host_start(host) != 0) return LubNative.lub_host_exit_code(host);
            while (true)
            {
                float dt;
                switch (LubNative.lub_host_frame_begin(host, &dt))
                {
                    case LubNative.LubHostStep.Frame:
                        var seconds = dt;
                        Call(host, () => running.Frame(seconds));
                        LubNative.lub_host_frame_end(host);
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
            LubCall.Host = null;
            LubNative.lub_host_destroy(host);
        }
    }

    // A game that stops for a bug goes on with its next frame, as it does in the player.
    static void Call(void* host, System.Action hook)
    {
        try
        {
            hook();
        }
        catch (System.Exception stop)
        {
            using var call = LubCall.Begin();
            LubNative.lub_host_stopped(host, call.Text(stop.ToString()));
        }
    }

    // The class that is an IGame: the one that --entry names, or the one with the name of the project, or the only one. The result is what is wrong.
    static string? Entry(string? given, string? project, out System.Type? game)
    {
        var all = System.Array.FindAll(typeof(LubHost).Assembly.GetTypes(), type => type.IsClass && typeof(IGame).IsAssignableFrom(type));
        game = given != null ? System.Array.Find(all, type => type.FullName == given)
            : System.Array.Find(all, type => type.Name == project) ?? (all.Length == 1 ? all[0] : null);
        if (game != null) return null;
        if (given != null) return $"no IGame is named {given}";
        return all.Length == 0 ? "no class is an IGame"
            : "several classes are an IGame, choose one with --entry: " + string.Join(", ", System.Array.ConvertAll(all, type => type.FullName));
    }

    // Reads the arguments into options, with the rule and the errors of the player (src/player_args.c). The result is what is wrong.
    static string? Read(string[] args, LubCall call, ref LubNative.LubHostOpts options, ref string? entry)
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
                "--digest" or "--readback-fixed-latency" or "--headless" => "",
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
                    if (!float.TryParse(value, CultureInfo.InvariantCulture, out options.fixed_dt) || !(options.fixed_dt > 0)) return "--fixed-dt needs S > 0";
                    break;
                case "--capture": options.capture_path = call.Text(value); break;
                case "--capture-frame":
                    if (!int.TryParse(value, CultureInfo.InvariantCulture, out options.capture_frame) || options.capture_frame <= 0) return "--capture-frame needs N > 0";
                    break;
                case "--state-dir": options.state_dir = call.Text(value); break;
                case "--digest": options.digest = true; break;
                case "--readback-fixed-latency": options.readback_fixed_latency = true; break;
                case "--headless": options.headless = true; break;
            }
        }
        if (mounts != "") options.mounts = call.Text(mounts);
        if (seen.Contains("--capture") && options.capture_frame == 0) options.capture_frame = 30;
        return null;
    }
}
