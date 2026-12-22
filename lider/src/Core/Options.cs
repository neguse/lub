// What lider is told when it starts: its arguments (App.Args), which lub edit gives it.
//   lub edit [<Game>.csproj] [lub's options] [-- lider's arguments]
// lub edit puts the game first, as lider names it (work/<Game>.csproj), and then what follows --.
// A path is one lider can name: under work/ (the game's directory), or another mount.
//   GAME               the game to open: its .csproj. A .tcsb runs without its source
//   --entry CLASS      the entry class (if missing, the one the .csproj names)
//   --root DIR         the directory to search for the .cs files to lay out (default: the directory of the game's .csproj, or work if there is no game)
//   --open FILE        the file to zoom into at startup
//   --active           show every screen from startup and put the focus on the code
//   --size WxH         the size of the screen
//   --rewind N         the number of frames to record (default 600; 0 turns recording off)
//   --area X,Y,W,H     in non-XR, the screen area where the inspector and the focused panel go (px, top left is 0,0)
//   --diff inline      show the difference between the text and the running version inside the panel from the start
//   --drafts DIR       keep unsaved text in DIR and put it back on the next start (Drafts)
//   --follow-disk      copy files changed outside into windows that are not being edited
//   --pixel-ratio R    MainTex pixels per unit of screen coordinates (CSS px on the web)
//   --no-hints         do not show the hints of the operations (the load tag stays)
//   --no-profile       do not count the load of each line (LoadProfile)
//   --ime-log          write the steps of the kana-kanji conversion to standard output (Ime)
//   --caret-log        write where the cursor is to standard output (Lider.CaretViewport)
//   --test-file FILE   the file a test of lider (lider/tests) opens and edits; lider itself does nothing with it
// An argument lider does not know, an option without its value, a value lider cannot read, or a second GAME is an error, and lider ends (Lider.Init).
namespace LiderCore;

static class Options
{
    public static string Game = "";
    public static string Entry = "";
    public static string Root = "";
    public static string Open = "";
    public static bool Active = false;
    public static int Width = 0;
    public static int Height = 0;
    public static int Rewind = 600;
    public static bool AreaSet = false;
    public static float AreaX = 0;
    public static float AreaY = 0;
    public static float AreaW = 0;
    public static float AreaH = 0;
    public static bool InlineDiff = false;
    public static string Drafts = "";
    public static bool FollowDisk = false;
    public static float PixelRatio = 1;
    public static bool Hints = true;
    public static bool Profile = true;
    public static bool ImeLog = false;
    public static bool CaretLog = false;
    public static string TestFile = "";

    // Reads args into the fields above. "" if they are all right, else why not
    public static string Read(List<string> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (!arg.StartsWith("--"))
            {
                if (Game != "")
                    return $"a second game {arg}";
                Game = arg;
            }
            else if (Flag(arg))
                continue;
            else if (i + 1 >= args.Count)
                return arg == "--entry" || arg == "--root" || arg == "--open" || arg == "--drafts" || arg == "--test-file" || arg == "--size"
                    || arg == "--rewind" || arg == "--area" || arg == "--diff" || arg == "--pixel-ratio"
                    ? $"{arg} needs a value" : $"unknown argument {arg}";
            else
            {
                i++;
                var bad = Value(arg, args[i]);
                if (bad != "")
                    return bad;
            }
        }
        return "";
    }

    // Reads an option without a value. false if arg is none
    static bool Flag(string arg)
    {
        switch (arg)
        {
            case "--active":
                Active = true;
                return true;
            case "--follow-disk":
                FollowDisk = true;
                return true;
            case "--no-hints":
                Hints = false;
                return true;
            case "--no-profile":
                Profile = false;
                return true;
            case "--ime-log":
                ImeLog = true;
                return true;
            case "--caret-log":
                CaretLog = true;
                return true;
            default:
                return false;
        }
    }

    // Reads the value of an option that takes one: "" if it is all right, else why not
    static string Value(string option, string value)
    {
        switch (option)
        {
            case "--entry":
                Entry = value;
                break;
            case "--root":
                Root = value;
                break;
            case "--open":
                Open = value;
                break;
            case "--drafts":
                Drafts = value;
                break;
            case "--test-file":
                TestFile = value;
                break;
            case "--size":
                var size = value.SplitBy("x");
                if (size.Count != 2 || size[0].ToIntOrNull() is not { } width || size[1].ToIntOrNull() is not { } height || width <= 0 || height <= 0)
                    return $"--size {value}: give WIDTHxHEIGHT";
                Width = width;
                Height = height;
                break;
            case "--rewind":
                if (value.ToIntOrNull() is not { } frames || frames < 0)
                    return $"--rewind {value}: give a number of frames";
                Rewind = frames;
                break;
            case "--area":
                var area = value.SplitBy(",");
                if (area.Count != 4 || area[0].ToFloatOrNull() is not { } x || area[1].ToFloatOrNull() is not { } y
                    || area[2].ToFloatOrNull() is not { } w || area[3].ToFloatOrNull() is not { } h)
                    return $"--area {value}: give X,Y,W,H";
                AreaSet = true;
                AreaX = x;
                AreaY = y;
                AreaW = w;
                AreaH = h;
                break;
            case "--diff":
                if (value != "inline")
                    return $"--diff {value}: lider knows inline";
                InlineDiff = true;
                break;
            case "--pixel-ratio":
                if (value.ToFloatOrNull() is not { } ratio || ratio <= 0)
                    return $"--pixel-ratio {value}: give a number";
                PixelRatio = ratio;
                break;
            default:
                return $"unknown argument {option}";
        }
        return "";
    }
}
