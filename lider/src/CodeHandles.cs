// The handles of the numbers and colors in the code windows. A press at one opens them beside it, and a pull at them changes it while the game goes on.
// Meanwhile the game runs the text of the window. When the button goes up it is saved, and the whole pull is one step for undo.
// What the hand does to a value is in Dial and Shades, what it does to the line in Doc.Rewrite, and what is seen in HandleView.
using Lub;
using LiderCore;
using LiderEditor;

// What the game is to run with in its next frame (OpenGame.Pull)
class PulledGame
{
    public Dictionary<string, string> Texts = [];
    public List<PutValue> Values = [];
    public bool IsSaved = false;
}

// How a pull stands: it goes on, it was saved (or an undo of it was), or the line is as it was before
enum PullState { On, Saved, Back }

// A line that a pull has changed. Names are those to which it gave another number (LineValues.ChangedFrom)
record struct LineChange(Document Doc, int Line, List<string> Names, PullState State);

// What is pulled now
class Pull
{
    public required Spot Spot;
    // The line and the number of the text when it was taken, and where in the line the text stands that is written anew
    public required LineValues Was;
    public required int Change;
    public required int Start;
    // Whether it ever had another number since then: the game runs the text of the window from there on. And the names to which its line gave one (LineValues.ChangedFrom)
    public bool IsChanged = false;
    public List<string> Changed = [];
    // Whether the window of lider had the focus of the system in the last frame
    public bool HadFocus = false;
}

class CodeHandles
{
    // What was pressed last (null if nothing is open), and what is pulled of it
    public OpenValue? Opened = null;
    Pull? pull = null;
    // The lines that pulls and undos are done with, but the game does not know it yet
    List<LineChange> done = [];
    public HandleView View = new HandleView { };
    // The number or the square that the mouse is on, and its window
    Window? overIn = null;
    ValuePlace? over = null;
    // The part of a notch that the wheel has gone
    float rolled = 0;
    // The keys that went to the handles, until they are up
    HashSet<Key> keys = [];

    // ---- What is open

    public void Open(Workspace w, Window window, ValuePlace place)
    {
        // A second press at a square closes it, as nothing else does so near to it
        var isAgain = place.IsColor && Opened is { } value && value.Window == window && value.Place == place;
        Close(w);
        if (isAgain)
            return;
        Opened = OpenValue.At(window, place);
        rolled = 0;
    }

    public void Close(Workspace w)
    {
        Release(w);
        Opened = null;
        View.Spots = [];
    }

    public bool Holding() => pull != null;

    // Whether the mouse at the display point is on something of this
    public bool IsOn(float x, float y) => Holding() || View.At(new Vec2(x, y)) != null;

    // Called every frame before the game runs. isFocused: the window of lider has the focus of the system. isAway: the code windows are not seen, or something is asked in front of them
    public void Step(Workspace w, bool isFocused, bool isAway)
    {
        if (pull is { } now)
        {
            // The button goes up in another window of the system then, and lider is not told
            if (now.HadFocus && !isFocused)
                Release(w);
            now.HadFocus = isFocused;
        }
        if (Opened is not { } value)
            return;
        // Who goes on with the text has done with the handles
        if (isAway || !w.Windows().Contains(value.Window) || value.Window.Code().Doc() != value.Doc || (!Holding() && value.IsLeft())
            || !value.Follow(pull is { } held && held.Spot.Kind == SpotKind.Scale ? value.Dials[held.Spot.Nth] : null))
            Close(w);
    }

    // ---- The mouse

    // A button went down at the display point. true if that was for this
    public bool Press(Workspace w, MouseButton button, float x, float y)
    {
        if (Holding())
            return true;
        if (Opened is not { } value || View.At(new Vec2(x, y)) is not { } spot)
            return false;
        // The text may have been edited since the last frame
        if (button != MouseButton.Left || spot.Kind == SpotKind.Board || !value.Follow(null))
            return true;
        var text = value.Doc.View.Doc;
        var (start, end) = value.Stands(spot.Nth);
        pull = new Pull { Spot = spot, Was = value.Values(), Change = text.ChangeId(), Start = start };
        text.Take(value.Place.Line, start + 1, end + 1);
        switch (spot.Kind)
        {
            case SpotKind.Before:
                Write(value.Back(spot.Nth));
                Release(w);
                break;
            case SpotKind.Scale:
                // The pull has no end at the edge of the display then, and the mouse comes back where it was
                Input.CaptureMouse(true);
                break;
            default:
                Move(new Vec2(x, y), new Vec2(0, 0));
                break;
        }
        return true;
    }

    // The mouse came to the display point at, by so many px. What is pulled without an end reads only delta: the mouse stays while it is hidden
    public void Move(Vec2 at, Vec2 delta)
    {
        if (pull is not { } now || Opened is not { } value)
            return;
        if (now.Spot.Kind == SpotKind.Scale)
        {
            if (delta.X != 0)
                Write(value.Dials[now.Spot.Nth].Pull(delta.X / View.Zoom / View.PxPerStep()));
            return;
        }
        // A color is always the one below the mouse, or the nearest one
        var right = Math.Clamp((at.X / View.Zoom - now.Spot.At.X) / now.Spot.At.W, 0, 1);
        var down = Math.Clamp((at.Y / View.Zoom - now.Spot.At.Y) / now.Spot.At.H, 0, 1);
        if (value.Picked is { } shades)
            Write(now.Spot.Kind == SpotKind.Square ? shades.PickShade(right, down) : now.Spot.Kind == SpotKind.Hue ? shades.PickHue(down) : shades.PickAlpha(down));
    }

    // Puts text in the place of what is pulled
    void Write(string text)
    {
        if (pull is not { } now || Opened is not { } value)
            return;
        var line = now.Was;
        value.Doc.View.Doc.Rewrite(NumberText.InPlace(line.Line, now.Start, text));
        _ = value.Doc.Sync(true);
        foreach (var name in value.Values().ChangedFrom(line))
            if (!now.Changed.Contains(name))
                now.Changed.Add(name);
        now.IsChanged = now.IsChanged || value.Doc.View.Doc.ChangeId() != now.Change;
    }

    // The wheel was turned at the display point. Up makes the steps of the number that is pulled, or of the scale there, ten times finer. false if there is none
    public bool Wheel(float x, float y, float notches)
    {
        if (Opened is not { } value || !IsOn(x, y))
            return false;
        rolled += notches;
        var steps = (int)rolled;
        rolled -= steps;
        if (steps == 0)
            return true;
        if ((pull is { } now ? now.Spot : View.At(new Vec2(x, y))) is { } spot && spot.Kind == SpotKind.Scale)
            value.Dials[spot.Nth].Roll(steps);
        return true;
    }

    // The button went up: what was pulled is saved
    public void Release(Workspace w)
    {
        if (pull is not { } now || Opened is not { } value)
            return;
        if (now.Spot.Kind == SpotKind.Scale)
        {
            // While it was pulled it kept its zeros, or its digits would jump
            var dial = value.Dials[now.Spot.Nth];
            if (dial.Text != dial.First)
                Write(NumberText.Short(dial.Text, NumberText.DigitsOf(now.Was.Numbers[dial.Nth].Text)));
        }
        var isOther = value.Doc.View.Doc.ChangeId() != now.Change;
        End(value, now, isOther ? PullState.Saved : PullState.Back);
        if (isOther)
            Save(w, value.Doc);
    }

    // The pull is over
    void End(OpenValue value, Pull now, PullState state)
    {
        pull = null;
        if (now.Spot.Kind == SpotKind.Scale)
            Input.CaptureMouse(false);
        value.Doc.View.Doc.LetGo();
        value.Stay();
        if (now.IsChanged)
            done.Add(new LineChange(value.Doc, value.Place.Line, now.Changed, state));
    }

    static void Save(Workspace w, Document doc)
    {
        w.Editor.SaveAsIs(doc.View);
        _ = doc.Sync(true);
        if (!Asks(w, doc))
            return;
        // The hand that plays has the keyboard at the game, but the answer is typed here
        w.Show(doc);
        w.FocusCode();
    }

    // Whether lider has to know what to do with the file of doc
    static bool Asks(Workspace w, Document doc) => w.Editor.Confirmation is { } question && question.From == doc.View;

    // The number or the square that the mouse is on, if it can be pressed (null: none)
    public void Point(Window? window, ValuePlace? place)
    {
        overIn = window;
        over = place;
    }

    // ---- The keys

    // A key went down. true if that was for this: those that give a pull back work also while the keyboard is with the game, as long as something is open
    public bool KeyDown(Workspace w, KeyDownEvent key, bool isRepeated)
    {
        if (isRepeated && keys.Contains(key.Key))
            return true;
        if (Opened is not { } value || (!Holding() && !w.OnGame() && w.Editor.Modal()) || !IsFor(w, value, key))
            return false;
        keys.Add(key.Key);
        return true;
    }

    // A key went up. true if it had gone down for this
    public bool KeyUp(Key key)
    {
        var isTaken = keys.Contains(key);
        keys.Remove(key);
        return isTaken;
    }

    bool IsFor(Workspace w, OpenValue value, KeyDownEvent key)
    {
        if (key.Key == Key.Escape)
        {
            if (Holding())
                Cancel();
            else
                Close(w);
            return true;
        }
        if (Keymap.IsModifier(key.Key))
            return false;
        if (!w.OnGame())
        {
            // What the key does begins with the text as it is after the pull. It is no answer to a question that nobody has read
            Release(w);
            return Asks(w, value.Doc);
        }
        if (Keymap.NameOf(key.Key, key.Plain) is not { } name)
            return false;
        var stroke = w.Editor.Mods.Stroke(name);
        var isUndo = w.Editor.Keymap.Binds(stroke, "doc:undo");
        if (!isUndo && !w.Editor.Keymap.Binds(stroke, "doc:redo"))
            return false;
        Release(w);
        return Asks(w, value.Doc) || TakeBack(w, value.Window, isUndo);
    }

    // Everything is as it was before the pull
    void Cancel()
    {
        if (pull is not { } now || Opened is not { } value)
            return;
        value.Doc.View.Doc.PutBack();
        _ = value.Doc.Sync(true);
        End(value, now, PullState.Back);
    }

    // Undoes (or does again) the last edit of the window, if that was a pull. As the pull was saved, this is too, so that it reaches the game. false if it was another edit
    public bool TakeBack(Workspace w, Window window, bool isUndo)
    {
        var doc = window.Code().Doc();
        var text = doc.View.Doc;
        if (isUndo ? !text.UndoesPull() : !text.RedoesPull())
            return false;
        var before = doc.Lines();
        if (isUndo)
            text.Undo();
        else
            text.Redo();
        _ = doc.Sync(true);
        // A pull changes one line
        var line = LineDiff.CommonEnds(before, text.Lines).Head + 1;
        done.Add(new LineChange(doc, line, text.ValuesOf(line).ChangedFrom(LineValues.Of(before[line - 1], LineState.Code)), PullState.Saved));
        Save(w, doc);
        if (Opened is { } value)
            value.Stay();
        return true;
    }

    // ---- The game

    // What the game runs with in its next frame: the text that is pulled, and in the fields that the line gives a first value to, the numbers of the line.
    // The game may write to these fields itself, so they get them in every frame of a pull
    public PulledGame Give(Search search, FieldValues fields)
    {
        var game = new PulledGame { };
        foreach (var change in done)
        {
            game.IsSaved = game.IsSaved || change.State == PullState.Saved;
            Put(game, change, change.Doc.View.Doc.OnDisk ?? "", search, fields);
        }
        done = [];
        if (pull is { } now && now.IsChanged && Opened is { } value && value.Doc.Path() != "")
        {
            var text = value.Doc.View.Doc.ContentAsIs();
            game.Texts[value.Doc.Path()] = text;
            Put(game, new LineChange(value.Doc, value.Place.Line, now.Changed, PullState.On), text, search, fields);
        }
        return game;
    }

    // Gives the numbers of the line to the fields of the running objects. When text lands in the game, nothing has to be told about these fields
    static void Put(PulledGame game, LineChange change, string text, Search search, FieldValues fields)
    {
        var doc = change.Doc;
        var declared = search.DeclarationsIn(doc.Path());
        var field = "";
        foreach (var number in doc.View.Doc.ValuesOf(change.Line).Gives())
        {
            if (!change.Names.Contains($"{number.Name}{number.Part}")
                || declared.FirstOrNull(one => one.Line + 1 == change.Line && one.Name.EndsWith($".{number.Name}")) is not { } declaration)
                continue;
            var values = fields.For(declared, change.Line, change.Line);
            if (values.FirstOrNull(value => value.Path.EndsWith($".{number.Name}")) is { } found)
                game.Values.Add(new PutValue($"{found.Path}{number.Part}", number.Value));
            // The objects never had the number of a pull that went back
            else if (declaration.Kind == DeclarationKind.Field && change.State != PullState.Back)
                continue;
            field = declaration.Name;
        }
        doc.Quiet = new QuietText(text, field);
    }

    // ---- The picture

    // Outside of the pass to the display, after the windows moved
    public void Prepare(Stage stage, Fonts fonts, float dt)
    {
        if ((Opened is { } open ? open.Window : overIn) is not { } window)
            return;
        View.Place(stage, window, Opened, pull is { } now ? now.Spot : null, dt);
        View.Prepare(fonts.OnPanels(true), fonts.Small(true));
    }

    // Last in the pass to the display
    public void Draw(Stage stage, Fonts fonts)
    {
        if (Opened == null && overIn == null)
            return;
        View.Begin();
        if (overIn is { } window && over is { } place)
            View.Mark(stage, window, place);
        if (Opened is { } value)
            View.Draw(value, pull is { } now ? now.Spot : null, fonts.OnPanels(true), fonts.Small(true));
        View.End();
    }
}
