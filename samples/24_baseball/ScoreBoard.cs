using Lub;

// Red bats in the top half of an inning.
enum Team { Red, Blue }

// What stands on the score board, and the rules that count it.
class ScoreBoard
{
    // Three innings, and up to two more when nobody leads
    const int Innings = 3;
    const int MostInnings = 5;

    public int Inning = 1;
    public Team Batting = Team.Red;
    public int Red = 0;
    public int Blue = 0;
    public int Balls = 0;
    public int Strikes = 0;
    public int Outs = 0;

    public string Notice = "PLAY BALL!";
    public Color NoticeColor = Yellow;
    public float NoticeAge = 0;

    static readonly Color Yellow = new Color(1, 0.95f, 0.5f);

    public Team Fielding() => Batting == Team.Red ? Team.Blue : Team.Red;

    public void Announce(string notice, Color color)
    {
        Notice = notice;
        NoticeColor = color;
        NoticeAge = 0;
    }

    public void AnnounceStart()
    {
        Announce("PLAY BALL!", Yellow);
    }

    public void AddRun()
    {
        if (Batting == Team.Red) Red++;
        else Blue++;
        Announce("RUN SCORED!", new Color(1, 0.9f, 0.4f));
    }

    public void NextBatter()
    {
        Balls = 0;
        Strikes = 0;
    }

    // The other team bats now. Gives false when there is no other half, because the match is over.
    public bool NextHalf()
    {
        NextBatter();
        Outs = 0;
        if (Batting == Team.Blue) Inning++;
        Batting = Fielding();
        return Inning <= Innings || Red == Blue && Inning <= MostInnings;
    }

    public void AnnounceEnd()
    {
        if (Red == Blue) Announce("DRAW", new Color(0.9f, 0.9f, 0.95f));
        else Announce($"GAME SET  {NameOf(Red > Blue ? Team.Red : Team.Blue)} WINS!", new Color(1, 0.9f, 0.4f));
    }

    public static string NameOf(Team team) => team switch
    {
        Team.Red => "RED",
        Team.Blue => "BLUE",
    };
}
