// lider: `lub edit Game.csproj` runs it. It runs the game as an app of its own (OpenGame), shows its picture, and draws the space with the code on top.
// What each part does is in the file of its name; here is what they do together: what a frame does, who gets an input, and what the commands do.
// The windows and where they are seen are in Stage, which each part is handed. What a part wants to have done by another one, it returns.
// How lider is used is in ../README.md.
using Lub;
using Lubx;
using LiderCore;
using LiderEditor;

class Lider : IGame
{
    public Stage Stage = new Stage { };
    public OpenGame Game = new OpenGame { };
    // Number of times the game took in saved source
    public int Reloads = 0;

    // What is known about the code: its files and declarations, the values of its fields in the game, and what its lines cost
    public Search Search = new Search { };
    public FieldValues Fields = new FieldValues { };
    public LoadProfile Costs = new LoadProfile { };
    // How often the declarations are read again while nobody looks for them (frames), and the frames until then
    const int RereadFrames = 15;
    int rereadIn = 0;

    // What is seen
    public GameWindows Pictures = new GameWindows { };
    TimelineView Timeline = new TimelineView { };
    public CodePanels Panels = new CodePanels { };
    public CodeHandles Handles = new CodeHandles { };
    public InspectorPanel Inspector = new InspectorPanel { };
    public Titles Titles = new Titles { };
    public Edges Edges = new Edges { };
    public ScreenTags Tags = new ScreenTags { };
    public OnScreenKeyboard Keyboard = new OnScreenKeyboard { };
    public Palette Palette = new Palette { };
    HintPanel Hints = new HintPanel { };
    public Effects Effects = new Effects { };
    public Fonts Fonts = new Fonts { };

    // What the user moves and asks with
    Hands Hands = new Hands { };
    public Slide Slide = new Slide { };
    public Picks Picks = new Picks { };

    // What has a name, or is kept in a file
    public Arrangements Arrangements = new Arrangements { };
    SavedStates States = new SavedStates { };
    KeyFile Keys = new KeyFile { };
    public RecordingLog Log = new RecordingLog { };

    public void Init()
    {
        var error = Options.Read(App.Args());
        if (error != "")
        {
            Console.WriteLine($"lider: {error} (lider's arguments are at the top of lider/src/Core/Options.cs)");
            App.Quit(1);
            return;
        }
        if (Options.Width > 0)
            App.Config(new ConfigOptions { Width = Options.Width, Height = Options.Height });
        Costs.Enabled = Options.Profile;
        Game.Project = Options.Game != "" ? Paths.Normalize(Options.Game) : "";
        Pictures.Init(Stage, Game);
        Inspector.Init();
        Keyboard.Init();
        Palette.Init(Search);
        Hints.Init();
        Slide.Area = Options.Area;
        // Show the difference between the text and the running version inside the panel (inline) from the start (can be switched with the command code:diff-side)
        if (Options.InlineDiff)
            Panels.Beside = false;
        // From the start, also while lider is not shown, so that one can go back to frames before the pause.
        // The whole state of the game is copied before each of its steps, which makes every frame heavier by that much
        Game.Keep(Options.Rewind);
        var work = Stage.Work;
        work.OpenFolder(Options.Root != "" ? Paths.Normalize(Options.Root) : Game.Dir());
        work.Editor.Project = Game.Project;
        // The columns and lines of the editor are those of the characters that lider draws
        work.Editor.Metrics.CellW = Fonts.Plain().CellW;
        work.Editor.Metrics.LineH = Fonts.Plain().LineH;
        work.Screens = [Stage.Backdrop, work.CodeScreen, Palette.Screen, Hints.Screen, Keyboard.Desk];
        // At startup show only the game and put focus on the game (with --active, show everything from the start and put focus on Code)
        SetHidden(true);
        if (Options.Active)
            FocusCode();
        Arrangements.Init(work, Stage.Backdrop);
        ListCommands();
        _ = Arrange(Arrangements.SideBySide);
        if (work.Drafts is { } drafts)
            drafts.Restore(work);
        // If lider started over (a change of its own code that its state cannot live on in), restore the panels from before that
        if (Session.Restore(work, Sys.Seconds()))
            return;
        if (Options.Open != "")
            work.FocusOn(Options.Open);
    }

    // ---- The frame

    public void Frame(float dt)
    {
        var w = Stage.Work;
        // The last frame before lider ends or starts over
        if (App.Quitting())
            Session.Save(w, Sys.Seconds());
        foreach (var e in Input.Events())
            TakeEvent(e);
        TakeAnswer(w);
        Handles.Step(w, Input.Focused(), Stage.Hidden || Search.Shown || Stage.Eye.InXr);
        StepGame(w, dt);
        TakeNews(w);
        if (Stage.Hidden || !Quad3d.Ensure())
            return;
        Prepare(w, dt);
        if (Xr.Active())
            DrawEyes(w, dt);
        else
            DrawDisplay(w, dt);
    }

    // Runs the versions of the game by one frame, and copies their pictures to the display
    void StepGame(Workspace w, float dt)
    {
        var (width, height) = Gfx.Size();
        var display = !Xr.Active();
        if (display)
            Stage.Eye.Stand(width, height);
        Stage.PutAway();
        GameWindows.Watch(w, Game);
        Stage.Project(width, height);
        var pulled = Handles.Give(Search, Fields);
        Game.Pull(pulled.Texts, pulled.Values, pulled.IsSaved);
        // The keyboard is with the game while its window has the focus, the mouse while it is on its picture
        var mouse = Input.MousePos();
        Pictures.Point(Stage, Game, mouse.X, mouse.Y);
        Pictures.Step(Stage, Game, Fonts.OnPanels(Stage.Eye.Unrolled()).Density, w.OnGame(), MouseForGame(w, mouse.X, mouse.Y), dt);
        // XR draws only to the eyes (DrawScene)
        if (display)
            ScreenView.Draw(w.Screens, width, height, w.InSpace is { } behind ? behind.Content.Picture() : null);
        Timeline.Step(Game, dt);
        if (display)
            Timeline.Draw(TimelinePlace(), width, height);
    }

    // Takes what happened to the game, and what was read from files. It goes on while only the game is shown
    void TakeNews(Workspace w)
    {
        var change = Game.Saved.Changed();
        if (change.Reloaded)
        {
            Reloads++;
            w.Reloaded(change.Restarted, change.Notes, path => Game.Saved.GivenFor(path));
        }
        if (change.Errors is { } errors)
            w.TakeErrors(errors);
        Game.EndStep();
        Stage.FitCode();
        Inspector.Board.Lapse();
        if (Arrangements.Load(w))
            ListCommands();
        Keys.Load(w.Editor.Keymap);
        Inspector.Arrange(Stage, Slide.Area != null);
        Inspector.TakeTrace(w, Game);
        Costs.Refresh(Game.Watched());
        Costs.Viewing = Inspector.Board.Shown && Inspector.Board.Load;
        Log.TakeFocus(!w.OnGame() && !Search.Shown && w.Focus() is { } typed ? typed.Path() : "");
    }

    // Brings everything that is seen up to date: the textures, which are drawn outside the pass to the display, and the places of the windows
    void Prepare(Workspace w, float dt)
    {
        PanelView.DeclareShaders();
        Effects.Cues.Declare();
        Stage.Fade(dt);
        w.Tick(dt);
        w.Sync();
        if (Picks.Take(w, Search) is { } drawn)
            GoToDrawn(w, drawn);
        Fields.Refresh(Game);
        Inspector.FollowScope(Game, Fields);
        if (Search.Shown || Inspector.Board.Shown || rereadIn == 0)
        {
            Search.Refresh(w);
            rereadIn = RereadFrames;
        }
        rereadIn--;
        var text = Fonts.OnPanels(Stage.Eye.Unrolled());
        // The hints have their own characters. Declared in every frame, also when no hint is drawn
        Fonts.Plain().Glyphs.Ensure();
        Panels.Prepare(Stage, text, Search, Fields, Costs, Notices());
        Stage.Arrange();
        Inspector.Board.Prepare(text, Game.Watched(), w, Search, Fields, Costs);
        Titles.Prepare(Stage, Game, Effects, text);
        Tags.Prepare(Stage, Game, text);
        Keyboard.Prepare(w, text);
        Palette.Prepare(Stage, Search, text);
        Stage.Step(dt);
        Effects.Step(Stage, Panels, Game.Paused(), dt);
    }

    // Outside XR: what the mouse does where it is, and the scene over the pictures on the display
    void DrawDisplay(Workspace w, float dt)
    {
        var mouse = Input.MousePos();
        var ray = Stage.Eye.RayAt(mouse.X, mouse.Y);
        var forGame = MouseForGame(w, mouse.X, mouse.Y);
        var onHandle = Handles.IsOn(mouse.X, mouse.Y);
        if (!forGame && !onHandle && Input.MouseDown(MouseButton.Right) && !Stage.Grab.Holding() && Tags.Held == null)
            Slide.Drag(Stage, Input.MouseDelta().X);
        Slide.Step(Stage, Inspector, Panels.OldW(Stage), dt);
        Keyboard.Point(Stage, 0, null);
        Keyboard.Point(Stage, 1, ray);
        Handles.Point(null, null);
        if (forGame)
        {
            HideHints();
            ShowGameHints(w);
        }
        else if (onHandle)
        {
            HideHints();
            ShowHandleHints(w, mouse);
        }
        else
        {
            var bare = Game.Paused() && !Search.Shown && Inspector.At(Stage, ray) == null && Stage.TitleAt(ray) == null && Stage.CodeAt(ray) == null;
            Picks.Rest(Stage, Game, Pictures, bare, mouse.X, mouse.Y, dt);
            ShowHints(w, ray);
            if (!Panels.Holding() && HitAlone(ray) is { } hit)
                Handles.Point(hit.Window, Panels.PlaceAt(w, hit));
        }
        Handles.Prepare(Stage, Fonts, dt);
        Gfx.BeginPass(new PassOptions { Target = Gfx.MainTex, Load = GfxLoadAction.Load });
        DrawScene(w, Stage.Eye.World);
        Handles.Draw(Stage, Fonts);
        Gfx.EndPass();
    }

    // In XR: what the hands do, and the scene for each eye
    void DrawEyes(Workspace w, float dt)
    {
        var eyes = Stage.Eye.Look();
        if (eyes.Count == 0)
            return;
        StepHands(w, dt);
        foreach (var eye in eyes)
        {
            // On top of a game that is placed in Space and draws to the eyes itself, else on black
            Gfx.BeginPass(new PassOptions { Target = eye.Target, Load = w.InSpace != null ? GfxLoadAction.Load : GfxLoadAction.Clear, ClearColor = new Color(0, 0, 0) });
            DrawScene(w, Stage.Eye.Through(eye));
            Gfx.EndPass();
        }
    }

    // Draws the space, from the back to the front
    public void DrawScene(Workspace w, Mat4 vp)
    {
        var world = new Canvas(vp, Stage.Eye.Around(), Stage.Opacity);
        Effects.DrawCold(world);
        // Zen dims the game
        if (Stage.ZenShown())
            Quad3d.CurvedSolid(world, new Color(0, 0, 0, 0.55f), 0, 0, Space.R + 2, 2 * Math.PI * (Space.R + 2), 40);
        Panels.DrawLight(Stage, world);
        // Flat screens are behind the code. Outside XR their pictures are on the display already
        if (Stage.Eye.InXr)
            ScreenView.DrawFlat(Stage, world);
        foreach (var screen in w.Screens)
            if (screen.Shown && screen.OnPlane())
                foreach (var window in screen.Windows)
                    if (window.Content is not Code)
                        Titles.Draw(Stage, window, world);
        foreach (var (window, m) in Stage.Motions.Pairs())
        {
            Panels.Draw(Stage, window, m, Effects.ShakeOf(m), Effects.AlarmOf(m), world);
            Titles.Draw(Stage, window, world);
            Panels.DrawOld(Stage, window, m, world);
            if (Effects.DrawOn(Stage, Panels, window, m, world) is { } caret && window == w.FocusWindow)
            {
                var on = Stage.Eye.CanvasOf(Stage.ScreenFor(window), world);
                Log.TakeCaret(Stage.Eye.PxOf(on.Vp, caret.Top), Stage.Eye.PxOf(on.Vp, caret.Bottom));
            }
            Panels.DrawCover(Stage, window, m, world);
        }
        // Pictures of the game on screens around the viewer
        foreach (var screen in w.Screens)
            if (screen.Shown && !screen.OnPlane())
                foreach (var window in screen.Windows)
                    if (ScreenView.DrawRound(Stage, screen, window, world))
                        Titles.Draw(Stage, window, world);
        // What flies goes with the row of the code windows
        var row = Stage.Eye.CanvasOf(w.CodeScreen, world);
        Effects.DrawFlying(row);
        if (Inspector.DrawRound(Stage, world))
            Titles.Draw(Stage, Inspector.Window, world);
        Effects.DrawFront(Stage, row);
        Edges.Draw(Stage, world);
        Keyboard.Draw(Stage, world);
        Tags.Draw(Stage, world);
        // In front of the keyboard, on which the hands type
        if (Stage.Eye.InXr)
            Hands.Draw(Stage, world);
        Hints.Draw(Stage, world);
        Palette.Draw(Stage, world);
    }

    // Where the bar of the recorded frames is on the display (null if not shown)
    public PixelRect? TimelinePlace() => Timeline.Place(Game, Pictures.Saved.ContentRect, Slide.Area, Gfx.Size().Height);

    // ---- Who gets an input

    // The keyboard goes to the window that has the focus, and the mouse to what it points at
    public void TakeEvent(InputEvent e)
    {
        switch (e)
        {
            case KeyDownEvent key: KeyDown(key); break;
            case KeyUpEvent key: KeyUp(key); break;
            case MouseDownEvent mouse: MouseDown(mouse); break;
            case MouseUpEvent mouse: MouseUp(mouse); break;
            case MouseMoveEvent mouse: MouseMove(mouse); break;
            case MouseWheelEvent mouse: MouseWheel(mouse); break;
            // lider looks at Gfx.Size in every frame, and lub tells the game the size of its own picture
            case WindowResizeEvent: break;
        }
    }

    public void KeyDown(KeyDownEvent key)
    {
        var w = Stage.Work;
        w.SetMods(key.Mods);
        var repeated = w.Repeated(key.Key, true);
        w.Editor.IsHeld = repeated;
        if (Handles.KeyDown(w, key, repeated))
            return;
        if (w.OnGame())
        {
            // While focus is on the game, the only key lider takes is the one that brings focus back
            if (!LeavesGame(key.Key, key.Plain))
                Game.Send(key);
            else if (!repeated)
                FocusCode();
            return;
        }
        if (Search.Shown && SearchKey(w, key))
        {
            TakeAnswer(w);
            return;
        }
        // Keys become commands through the table (Keymap). Keys that do not become commands go into the focused Code
        w.Type(key.Key, key.Typed, key.Plain, name => RunByKey(name, repeated));
    }

    public void KeyUp(KeyUpEvent key)
    {
        var w = Stage.Work;
        w.SetMods(key.Mods);
        _ = w.Repeated(key.Key, false);
        w.Editor.Release();
        if (!Handles.KeyUp(key.Key) && w.OnGame() && !LeavesGame(key.Key, key.Plain))
            Game.Send(key);
    }

    // Whether the key moves focus between the game and Code
    bool LeavesGame(Key key, int plain) =>
        Keymap.NameOf(key, plain) is { } name && Stage.Work.Editor.Keymap.Binds(Stage.Work.Editor.Mods.Stroke(name), "focus:game");

    // A key while search is shown. Returns true if the search took it (modifier keys go on to Workspace)
    bool SearchKey(Workspace w, KeyDownEvent pressedKey)
    {
        var key = pressedKey.Key;
        if (key == Key.LeftShift || key == Key.RightShift || key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt)
            return false;
        // While waiting for a key, bind it to the selected command
        if (Search.KeyFor() is { } command)
        {
            var refused = KeyFile.Take(w.Editor, command, pressedKey);
            if (refused != "")
                Search.Prompt = refused;
            else
                Search.Cancel(w);
            return true;
        }
        // The key that moves focus to the game works even while search is shown (search is closed)
        if (LeavesGame(key, pressedKey.Plain))
            return false;
        if (key == Key.Escape || (w.Editor.Mods.Ctrl && key == Key.P))
            Search.Cancel(w);
        else if (key == Key.Enter)
            Search.Commit(w);
        else if (key == Key.Up)
            Search.Move(w, -1);
        else if (key == Key.Down)
            Search.Move(w, 1);
        else if (key == Key.Backspace)
            Search.Backspace(w);
        else if (!w.Editor.Mods.Ctrl && pressedKey.Typed != 0)
            Search.Type(w, Texts.CharOf(pressedKey.Typed));
        return true;
    }

    // Does what was chosen in the search or answered to it
    void TakeAnswer(Workspace w)
    {
        if (Search.TakeAnswer() is not { } answer)
            return;
        switch (answer)
        {
            case ChosenCommand chosen:
                _ = Run(chosen.Name);
                break;
            case Reply reply:
                TakeReply(w, reply.Question, reply.Text);
                break;
        }
    }

    void TakeReply(Workspace w, Question question, string text)
    {
        switch (question)
        {
            case AskedName asked:
                switch (asked)
                {
                    case AskedName.Command: Search.Ask(w, KeyFile.PromptFor(w.Editor.Keymap, text), new AskedKey(text)); break;
                    case AskedName.Arrangement: RecordArrangement(text); break;
                    case AskedName.State: SaveState(text); break;
                }
                break;
            case AskedValue asked:
                SetValue(asked.Path, text);
                break;
            // KeyFile takes the key for this one
            case AskedKey:
                break;
        }
    }

    // Whether the mouse at the display point (x, y) is with the game: while the game runs, wherever nothing of lider is under it.
    // While the game is paused, lider has the mouse on the picture too, to look up the code that drew it
    bool MouseForGame(Workspace w, float x, float y)
    {
        if (Stage.Hidden)
            return true;
        if (Stage.Eye.InXr)
            return w.OnGame();
        if (Pictures.Held)
            return true;
        if (Handles.IsOn(x, y))
            return false;
        if (Game.Paused() || Panels.Holding() || Edges.Holding() || Stage.Grab.Holding() || Tags.Held != null)
            return false;
        return !OverLider(w, Stage.Eye.RayAt(x, y));
    }

    // Whether the ray points at a lider element (a window, its title and edges, the search board)
    bool OverLider(Workspace w, Ray ray)
    {
        return Search.Shown || Keyboard.UvAt(Stage, ray) != null || Tags.At(Stage, ray) != null || Tags.OnSpaceTag(Stage, ray) || Inspector.At(Stage, ray) != null || Stage.TitleAt(ray) != null || Stage.CodeAt(ray) != null
            || Edges.At(Stage, ray) != null;
    }

    public void MouseDown(MouseDownEvent mouse)
    {
        var w = Stage.Work;
        var at = mouse.Position;
        // They are in front of everything
        if (Handles.Press(w, mouse.Button, at.X, at.Y))
            return;
        // Where a press goes is decided by what it points at when it starts
        Pictures.Held = false;
        Pictures.Held = MouseForGame(w, at.X, at.Y);
        if (Pictures.Held)
        {
            // Pressing the game image also moves focus to the game: to the pressed image window (the version lider looks at also becomes that version)
            Pictures.Point(Stage, Game, at.X, at.Y);
            if (Pictures.Pointed is { } image && w.Focused() != image)
                w.FocusTo(image);
            else if (!w.OnGame())
                FocusGame();
            Game.Send(mouse);
            return;
        }
        if (Search.Shown)
        {
            // Pressing on a board does not reach the panel below it
            var onBoard = !Stage.Eye.InXr && Palette.OnSearch(at.X, at.Y);
            Search.Cancel(w);
            if (onBoard)
                return;
        }
        if (mouse.Button == MouseButton.Left)
        {
            var open = Handles.Opened;
            ClickAt(at.X, at.Y);
            // A press beside what is open puts it away. One on the game does not: that is played on
            if (Handles.Opened == open)
                Handles.Close(w);
        }
        else if (mouse.Button == MouseButton.Middle)
            PickAt(at.X, at.Y);
        // On a screen's name tag, grab the screen. Otherwise, grab the window pointed at
        else if (mouse.Button == MouseButton.Right && !Stage.Eye.InXr && !Tags.Grab(Stage, Stage.Eye.RayAt(at.X, at.Y)))
            GrabAt(w, at.X, at.Y);
    }

    public void MouseUp(MouseUpEvent mouse)
    {
        var w = Stage.Work;
        if (Handles.HasMouse() && mouse.Button == MouseButton.Left)
        {
            Handles.LetGo(w);
            return;
        }
        var forGame = MouseForGame(w, mouse.Position.X, mouse.Position.Y);
        Pictures.Held = false;
        if (forGame)
        {
            Pictures.Point(Stage, Game, mouse.Position.X, mouse.Position.Y);
            Game.Send(mouse);
        }
        else if (mouse.Button == MouseButton.Right)
        {
            if (Tags.Held != null)
                Tags.Held = null;
            else if (!Stage.Eye.InXr)
                Stage.Grab.Release();
        }
        else if (mouse.Button == MouseButton.Left)
        {
            if (Edges.Holding())
                Edges.Release();
            else
                Panels.Release();
        }
    }

    public void MouseMove(MouseMoveEvent mouse)
    {
        var w = Stage.Work;
        var at = mouse.Position;
        if (Handles.HasMouse())
            Handles.Move(at, mouse.Delta);
        else if (MouseForGame(w, at.X, at.Y))
        {
            Pictures.Point(Stage, Game, at.X, at.Y);
            Game.Send(mouse);
        }
        else if (Tags.Held != null)
            Tags.Drag(Stage, Stage.Eye.RayAt(at.X, at.Y));
        else if (Stage.Grab.Window is { } held && !Stage.Eye.InXr)
        {
            if (Stage.Eye.Meet(Stage.ScreenFor(held), Stage.Eye.RayAt(at.X, at.Y)) is { } point)
                Stage.Grab.Move(point.X, point.Y);
        }
        else if (Edges.Holding())
            Edges.Drag(Stage, Stage.Eye.RayAt(at.X, at.Y));
        else if (Panels.Holding())
            Panels.Drag(Stage, Stage.Eye.Pointed(at.X, at.Y));
    }

    public void MouseWheel(MouseWheelEvent mouse)
    {
        var w = Stage.Work;
        var at = Input.MousePos();
        var notches = mouse.Delta.Y;
        var ray = Stage.Eye.Pointed(at.X, at.Y);
        if (Handles.Wheel(at.X, at.Y, notches))
            return;
        if (MouseForGame(w, at.X, at.Y))
            Game.Send(mouse);
        else if (Tags.Held is { } screen)
            screen.SetDepth(screen.Radius() / Math.Pow(1.1f, notches));
        else if (Stage.Grab.Holding() && !Stage.Eye.InXr)
            Stage.Grab.Zoom(notches);
        // On a panel, scroll; with Ctrl held, change the field of view to zoom in
        else if (!w.Editor.Mods.Ctrl && Inspector.At(Stage, ray) != null)
            Inspector.Board.Scroll -= notches * 3;
        else if (!w.Editor.Mods.Ctrl && !Stage.Eye.InXr && Stage.CodeAt(ray) is { } hit)
            w.Editor.Scroll(hit.Window.Code().View(), hit.Px().X, hit.Px().Y, notches);
        else
            Stage.Eye.Zoom(notches);
    }

    // What the controllers do. While the focus is on the game, only the on-screen keyboard is pressed, so that the key that brings the focus back can be typed
    void StepHands(Workspace w, float dt)
    {
        var pointer = Hands.Pointer(Stage);
        Hands.Aim(Stage);
        if (Hands.KeyboardPressed())
            Keyboard.Keys.Shown = !Keyboard.Keys.Shown;
        for (var hand = 0; hand < 2; hand++)
            Keyboard.Point(Stage, hand, Hands.RayOf(Stage, hand));
        var typing = w.OnGame();
        for (var hand = 1; hand >= 0; hand--)
        {
            var move = Hands.Trigger(Stage, hand, typing);
            if (move == TriggerMove.Released)
                Panels.Release();
            if (Hands.RayOf(Stage, hand) is not { } ray)
                continue;
            if (move == TriggerMove.Pressed && !TypeOnScreen(hand, ray) && !typing)
                _ = Click(w, ray);
            else if (move == TriggerMove.Held && !typing)
                Panels.Drag(Stage, ray);
        }
        if (w.OnGame())
        {
            HideHints();
            return;
        }
        if (!Search.Shown)
            w.Look(Stage.CodeAt(Stage.Eye.Gaze) is { } seen ? seen.Window : null, dt);
        Hands.Grab(Stage, pointer);
        if (Hands.InspectorPressed())
            Inspector.Board.Shown = !Inspector.Board.Shown;
        // The stick scrolls the inspector while the pointer is on it, else the focused window
        var notches = Hands.Notches(dt);
        if (Inspector.At(Stage, pointer) != null)
            Inspector.Board.Scroll -= notches * 3;
        else if (notches != 0 && w.FocusWindow is { } focus)
            focus.Code().View().Scroll(notches);
        var steps = Hands.FrameSteps(Game.Position() >= 0, dt);
        if (steps < 0)
            Game.StepBack();
        else if (steps > 0)
            Game.StepForward();
        ShowHints(w, pointer);
    }

    // Presses the key of the on-screen keyboard at which a pointer points, the same as a key of a real one. false if ray does not hit it
    bool TypeOnScreen(int pointer, Ray ray)
    {
        if (Keyboard.Press(Stage, pointer, ray) is not { } events)
            return false;
        foreach (var e in events)
            TakeEvent(e);
        return true;
    }

    // ---- What a press does

    // Clicks at screen (x, y) (in VR, the head direction)
    public void ClickAt(float x, float y)
    {
        var w = Stage.Work;
        // Pressing the Space tag returns the game placed in Space to the window on its original screen
        if (Tags.OnSpaceTag(Stage, Stage.Eye.Pointed(x, y)))
        {
            w.TakeFromSpace();
            return;
        }
        // What was drawn there in the paused game is looked up when nothing of lider is in front
        if (!Click(w, Stage.Eye.Pointed(x, y)) && Game.Paused())
            Picks.Ask(Stage, Game, Pictures, x, y, false);
    }

    // Finds the code that drew the game object behind, even if a code board is in front (middle button). Works only while the game is paused
    public void PickAt(float x, float y)
    {
        if (Game.Paused())
            Picks.Ask(Stage, Game, Pictures, x, y, false);
    }

    // At the pointed place, does one of the following: a title mark runs its action (close, move to Space); a tab shows that tab; a title moves focus to that window; a panel moves focus to it and moves the cursor. false if nothing of lider is there
    public bool Click(Workspace w, Ray ray)
    {
        if (TypeOnScreen(1, ray))
            return true;
        if (Inspector.At(Stage, ray) is { } uv)
        {
            // Focus moves to the pressed window (if a line that jumps to code is pressed, focus moves to the opened Code)
            w.FocusTo(Inspector.Window);
            if (Inspector.Board.Load)
                Inspector.PressLoad(w, Costs, Search, uv);
            else if (Inspector.PressTree(w, Game, Fields, Search, uv) is { } row)
                EditValue(w, row.Key, row.Text);
            return true;
        }
        if (Edges.At(Stage, ray) is { } edge)
        {
            // A Code window with its own size also takes focus when dragged. Dragging a section border does not move focus
            if (edge.Window.Content is Code && Stage.ScreenFor(edge.Window).Layout is Strip)
                w.FocusTo(edge.Window);
            Edges.Grab(edge);
            return true;
        }
        if (Stage.TitleAt(ray) is { } head)
        {
            var title = Titles.Of(Stage, Game, Effects, head.Window);
            var mark = title.MarkAt(head.Uv.X);
            if (mark == TitleView.Close)
                Close(w, head.Window);
            else if (mark == TitleView.ToSpace)
                w.PutInSpace(head.Window);
            else if (title.TabAt(head.Uv.X) >= 0)
                ShowTab(head.Window, title.TabAt(head.Uv.X));
            else
                w.FocusTo(head.Window);
            return true;
        }
        if (Stage.CodeAt(ray) is { } hit)
        {
            var pressed = Stage.Eye.InXr ? null : Panels.PlaceAt(w, hit);
            // The hand that plays keeps the keyboard at the game, and a square is none of the text
            if (pressed is { } value && (value.IsColor || w.OnGame()))
            {
                Handles.Open(w, hit.Window, value);
                return true;
            }
            w.FocusTo(hit.Window);
            if (Panels.MarkAt(w, hit) is { } instance)
            {
                if (instance.Id != "")
                    Inspector.ToggleInstance(Game, Fields, instance.Class, instance.Id);
                else
                    Fields.NextPage(instance.Class);
            }
            // While paused, pressing the value after a line rewrites that value
            else if (Game.Paused() && Panels.ValueAt(w, hit) is { } field)
                EditValue(w, field.Path, field.Text);
            else
            {
                // The number is text like any other, so the cursor goes there too
                Panels.Press(w, hit, name => RunByKey(name, false));
                if (pressed is { } number)
                    Handles.Open(w, hit.Window, number);
            }
            return true;
        }
        return false;
    }

    // The text of a code window that ray hits, if nothing is in front of it there
    WindowHit? HitAlone(Ray ray) =>
        Search.Shown || Keyboard.UvAt(Stage, ray) != null || Inspector.At(Stage, ray) != null || Edges.At(Stage, ray) != null || Stage.TitleAt(ray) != null ? null : Stage.CodeAt(ray);

    // Goes to the code that drew what was clicked in the picture of the game. The inspector then shows the instance that drew it
    void GoToDrawn(Workspace w, PickedCode drawn)
    {
        w.Remember(w.Here());
        w.FocusCode();
        w.FocusOn(drawn.At.Path);
        if (w.Focus() is { } doc)
            doc.MoveTo(drawn.At.Line, 0);
        if (drawn.Self != "")
            Inspector.ScopeToInstance(Game, Fields, drawn.Self);
    }

    // Grab the window pointed at with the mouse (any window content, on any screen).
    // The game image is grabbed by its title band (the mouse over the image belongs to the game)
    void GrabAt(Workspace w, float x, float y)
    {
        var ray = Stage.Eye.RayAt(x, y);
        if (GrabbableAt(w, ray) is not { } window || window.Position == null || Stage.Eye.Meet(Stage.ScreenFor(window), ray) is not { } at)
            return;
        Stage.Grab.Start(window, at.X, at.Y);
    }

    // The window that a grab at ray takes: that of a title, the inspector, or a panel
    Window? GrabbableAt(Workspace w, Ray ray)
    {
        if (Stage.TitleAt(ray) is { } title)
            return title.Window;
        if (Inspector.At(Stage, ray) != null)
            return Inspector.Window;
        return Stage.CodeAt(ray) is { } hit ? hit.Window : null;
    }

    // ---- What can be done where the pointer is

    // Shows hints for operations on what the ray points at, in a fixed place at the bottom right (call outside the pass to the screen).
    // With --no-hints, operation hints are not shown
    void ShowHints(Workspace w, Ray ray)
    {
        Titles.Point(Stage, Game, Effects, ray);
        if (!Options.Hints)
        {
            // Operation hints are not shown, but the load tag is
            HideHints();
            var detail = DetailHints(w, ray);
            if (detail.Count > 0)
                Hints.Show(Stage, detail, Fonts.Plain());
            return;
        }
        var c = new HintContext
        {
            Vr = Stage.Eye.InXr,
            InspectShown = Inspector.Board.Shown,
            Zen = Stage.Zen,
            Differs = w.FocusWindow is { } focusWindow && focusWindow.Code().Doc().Differs(),
            SideBySide = Panels.Beside,
            Paused = Game.Paused(),
            Errors = w.NextError() != null,
            What = Picks.What,
            Juice = Effects.Juice,
        };
        var onBoard = Inspector.At(Stage, ray);
        var edge = onBoard == null ? Edges.At(Stage, ray) : null;
        Edges.Point(edge);
        if (edge != null)
            c.Target = HintTarget.Edge;
        else if (Titles.OnClose())
            c.Target = HintTarget.Close;
        else if (onBoard is { } uv)
            Inspector.Hint(c, Game, uv);
        else if (Stage.CodeAt(ray) is { } over)
            Panels.Hint(c, w, Game, over);
        var hints = DetailHints(w, ray);
        foreach (var h in HintRules.For(c, w.Editor.Keymap))
            hints.Add(h);
        Hints.Show(Stage, hints, Fonts.Plain());
    }

    // Hints while the mouse belongs to the game: shows only operations that do not depend on what is pointed at
    void ShowGameHints(Workspace w)
    {
        if (!Options.Hints)
            return;
        Hints.Show(Stage, HintRules.For(new HintContext
        {
            InspectShown = Inspector.Board.Shown,
            Zen = Stage.Zen,
            Paused = Game.Paused(),
            Errors = w.NextError() != null,
        }, w.Editor.Keymap), Fonts.Plain());
    }

    // Hints while the mouse is on what is open beside a number or a color, or pulls it
    void ShowHandleHints(Workspace w, Vec2 mouse)
    {
        if (!Options.Hints)
            return;
        var c = new HintContext { };
        Handles.Hint(c, mouse);
        Hints.Show(Stage, HintRules.For(c, w.Editor.Keymap), Fonts.Plain());
    }

    // If pointing at a row of the load list or at the load to the right of a panel line, shows that line's load as a text-only line (above the hint tag)
    List<Hint> DetailHints(Workspace w, Ray ray)
    {
        if (!Costs.Enabled)
            return [];
        var lines = Inspector.At(Stage, ray) is { } uv ? Inspector.LoadAt(uv) : Stage.CodeAt(ray) is { } over ? Panels.LoadAt(w, Costs, Search, over) : [];
        return lines.Select(line => new Hint { Icon = HintIcon.None, Key = "", Label = line });
    }

    // While the mouse and controllers belong to the game, clears the hints and highlight for the pointed thing
    void HideHints()
    {
        Hints.Hide();
        Titles.PointAway();
        Edges.Point(null);
        Picks.What = [];
    }

    // ---- The focus and the windows

    // Moves focus to the game image window (the keyboard reaches the game)
    public void FocusGame()
    {
        var work = Stage.Work;
        work.FocusTo(Pictures.Saved);
        if (Search.Shown)
            Search.Cancel(work);
    }

    // Moves focus to the Code window (hidden screens are shown)
    public void FocusCode()
    {
        var work = Stage.Work;
        SetHidden(false);
        work.FocusCode();
    }

    // Shows only the game image / restores. When switching to the game image only, moves focus to the game
    public void SetHidden(bool on)
    {
        Stage.Hidden = on;
        Stage.PutAway();
        if (on)
            FocusGame();
    }

    // Closes a window (works for any window content). If it had focus, focus goes back to the Code window
    public void Close(Workspace w, Window window)
    {
        switch (window.Content)
        {
            case Code: w.Close(window); break;
            case Search search: search.Cancel(w); break;
            case Asset: w.ShownAsset = ""; break;
            case GameView:
                if (Pictures.IsDraft(window))
                    Pictures.ToggleCompare(Stage, Game);
                break;
            case Inspector values:
                values.View.Shown = false;
                if (w.Focused() == window)
                    w.FocusCode();
                break;
            default: break;
        }
    }

    // Closes the focused window (in Code, closes the current tab, and the whole window if it is the last tab)
    public void CloseFocused(Workspace w)
    {
        if (w.Focused() is not { } window)
            return;
        if (window.Content is Code)
            w.CloseFocusedTab();
        else
            Close(w, window);
    }

    // Shows the panel's i-th tab and moves focus to it (a tab in the title was pressed)
    public void ShowTab(Window window, int i)
    {
        if (i < 0 || i >= window.Code().Tabs.Count)
            return;
        window.Code().Tab = i;
        Stage.Work.FocusWindow = window;
    }

    // Puts the windows as in the arrangement of that name (false if there is none)
    public bool Arrange(string name)
    {
        if (Arrangements.Find(name) is not { } arrangement)
            return false;
        // The inspector is placed only while it is shown: before, so that the arrangement decides its place, and after, with the size of that place
        Inspector.Arrange(Stage, Slide.Area != null);
        arrangement.Apply(Stage.Work);
        Arrangements.Current = name;
        Slide.Reset();
        // At the new place, the windows grow from a small size, the same as when opened
        Stage.Motions.Clear();
        Inspector.Arrange(Stage, Slide.Area != null);
        return true;
    }

    public void RecordArrangement(string name)
    {
        Arrangements.Record(Stage.Work, name);
        ListCommands();
    }

    // ---- The state of the game

    // Reason a state could not be recorded or restored, or a value could not be written (shown in the focused window; cleared the next time it succeeds)
    public string StateNotice = "";

    // What the focused code window is to say, besides what belongs to its file
    public List<string> Notices()
    {
        List<string> notices = [];
        if (Game.Draft is { } draft && draft.Notice != "")
            notices.Add(draft.Notice);
        if (StateNotice != "")
            notices.Add(StateNotice);
        if (Stage.Work.Editor.Notice != "")
            notices.Add(Stage.Work.Editor.Notice);
        if (Stage.Work.Drafts is { } drafts && drafts.Notice != "")
            notices.Add(drafts.Notice);
        return notices;
    }

    // Records the state of the game under that name. The command state:load:NAME goes back to it
    public void SaveState(string name)
    {
        if (name == "")
            return;
        StateNotice = States.Save(Game.Watched(), name);
        ListCommands();
    }

    // false if there is no state of that name
    bool LoadState(string name)
    {
        if (States.Load(Game.Watched(), name) is not { } notice)
            return false;
        StateNotice = notice;
        return true;
    }

    // A value was pressed while paused: a bool is toggled; for anything else, the user types a new value in the search field
    public void EditValue(Workspace w, string path, string text)
    {
        if (!Game.Paused())
            return;
        if (text == "true" || text == "false")
            SetValue(path, text == "true" ? "false" : "true");
        else
            Search.Ask(w, $"{path} (今 {text}) =", new AskedValue(path));
    }

    // Rewrites the value at path in the game of the version lider is looking at to the value of text (only while paused). If it cannot be written, reports the reason
    public void SetValue(string path, string text)
    {
        StateNotice = Game.Set(path, text) is not { } error ? "" : $"{path} に書けません: {error}";
    }

    // ---- The commands

    // The commands of lider with the arrangements and the states that have a name now
    List<Command> OwnCommands() => LiderCommands.All(Arrangements.All.Select(arrangement => arrangement.Name), States.Names);

    // Tells the search the commands it lists. Called whenever a name was added
    void ListCommands()
    {
        Search.Commands = OwnCommands().Select(command => LiderCommands.InfoOf(command));
    }

    // The command of a name (null if there is none)
    Command? FindCommand(string name)
    {
        if (OwnCommands().FirstOrNull(command => LiderCommands.InfoOf(command).Name == name) is { } own)
            return own;
        if (EditorCommands.Find(name) is { } edit)
            return edit;
        return null;
    }

    // Runs the command of a name (from search and tests). false if there is none or it does not apply
    public bool Run(string name) => FindCommand(name) is { } command && RunCommand(command);

    // A key stands for the command of this name. false if it does not apply: the key table then tries the next one
    bool RunByKey(string name, bool repeated)
    {
        if (FindCommand(name) is not { } command)
            return false;
        var info = LiderCommands.InfoOf(command);
        if (!info.OverField && Stage.Work.Editor.Asks())
            return false;
        // A command that does not repeat only takes the key while it is held
        return (repeated && !info.Repeats) || RunCommand(command);
    }

    // Runs command. false if it does not apply
    bool RunCommand(Command command)
    {
        var w = Stage.Work;
        return command switch
        {
            EditCommand edit => TakesBack(w, edit) || Commands.Run(w.Editor, edit),
            LiderCommand own => RunOwn(w, own),
            FocusCodeWindow to => FocusCodeAt(w, to.Number),
            GoToArrangement to => Arrange(to.Name),
            GoToState to => LoadState(to.Name),
        };
    }

    // Undoing or redoing a pull reaches the game too. false if edit does something else
    bool TakesBack(Workspace w, EditCommand edit) =>
        edit is EditorCommand command && (command == EditorCommand.Undo || command == EditorCommand.Redo)
        && w.FocusWindow is { } window && w.Editor.Typed() == window.Code().View() && Handles.TakeBack(w, window, command == EditorCommand.Undo);

    static bool FocusCodeAt(Workspace w, int number)
    {
        w.FocusCode();
        w.FocusNth(number - 1);
        return true;
    }

    bool RunOwn(Workspace w, LiderCommand command)
    {
        switch (command)
        {
            case LiderCommand.FocusGame:
                if (w.OnGame())
                    FocusCode();
                else
                    FocusGame();
                return true;
            case LiderCommand.HideScreens: SetHidden(!Stage.Hidden); return true;
            case LiderCommand.AnchorScreen:
                if (w.Focused() is not { } on || w.ScreenOf(on) is not { } screen || !screen.Movable)
                    return false;
                screen.Anchor = screen.Anchor == ScreenAnchor.View ? ScreenAnchor.World : ScreenAnchor.View;
                return true;
            case LiderCommand.SetKey: Search.Ask(w, "key を変える命令", AskedName.Command); return true;
            case LiderCommand.ResetKeys: KeyFile.Reset(w.Editor); return true;
            case LiderCommand.ToggleKeyboard: Keyboard.Keys.Shown = !Keyboard.Keys.Shown; return true;
            case LiderCommand.Pause: Game.TogglePause(); return true;
            case LiderCommand.Restart: Game.Saved.Restart(); return true;
            case LiderCommand.StepBack: Game.StepBack(); return true;
            case LiderCommand.StepForward: Game.StepForward(); return true;
            case LiderCommand.Compare: Pictures.ToggleCompare(Stage, Game); return true;
            case LiderCommand.CopyToDraft:
                if (Game.Draft is { } draft)
                    draft.CopyPending = true;
                return true;
            case LiderCommand.OpenSearch: Search.Open(w); return true;
            case LiderCommand.GoToDefinition: Search.Jump(w); return true;
            case LiderCommand.GoBack: w.Back(); return true;
            case LiderCommand.NextError:
                if (w.NextError() is { } error)
                    Search.GoToPlace(w, error.Path, error.Line - 1);
                return true;
            case LiderCommand.SwitchDiff: Panels.Beside = !Panels.Beside; return true;
            case LiderCommand.CloseWindow: CloseFocused(w); return true;
            case LiderCommand.FocusLeft: Stage.FocusToward(-1, 0); return true;
            case LiderCommand.FocusRight: Stage.FocusToward(1, 0); return true;
            case LiderCommand.FocusUp: Stage.FocusToward(0, 1); return true;
            case LiderCommand.FocusDown: Stage.FocusToward(0, -1); return true;
            case LiderCommand.Widen: Stage.Grow(1, 0); return true;
            case LiderCommand.Narrow: Stage.Grow(-1, 0); return true;
            case LiderCommand.Heighten: Stage.Grow(0, 1); return true;
            case LiderCommand.Lower: Stage.Grow(0, -1); return true;
            case LiderCommand.MoreMains: Stage.TellLayout(LayoutMessage.MoreMains); return true;
            case LiderCommand.FewerMains: Stage.TellLayout(LayoutMessage.FewerMains); return true;
            case LiderCommand.Zen: Stage.Zen = !Stage.Zen; return true;
            case LiderCommand.MoveToNextScreen:
                if (w.Focused() is { } moving)
                    Stage.MoveToNextScreen(moving);
                return true;
            case LiderCommand.NextArrangement: return Arrange(Arrangements.Next());
            case LiderCommand.SaveArrangement: Search.Ask(w, "配置の名前", AskedName.Arrangement); return true;
            case LiderCommand.SaveState: Search.Ask(w, "状態の名前", AskedName.State); return true;
            case LiderCommand.ToggleInspector:
                // If not shown, show it and move focus; if focus is elsewhere, move focus; if it has focus, close it
                if (Inspector.Board.Shown && w.Focused() == Inspector.Window)
                    Close(w, Inspector.Window);
                else
                {
                    Inspector.Board.Shown = true;
                    w.FocusTo(Inspector.Window);
                }
                return true;
            case LiderCommand.ToggleLoad:
                Inspector.Board.Load = !Inspector.Board.Shown || !Inspector.Board.Load;
                Inspector.Board.Shown = true;
                return true;
            case LiderCommand.CycleJuice: Effects.Juice = (Effects.Juice + 2) % 3; return true;
            // The rest works on the focused window of code
            default:
                return w.FocusWindow is { } code && w.Focused() == code && RunOnCode(w, code, command);
        }
    }

    bool RunOnCode(Workspace w, Window window, LiderCommand command)
    {
        switch (command)
        {
            case LiderCommand.DeleteFile: w.AskDeleteFocus(); return true;
            case LiderCommand.NextTab: w.NextTab(1); return true;
            case LiderCommand.PreviousTab: w.NextTab(-1); return true;
            case LiderCommand.MoveTabLeft: w.MoveTab(-1); return true;
            case LiderCommand.MoveTabRight: w.MoveTab(1); return true;
            case LiderCommand.MoveWindowBack: w.MoveFocus(-1); break;
            case LiderCommand.MoveWindowForward: w.MoveFocus(1); break;
            case LiderCommand.Grow: window.Scale = Math.Min(Grab.MaxScale, window.Scale * 1.1f); break;
            case LiderCommand.Shrink: window.Scale = Math.Max(Grab.MinScale, window.Scale / 1.1f); break;
            default: return false;
        }
        Stage.LiftByKey(window);
        return true;
    }
}
