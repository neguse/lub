// It does not compile. Without a window nobody is there to correct it, so lub says why and ends. Of many errors it says the first ones.
using Lub;

class Game : IGame
{
    int frame = "none"; // error: this is a string, not an int

    public void Init() { }

    public void Frame(float dt)
    {
        frame += 1;
    }

    // More than lub says
    static List<int> Names() => [
        n1, // error: there is no n1 here
        n2, // error: there is no n2 here
        n3, // error: there is no n3 here
        n4, // error: there is no n4 here
        n5, // error: there is no n5 here
        n6, // error: there is no n6 here
        n7, // error: there is no n7 here
        n8, // error: there is no n8 here
        n9, // error: there is no n9 here
        n10, // error: there is no n10 here
        n11, // error: there is no n11 here
        n12, // error: there is no n12 here
        n13, // error: there is no n13 here
        n14, // error: there is no n14 here
        n15, // error: there is no n15 here
        n16, // error: there is no n16 here
        n17, // error: there is no n17 here
        n18, // error: there is no n18 here
        n19, // error: there is no n19 here
        n20, // error: there is no n20 here
        n21, // error: there is no n21 here
    ];
}

static class Start
{
    static void Main() { } // error: a game begins with its class : IGame, which the engine makes; it has no Main
}
