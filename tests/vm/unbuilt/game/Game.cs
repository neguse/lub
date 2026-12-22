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

    // error: 21 names that are not there
    static List<int> Names() => [n1, n2, n3, n4, n5, n6, n7, n8, n9, n10, n11, n12, n13, n14, n15, n16, n17, n18, n19, n20, n21];
}
