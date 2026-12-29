// The handles of the numbers in the code windows. A press at a number opens them beside it, and a pull at them changes it while the game goes on.
// Meanwhile the game runs the text of the window. When the button goes up it is saved, and the whole pull is one step for undo.
// What the hand does to a number is in Dial, what it does to the line in Doc.Rewrite, and what is seen in HandleView.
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

class CodeHandles
{
    // What was pressed last (null if nothing is open), and what is pulled of it
    public OpenValue? Opened = null;
    Pull? pull = null;
    // The lines that pulls and undos are done with, but the game does not know it yet
    List<LineChange> done = [];
    public HandleView View = new HandleView { };
    // The number that the mouse is on, and its window
    Window? overIn = null;
    ValuePlace? over = null;
    // The part of a notch that the wheel has gone
    float rolled = 0;
    // The keys that went to the handles, until they are up
    HashSet<Key> keys = [];

    // ---- What is open

    public void Open(Window window, ValuePlace place)
    {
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
            || !value.Follow(pull is { } held ? held.Dial : null))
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
        if (button != MouseButton.Left || spot.Kind == SpotKind.Board)
            return true;
        Take(value, value.Dials[spot.Nth]);
        if (spot.Kind == SpotKind.Before)
        {
            Write(value.Dials[spot.Nth].Back());
            Release(w);
        }
        else
            // The pull has no end at the edge of the display then, and the mouse comes back where it was
            Input.CaptureMouse(true);
        return true;
    }

    void Take(OpenValue value, Dial dial)
    {
        var line = value.Values();
        var number = line.Numbers[dial.Nth];
        dial.Take(number);
        var text = value.Doc.View.Doc;
        pull = new Pull { Dial = dial, Was = line, Change = text.ChangeId() };
        text.Take(value.Line, number.Start + 1, number.End + 1);
    }

    // The mouse went by so many px of the display. Where it is does not tell that: it stays while it is hidden
    public void Move(Vec2 delta)
    {
        if (pull is { } now && delta.X != 0)
            Write(now.Dial.Pull(delta.X / View.Zoom / View.PxPerStep()));
    }

    // Puts number in the place of the one that is pulled
    void Write(string number)
    {
        if (pull is not { } now || Opened is not { } value)
            return;
        var line = now.Was;
        value.Doc.View.Doc.Rewrite(NumberText.InPlace(line.Line, line.Numbers[now.Dial.Nth].Start, number));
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
        if (pull is { } now)
            now.Dial.Roll(steps);
        else if (View.At(new Vec2(x, y)) is { } spot && spot.Kind == SpotKind.Scale)
            value.Dials[spot.Nth].Roll(steps);
        return true;
    }

    // The button went up: what was pulled is saved
    public void Release(Workspace w)
    {
        if (pull is not { } now || Opened is not { } value)
            return;
        var dial = now.Dial;
        // While it was pulled it kept its zeros, or its digits would jump
        if (dial.Text != dial.First)
            Write(NumberText.Short(dial.Text, NumberText.DigitsOf(now.Was.Numbers[dial.Nth].Text)));
        var isOther = value.Doc.View.Doc.ChangeId() != now.Change;
        End(value, now, isOther ? PullState.Saved : PullState.Back);
        if (isOther)
            Save(w, value.Doc);
    }

    // The pull is over
    void End(OpenValue value, Pull now, PullState state)
    {
        pull = null;
        Input.CaptureMouse(false);
        value.Doc.View.Doc.LetGo();
        value.Stay();
        if (now.IsChanged)
            done.Add(new LineChange(value.Doc, value.Line, now.Changed, state));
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

    // The number that the mouse is on, if it can be pressed (null: none)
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
            Put(game, new LineChange(value.Doc, value.Line, now.Changed, PullState.On), text, search, fields);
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
        View.Place(stage, window, Opened, pull is { } now ? now.Dial : null, dt);
        View.Prepare(fonts.OnPanels(true), fonts.Small(true));
    }

    // Last in the pass to the display
    public void Draw(Stage stage, Fonts fonts)
    {
        if (Opened == null && overIn == null)
            return;
        View.Begin();
        if (overIn is { } window && over is { } place)
            View.Underline(stage, window, place);
        if (Opened is { } value)
            View.Draw(value, pull is { } now ? now.Dial : null, fonts.OnPanels(true), fonts.Small(true));
        View.End();
    }
}
