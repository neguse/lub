// Host for .NET execution.
// Runs the loop on top of the lub host API (include/lub/lub_host.h) and calls OnInit / OnEvent / OnFrame / OnQuit of the entry class.
// App.Run(typeof(Game), args) is the entry point (template: templates/game/host/Program.cs).
#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

namespace Lub;

internal static unsafe partial class LubNative
{
    [StructLayout(LayoutKind.Sequential)]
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

    [DllImport(LubRuntime.LibName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void* lub_host_create(LubHostOpts* opts);

    [DllImport(LubRuntime.LibName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int lub_host_start(void* ctx);

    [DllImport(LubRuntime.LibName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern byte lub_host_poll_event(void* ctx, LubEventData* e);

    [DllImport(LubRuntime.LibName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern byte lub_host_frame_begin(void* ctx, float* dt);

    [DllImport(LubRuntime.LibName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void lub_host_frame_end(void* ctx, byte frameOk);

    [DllImport(LubRuntime.LibName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern byte lub_host_quit_requested(void* ctx);

    [DllImport(LubRuntime.LibName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int lub_host_exit_code(void* ctx);

    [DllImport(LubRuntime.LibName, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void lub_host_destroy(void* ctx);
}

public static unsafe partial class App
{
    /// <summary>Runs the runtime with the static methods of the entry class (a static class).
    /// OnFrame is required; OnInit / OnEvent / OnQuit / OnError are optional.
    /// args are the same as the player's (--backend, --fixed-dt, --capture, --capture-frame, --digest,
    /// --readback-fixed-latency, --headless, --state-dir, --mount), and what follows "--" is the game's (App.Args).
    /// There is no project at run time, so the game's relative paths go to the working directory, and its mounts are cs-lib and those --mount gives.
    /// Returns the exit code given to Quit, or 1 for an argument the player would refuse.
    /// </summary>
    public static int Run(Type entry, string[]? args = null)
    {
        var flags = BindingFlags.Public | BindingFlags.Static;
        var onInit = entry.GetMethod("OnInit", flags, Type.EmptyTypes);
        var onEvent = entry.GetMethod("OnEvent", flags, new[] { typeof(EventData) });
        var onFrame = entry.GetMethod("OnFrame", flags, new[] { typeof(float) })
            ?? throw new ArgumentException($"{entry.Name}: static OnFrame(float) is required");
        var onQuit = entry.GetMethod("OnQuit", flags, Type.EmptyTypes);
        var onError = entry.GetMethod("OnError", flags, new[] { typeof(string) });
        if (onError != null && onError.ReturnType != typeof(ErrorAction))
            throw new ArgumentException($"{entry.Name}: OnError must return ErrorAction");
        return Run(
            onInit == null ? null : (Action)Delegate.CreateDelegate(typeof(Action), onInit),
            onEvent == null ? null : (Action<EventData>)Delegate.CreateDelegate(typeof(Action<EventData>), onEvent),
            (Action<float>)Delegate.CreateDelegate(typeof(Action<float>), onFrame),
            onQuit == null ? null : (Action)Delegate.CreateDelegate(typeof(Action), onQuit),
            args,
            onError == null ? null : (Func<string, ErrorAction>)Delegate.CreateDelegate(typeof(Func<string, ErrorAction>), onError));
    }

    /// <summary>Finds the entry class (the only class with a static OnFrame) in the assembly and runs it.
    /// If args contain --entry CLASS (MyGame.Game with a namespace), runs that class (same as --entry of the tcs VM player).
    /// </summary>
    public static int Run(Assembly assembly, string[]? args = null)
    {
        args ??= Array.Empty<string>();
        string? name = null;
        var rest = new List<string>();
        var seen = new HashSet<string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] != "--entry")
                rest.Add(args[i]);
            else if ((name = OptionValue(args, ref i, "CLASS", seen)) == null)
                return 1;
        }
        if (name != null)
            return Run(assembly.GetType(name) ?? throw new ArgumentException($"no entry class {name}"), rest.ToArray());
        Type? found = null;
        foreach (var t in assembly.GetTypes())
        {
            if (!t.IsClass || !t.IsAbstract || !t.IsSealed) continue; // static class
            if (t.GetMethod("OnFrame", BindingFlags.Public | BindingFlags.Static, new[] { typeof(float) }) == null) continue;
            if (found != null)
                throw new ArgumentException($"entry class is ambiguous: {found.Name} and {t.Name}");
            found = t;
        }
        if (found == null) throw new ArgumentException("no static class with OnFrame(float)");
        return Run(found, args);
    }

    // The value of the option at args[i], or null after an error line when it is missing, empty or starts with '-', or when the option was given before (seen):
    // the same rule and errors as the tcs VM player and a tcs C game (src/player_args.c) give
    private static string? OptionValue(string[] args, ref int i, string what, HashSet<string> seen)
    {
        var option = args[i];
        if (i + 1 >= args.Length || args[i + 1].Length == 0 || args[i + 1][0] == '-')
        {
            Console.Error.WriteLine($"lub: {option} needs {what}");
            return null;
        }
        if (!seen.Add(option))
        {
            Console.Error.WriteLine($"lub: {option} is given twice");
            return null;
        }
        return args[++i];
    }

    public static int Run(Action? onInit, Action<EventData>? onEvent, Action<float> onFrame,
        Action? onQuit, string[]? args = null, Func<string, ErrorAction>? onError = null)
    {
        LubRuntime.EnsureNative();
        var a = LubRuntime.Arena.Begin();
        void* ctx;
        try
        {
            LubNative.LubHostOpts opts = default;
            args ??= Array.Empty<string>();
            var seen = new HashSet<string>();
            var mounts = "";
            for (var i = 0; i < args.Length; i++)
            {
                var option = args[i];
                // What follows is the game's (App.Args), each followed by a NUL
                if (option == "--")
                {
                    var rest = "";
                    foreach (var arg in args[(i + 1)..])
                        rest += arg + "\0";
                    opts.args = a.Str(rest);
                    break;
                }
                // --mount may be given any number of times
                if (option == "--mount")
                    seen.Remove(option);
                var what = option switch
                {
                    "--mount" => "PREFIX=DIR",
                    "--backend" => "<backend>[:<device>]",
                    "--fixed-dt" => "S",
                    "--capture" => "PNG",
                    "--capture-frame" => "N",
                    "--state-dir" => "DIR",
                    _ => null,
                };
                var value = what == null ? "" : OptionValue(args, ref i, what, seen);
                if (value == null)
                    return 1;
                switch (option)
                {
                    case "--backend":
                        opts.backend = a.Str(value);
                        break;
                    case "--fixed-dt":
                        opts.fixed_dt = float.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                        break;
                    case "--capture":
                        opts.capture_path = a.Str(value);
                        if (opts.capture_frame == 0) opts.capture_frame = 30;
                        break;
                    case "--capture-frame":
                        opts.capture_frame = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                        break;
                    case "--digest":
                        opts.digest = true;
                        break;
                    case "--readback-fixed-latency":
                        opts.readback_fixed_latency = true;
                        break;
                    case "--headless":
                        opts.headless = true;
                        break;
                    case "--state-dir":
                        opts.state_dir = a.Str(value);
                        break;
                    case "--mount":
                        mounts += value + "\n";
                        opts.mounts = a.Str(mounts);
                        break;
                    default:
                        Console.Error.WriteLine($"lub: unknown argument {option}");
                        return 1;
                }
            }
            ctx = LubNative.lub_host_create(&opts);
        }
        finally
        {
            a.End();
        }
        if (ctx == null)
        {
            Console.Error.WriteLine("lub: runtime init failed");
            return 1;
        }
        LubRuntime.Ctx = ctx;
        try
        {
            Guard(onInit, "OnInit", onError);
            if (LubNative.lub_host_quit_requested(ctx) == 0 && LubNative.lub_host_start(ctx) != LubNative.LUB_OK)
            {
                Console.Error.WriteLine("lub: " + LubRuntime.Str(LubNative.lub_last_error(ctx)));
                App.Quit(1);
            }
            while (LubNative.lub_host_quit_requested(ctx) == 0)
            {
                LubNative.LubEventData e;
                while (LubNative.lub_host_poll_event(ctx, &e) != 0)
                {
                    if (e.kind == (int)EventKind.Quit) break;
                    if (onEvent != null)
                    {
                        var ev = LubNative.From_LubEventData(&e);
                        Guard(() => onEvent(ev), "OnEvent", onError);
                    }
                }
                if (LubNative.lub_host_quit_requested(ctx) != 0) break;
                float dtRaw = 0f;
                if (LubNative.lub_host_frame_begin(ctx, &dtRaw) == 0)
                {
                    Thread.Sleep(16);
                    continue;
                }
                float dt = dtRaw;
                var frameOk = Guard(() => onFrame(dt), "OnFrame", onError);
                LubNative.lub_host_frame_end(ctx, frameOk ? (byte)1 : (byte)0);
            }
            Guard(onQuit, "OnQuit", onError);
            return LubNative.lub_host_exit_code(ctx);
        }
        finally
        {
            LubRuntime.Ctx = null;
            LubNative.lub_host_destroy(ctx);
        }
    }

    // Game exceptions are stopped at the callback boundary and logged, and the entry's OnError decides what to do (Log if there is none).
    // If OnError itself fails or returns anything other than Log, Abort (exits with exit code 1).
    // Same as the tcs VM player.
    // true if f ran to the end.
    private static bool Guard(Action? f, string what, Func<string, ErrorAction>? onError)
    {
        if (f == null) return true;
        try
        {
            f();
            return true;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"lub: error in {what}: {e}");
            var action = ErrorAction.Log;
            if (onError != null)
            {
                try
                {
                    action = onError(e.Message);
                }
                catch (Exception e2)
                {
                    Console.Error.WriteLine($"lub: error in OnError: {e2}");
                    action = ErrorAction.Abort;
                }
            }
            if (action != ErrorAction.Log) App.Quit(1);
            return false;
        }
    }
}
