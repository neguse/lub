// What has to be done before the next roll.
enum AfterRoll { KeepPins, NewPins, GameOver }

// The rolls of one game, and what they count by the official rules of ten frames.
class ScoreSheet
{
    const int LastFrame = 9;

    // How many pins each roll brought down, frame by frame
    List<List<int>> frames = [[], [], [], [], [], [], [], [], [], []];
    // The frame that is played, from 0
    public int Frame = 0;

    // Writes down a roll. cleared says that no pin stands any more.
    public AfterRoll Add(int fallen, bool cleared)
    {
        var rolls = frames[Frame];
        rolls.Add(fallen);
        if (Frame < LastFrame)
        {
            if (rolls.Count < 2 && !IsStrike(rolls)) return AfterRoll.KeepPins;
            Frame++;
            return AfterRoll.NewPins;
        }
        // A strike or a spare in the last frame gives a third roll
        var rollsToPlay = IsStrike(rolls) || IsSpare(rolls) ? 3 : 2;
        if (rolls.Count == rollsToPlay) return AfterRoll.GameOver;
        return cleared ? AfterRoll.NewPins : AfterRoll.KeepPins;
    }

    // A strike counts the next two rolls again and a spare the next one, once they are there.
    // The rolls that the last frame has more are the ones it counts for itself.
    public int Total()
    {
        List<int> all = [];
        foreach (var rolls in frames)
        {
            foreach (var fallen in rolls) all.Add(fallen);
        }
        var total = all.Sum(roll => roll);
        var next = 0; // The first roll behind the frame
        foreach (var rolls in frames.Take(LastFrame))
        {
            next += rolls.Count;
            if (IsStrike(rolls)) total += At(all, next) + At(all, next + 1);
            else if (IsSpare(rolls)) total += At(all, next);
        }
        return total;
    }

    // How the frame is written on the sheet: X for a strike, / for a spare, - for no pin.
    public string Marks(int frame)
    {
        List<string> marks = [];
        int? before = null; // What the first roll brought down, when this is the second one at the same pins
        foreach (var fallen in frames[frame])
        {
            if (before is { } first)
            {
                marks.Add(first + fallen == 10 ? "/" : Digit(fallen));
                before = null;
            }
            else if (fallen == 10)
            {
                marks.Add("X");
            }
            else
            {
                marks.Add(Digit(fallen));
                before = fallen;
            }
        }
        return marks.Join("");
    }

    static string Digit(int fallen) => fallen == 0 ? "-" : $"{fallen}";

    static bool IsStrike(List<int> rolls) => At(rolls, 0) == 10;

    static bool IsSpare(List<int> rolls) => At(rolls, 0) < 10 && At(rolls, 0) + At(rolls, 1) == 10;

    static int At(List<int> rolls, int i) => i < rolls.Count ? rolls[i] : 0;
}
