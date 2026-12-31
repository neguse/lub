// The editor of the code windows: what the views of all files share, and where the keys go.
// They go to the question while one is open, else to the prompt, else to the view of the window that has the focus.
// Lines count from 1, and columns count from 1 by byte position.
using Lub;
using LiderCore;

namespace LiderEditor;

// The left button went down in View at X, Y (px of the view), Clicks times in a row
record struct Press(DocView View, float X, float Y, float At, int Clicks);

// The Rest of what came into the doc of View behind a name that was put in, while its text is that of ChangeId
record struct Given(DocView View, int ChangeId, string Rest);

class Editor
{
    // The directory of the code that lider shows. What is typed and shown of a path begins there
    public string ProjectDir = ".";
    // The .csproj of the game whose code is edited ("" if there is none)
    public string Project = "";
    public Metrics Metrics = new Metrics { };
    public Keymap Keymap = new Keymap { };
    // The modifier keys that are held now
    public Mods Mods = new Mods(false, false, false);
    public Ime Ime = new Ime { };
    public Finding Finding = new Finding { };
    // What was cut or copied last
    public List<Clip> Clips = [new Clip("", false)];

    // The views that are open
    List<DocView> views = [];
    // The view of the window that has the focus (null while that window shows no code)
    public DocView? Window = null;
    // The views that had it, the latest first
    public List<DocView> Recent = [];
    public Prompt? Prompt = null;
    public Confirmation? Confirmation = null;
    public Press? Pressed = null;
    // The list for the name that is typed now (null if none is). It may be over already: Names tells
    Completion? completion = null;
    // The call whose arguments are written now (null if none is known). It may be over already: Call tells
    OpenCall? call = null;
    // How often tcs was asked for names
    public int Asked = 0;
    // What the user does not have to type any more, but may out of habit
    Given? given = null;
    // Whether the key that went down last is held, and comes again and again
    public bool IsHeld = false;
    // Whether it has taken something away
    bool isErasing = false;

    // Files that the user asked to open, by their full paths ("" for a new one), and files that the user deleted. The workspace takes them
    public List<string> Opened = [];
    public List<string> Deleted = [];
    // Why the last file could not be written or deleted ("" if it could)
    public string Notice = "";

    // A view of the file at path, a full path ("" for a new file without a name)
    public DocView Open(string path)
    {
        Ime.Preload();
        var view = new DocView { Doc = path == "" ? new Doc { NewFile = true } : Doc.Open(Paths.Normalize(path)), Metrics = Metrics };
        views.Add(view);
        return view;
    }

    // The view is not used any more
    public void Close(DocView view)
    {
        if (Window == view)
            Blur();
        views.Remove(view);
        Recent.Remove(view);
        if (Prompt is { } prompt && prompt.From == view)
            Prompt = null;
        if (Confirmation is { } question && question.From == view)
            Confirmation = null;
    }

    // The keys go to view from now on. A prompt or a question that was opened from another view closes
    public void Focus(DocView view)
    {
        if (Window == view)
            return;
        Commit();
        Window = view;
        Recent.Remove(view);
        Recent.Insert(0, view);
        if (Prompt is { } prompt && prompt.From != view)
            Prompt = null;
        if (Confirmation is { } question && question.From != view)
            Confirmation = null;
    }

    // The focus is on a window that shows no code. A question closes: its view may be gone from the display, and a key would still answer it
    public void Blur()
    {
        Commit();
        Window = null;
        Confirmation = null;
    }

    // The view that takes the keys (null if there is none, or a question takes them)
    public DocView? Typed() => Confirmation != null ? null : Prompt is { } prompt ? prompt.View : Window;

    // Whether something is asked, in the bar at the bottom of a view or in the one at its top
    public bool Asks() => Prompt != null || Confirmation != null;

    // Whether the next key is for the editor and not for the window around it
    public bool Modal() => Ime.Composing() || Asks() || Names() is { } names && names.IsShown() || Call() is { } open && open.IsShown();

    // Files --------------------------------------------------------------------

    // Saves the doc of view to its file. A doc without a name has nowhere to go
    public void Save(DocView view)
    {
        if (view.Doc.Path != "")
            SaveAs(view, view.Doc.Path);
    }

    // Saves the doc of view to the file at path, a full path, which is its file from now on. C# is formatted. If it can not be written, the doc stays as it is.
    // Asks first if the file has something in it that was not read into the doc
    public void SaveAs(DocView view, string path) => SaveOrAsk(view, path, TextFor(path, view.Doc), ConfirmationKind.Overwrite);

    // Saves the doc of view to its file and changes nothing in it but what was edited, so C# is not formatted. Asks first as SaveAs does
    public void SaveAsIs(DocView view)
    {
        if (view.Doc.Path != "")
            SaveOrAsk(view, view.Doc.Path, view.Doc.ContentAsIs(), ConfirmationKind.OverwriteAsIs);
    }

    void SaveOrAsk(DocView view, string path, string text, ConfirmationKind kind)
    {
        if (view.Doc.Overwrites(path, text))
            AskFirst(kind, path, view);
        else
            SaveText(view, path, text);
    }

    // Saves the doc of view as SaveAs does, or as SaveAsIs, whatever the file has in it
    public void Overwrite(DocView view, string path, bool isFormatted) => SaveText(view, path, isFormatted ? TextFor(path, view.Doc) : view.Doc.ContentAsIs());

    // The content of doc as the file at path gets it, formatted if it is C#
    static string TextFor(string path, Doc doc) => path.EndsWith(".cs") ? Tcs.Format(doc.Content(), path.EndsWith(".ref.cs")) : doc.Content();

    void SaveText(DocView view, string path, string text)
    {
        if (!Write(path, text))
            return;
        // Another text than that of the doc is the formatted one
        if (text != view.Doc.Content() && text != view.Doc.ContentAsIs())
            view.TakeOver(Doc.SplitFile(text).Lines);
        view.Doc.SavedAs(path, text);
    }

    // Writes text to the file at path. false if that failed
    public bool Write(string path, string text)
    {
        Notice = Io.SaveText(path, text) is { } error ? $"{path} に書けません: {error}" : "";
        return Notice == "";
    }

    // Deletes the file at path. false if that failed
    public bool Delete(string path)
    {
        Notice = Io.Remove(path) is { } error ? $"{path} を消せません: {error}" : "";
        return Notice == "";
    }

    // Keys ---------------------------------------------------------------------

    // Runs the command of this name (false if the editor has none, or it does not apply)
    public bool Run(string name) => EditorCommands.Find(name) is { } command && Commands.Run(this, command);

    // These modifier keys are held now
    public void SetMods(Mods mods)
    {
        // Ctrl ends the composition, so that commands such as saving find its text in the doc
        if (mods.Ctrl && !Mods.Ctrl)
            Commit();
        Mods = mods;
    }

    // A key was pressed. run runs the command of a name (Run for those of the editor), and tells whether it applied.
    // Returns whether the key was used, so that the character it types is none
    public bool Key(string key, Func<string, bool> run)
    {
        if (Ime.Key(key, Mods) is { } committed)
        {
            Composed(committed);
            return true;
        }
        var before = given;
        // What the composition does not take is typed into it
        var used = !Ime.Composing() && Keymap.Perform(Mods.Stroke(key), run);
        if (used && given == before)
            given = null;
        Step();
        return used;
    }

    // Text was typed (UTF-8)
    public void Text(string text)
    {
        // Typing on ends the conversion
        if (Ime.Converting())
            Commit();
        if (Ime.Text(text, !Asks() && Window != null))
        {
            Composed("");
            return;
        }
        if (Confirmation is { } question)
            question.Text(text);
        else if (Typed() is { } view && !IsGiven(view, text))
        {
            view.Doc.TextInput(text);
            Written(view, text, false);
        }
        Step();
    }

    // Whether the text stands there already, because it came with a name. The user has typed it now
    bool IsGiven(DocView view, string text)
    {
        if (given is not { } last)
            return false;
        given = null;
        if (last.View != view || last.ChangeId != view.Doc.ChangeId())
            return false;
        var at = text == " " ? 0 : Str.FirstInk(last.Rest);
        if (at < 0 || !Str.At(last.Rest, at, text))
            return false;
        given = last with { Rest = last.Rest.Slice(at + text.ByteCount()) };
        return true;
    }

    // The composition ends, and its text stays in the view
    void Commit()
    {
        if (Ime.Composing())
            Composed(Ime.Commit());
    }

    // The conversion took a key or text, and committed this text with it ("" if none): puts it and what is being composed now into the view
    void Composed(string committed)
    {
        if (Typed() is not { } view)
            return;
        if (committed != "")
        {
            view.Compose(null);
            view.Doc.TextInput(committed);
        }
        view.Compose(Ime.Preedit());
        Step();
    }

    // The view that has the keys follows its cursor, the prompt its text, and the list of names what is typed
    public void Step()
    {
        if (Prompt is { } prompt)
            prompt.Step();
        if (Window is { } view)
            view.Step(Typed() == view);
        _ = Names();
        _ = Call();
    }

    // Names --------------------------------------------------------------------

    // The list for the name that is typed now (null if none is): it is over when the cursor leaves the name, and when something else gets the keys
    public Completion? Names()
    {
        if (completion is { } last && (Typed() != last.Place.View || Ime.Composing() || !last.Follow()))
            completion = null;
        return completion;
    }

    // The call whose arguments are written now (null if none is known): it is over when the cursor leaves its ( ), and when something else gets the keys
    public OpenCall? Call()
    {
        if (call is { } last && (Typed() != last.Argument.View || !last.Follow(this)))
            call = null;
        return call;
    }

    // The user wrote this character in front of the cursor of view, or took it away from behind it
    void Written(DocView view, string letter, bool isTaken)
    {
        completion = Completion.After(this, view, letter, isTaken, completion);
        call = Call() ?? OpenCall.At(this, view);
    }

    // A held key would bring a list for every name that it takes away, so the one for what is left comes when it is released
    public void Erased(DocView view)
    {
        isErasing = IsHeld;
        if (!isErasing)
            Written(view, view.Doc.RemovedLetter, true);
    }

    // A key was released
    public void Release()
    {
        IsHeld = false;
        if (isErasing && Typed() is { } view)
            Written(view, view.Doc.RemovedLetter, true);
        isErasing = false;
    }

    public void BrokeLine(DocView view) => Written(view, "\n", false);

    // Shows the list for the name at the cursor, also where nothing is typed of it, and the call around it. false if none can be typed there
    public bool ListNames()
    {
        if (Typed() is not { } view || Completion.At(this, view) is not { } names)
            return false;
        completion = names;
        call = OpenCall.At(this, view);
        return true;
    }

    // Puts the chosen name into the text. false if there is none. isRest: only if something is missing from the name
    public bool CompleteName(bool isRest)
    {
        if (Names() is not { } names || names.Complete(isRest) is not { } then)
            return false;
        var view = names.Place.View;
        given = new Given(view, view.Doc.ChangeId(), then);
        Written(view, then.Trim(), false);
        return true;
    }

    // Closes the list, or else what is seen of the call. false if there is neither
    public bool CloseNames() => Names() is { } names && names.Close() || Call() is { } open && open.Close();

    // The keys go to something else than code
    public void ForgetNames()
    {
        completion = null;
        call = null;
        given = null;
    }

    // Which names can stand where one begins at byte col of line in the doc of view (both from 1), as the files of the game are in the editor.
    // None outside of a game
    public CodeNames NamesAt(DocView view, int line, int col)
    {
        if (!Project.EndsWith(".csproj") || !view.Doc.Path.EndsWith(".cs"))
            return new CodeNames([], "", false, null);
        Asked++;
        // The place is one in the text of view. The file on the disk can be another one by now
        var edited = views.Where(open => open.Doc.Path.EndsWith(".cs") && (open == view || open.Doc.IsDirty())).Select(open => new EditedFile(InProgram(open.Doc.Path), open.Doc.Content()));
        // tcs counts characters
        return Tcs.NamesAt(Project, edited, InProgram(view.Doc.Path), line, view.Doc.GetText(line, 1, line, col).Chars().Count + 1);
    }

    // The call in whose ( ) the place is (null if it is in none), as NamesAt
    public CodeCall? CallAt(DocView view, int line, int col) =>
        Names() is { } names && names.Place == new NamePlace(view, line, col) ? names.Call : NamesAt(view, line, col).Call;

    // What the name at the cursor of view stands for (null if there is none, or tcs does not know it)
    public CodeName? NameAt(DocView view)
    {
        var cursor = view.Doc.Selected();
        var line = view.Doc.Lines[cursor.Line1 - 1];
        var (start, word) = Lexer.NameAround(line, cursor.Col1 - 1);
        if (word == "")
            return null;
        var names = NamesAt(view, cursor.Line1, start + 1).Names;
        // In front of a : it can be a parameter, called as something else is that could stand there
        var argument = Str.At(line, start + word.ByteCount(), ":") ? names.FirstOrNull(name => name.Name == $"{word}:") : null;
        return argument ?? names.FirstOrNull(name => name.Name == word);
    }

    // What tcs calls a file: the libraries are the same to it wherever the game is
    string InProgram(string path) => IsOfLibrary(path) ? path : Paths.From(Paths.Dirname(Project) ?? ".", path);

    // The full path of a file that tcs names. null for one out of the project dir, where a ProjectReference can lead: the editor does not see it
    public string? FromProgram(string path)
    {
        if (IsOfLibrary(path))
            return path;
        var full = Paths.Absolute(Paths.Dirname(Project) ?? ".", path);
        return Paths.IsIn(ProjectDir, full) ? full : null;
    }

    static bool IsOfLibrary(string path) => path.StartsWith("cs-lib/") || path.StartsWith("tcs-system/");

    // Mouse. x and y are px in the view ----------------------------------------

    // Whether a list or a call is in front of the text there
    public bool IsCovered(DocView view, float x, float y) => IsOnNames(view, x, y) || Call() is { } open && open.IsAt(view, x, y);
    public bool IsOnNames(DocView view, float x, float y) => Names() is { } names && names.IsAt(view, x, y);

    // The wheel was turned at (x, y)
    public void Scroll(DocView view, float x, float y, float notches)
    {
        if (Names() is { } names && names.IsAt(view, x, y))
            names.Scroll(notches);
        else
            view.Scroll(notches);
    }

    // Pressing again near the same spot in the same view within this time selects a word on the second press and a line on the third
    const float ClickSeconds = 0.4f;
    const float ClickPx = 6;

    public void Press(DocView view, float x, float y, Func<string, bool> run)
    {
        if (Names() is { } names && names.IsAt(view, x, y))
        {
            if (names.ChooseAt(y))
                _ = CompleteName(false);
            Step();
            return;
        }
        if (IsCovered(view, x, y))
            return;
        ForgetNames();
        Focus(view);
        Commit();
        // What is told below the text is none of it
        if (y >= view.SizeY)
            return;
        var now = Sys.Seconds();
        var clicks = Pressed is { } last && last.View == view && now - last.At < ClickSeconds && Math.Abs(x - last.X) < ClickPx && Math.Abs(y - last.Y) < ClickPx
            ? last.Clicks % 3 + 1 : 1;
        Pressed = new Press(view, x, y, now, clicks);
        if (!view.PressGutter(x, y, clicks, Mods.Shift))
            _ = Keymap.Perform(Mods.Stroke($"{clicks}lclick"), run);
    }

    // Asking -------------------------------------------------------------------

    // Opens the prompt, unless something is asked already
    public void Ask(Prompt prompt)
    {
        if (Asks())
            return;
        Commit();
        Prompt = prompt;
        prompt.Step();
    }

    // Asks whether to delete the file at path, a full path, in the bar at the top of from
    public void AskDelete(string path, DocView from) => AskFirst(ConfirmationKind.Delete, path, from);

    void AskFirst(ConfirmationKind kind, string path, DocView from)
    {
        Commit();
        Prompt = null;
        // Who saves and types on may press Return without having seen the question
        Confirmation = new Confirmation { Editor = this, Kind = kind, Path = path, From = from, IsYes = kind == ConfirmationKind.Delete };
    }

    // Drawing ------------------------------------------------------------------

    // Draws the view at w x h px, with the bar that was opened from it and the candidates of the conversion in front. The list is also view.Drawn
    public DrawList Draw(DocView view, float w, float h)
    {
        var list = DrawList.Of(Metrics, w, h);
        view.Drawn = list;
        view.Resize(w, h);
        view.Draw(list, Typed() == view);
        list.Line = DrawList.InFront;
        if (PromptIn(view) is { } prompt)
            prompt.Draw(list, w, h);
        if (Confirmation is { } question && question.From == view)
            question.Draw(list, w);
        if (Typed() == view)
            Ime.DrawCandidates(list, view.PreeditArea(), w, h);
        Area? beside = null;
        if (Call() is { } open && open.Argument.View == view)
        {
            open.Draw(list);
            beside = open.Where();
        }
        if (Names() is { } names && names.Place.View == view)
        {
            names.Beside = beside;
            names.Draw(list);
        }
        return list;
    }

    Prompt? PromptIn(DocView view) => Confirmation == null && Prompt is { } prompt && prompt.From == view ? prompt : null;

    // Everything that decides how the view is drawn, in one text: the same text is the same picture
    public string Look(DocView view)
    {
        List<string> parts = [view.Look(), $"{Typed() == view}"];
        if (PromptIn(view) is { } prompt)
            parts.Add(prompt.Look());
        if (Confirmation is { } question && question.From == view)
            parts.Add(question.Look());
        if (Window == view)
            parts.Add(Ime.Signature());
        if (Names() is { } names && names.Place.View == view)
            parts.Add(names.Look());
        if (Call() is { } open && open.Argument.View == view)
            parts.Add(open.Look());
        return parts.Join(";");
    }
}
