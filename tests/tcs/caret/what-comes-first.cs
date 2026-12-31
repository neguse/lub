//---- what the place asks for, and the nearer the sooner
class Game
{
    int count = 1;
    int lives = 3;
    float speed = 2;
    static int Unused() => 0;
    void Run(float dt)
    {
        lives -= 1;
        speed += dt;
        int next = l
        //         ^> lives Unused count int dt speed float Run Game
    }
}
//---- what stands below counts too
class Game
{
    float near = 1;
    float far = 1;
    float farther = 1;
    void Stop()
    {
        farther = 0;
    }
    void Run()
    {
        n
        //^> near Run far farther
        near = 0;
        far = 0;
    }
}
//---- what the file does not have comes last
//-- game.cs
class Game
{
    int score = 0;
    void Run()
    {
        int more = O
        //         ^> score Other int Run Another
        score = Other.Best();
    }
}
//-- others.cs
static class Another { public static int Best() => 1; }
static class Other { public static int Best() => 1; }
//---- a name of an enum was written where its last word was
enum Key { Space, Enter, Left }
static class Input { public static bool IsDown(Key key) => true; }
class Game
{
    void Run()
    {
        if (Input.IsDown(Key.Left)) { }
        if (Input.IsDown(K
        //               ^> Key.Left Key.Space Key.Enter Input Key Run key:
    }
}
//---- that something else has the last word of it does not bring it to the front
enum Key { Space, Enter, Y }
static class Input { public static bool IsDown(Key key) => true; }
class Bat { public int Y = 1; }
class Game
{
    void Run(Bat bat)
    {
        if (Input.IsDown(Key.Enter)) { }
        bat.Y = 2;
        if (Input.IsDown(K
        //               ^> Key.Enter Key.Space Key.Y Input bat Key
    }
}
//---- nobody sets a name of an enum to itself
enum Phase { Ready, Play }
class Game
{
    Phase phase = Phase.Ready;
    Phase next = Phase.Play;
    int count = 0;
    void Run()
    {
        phase = p
        //      ^> Phase.Play next Phase.Ready phase
        count = c
        //      ^> count
    }
}
