// Where a line begins (spaces.cs says how to read this).
//---- a line stands four spaces further right in each { }
namespace A;

class B
{
  int c = 1;
	int d = 2;
      void E()
      {
   if (d > c)
      {
        d = c;
      }
      }
}
//-- becomes
namespace A;

class B
{
    int c = 1;
    int d = 2;
    void E()
    {
        if (d > c)
        {
            d = c;
        }
    }
}
//---- the lines of a switch
class A
{
    void B(int a)
    {
        switch (a)
        {
        case 1 or 2:
        B(3);
        break;
        case 3: {
        B(4);
        break;
        }
        default:
        break;
        }
    }
}
//-- becomes
class A
{
    void B(int a)
    {
        switch (a)
        {
            case 1 or 2:
                B(3);
                break;
            case 3:
                {
                    B(4);
                    break;
                }
            default:
                break;
        }
    }
}
//---- a statement without { } below its if, else or loop
class A
{
    void B(int a, List<int> xs)
    {
        if (a > 1)
        B(1, xs);
        else if (a > 0)
        B(0, xs);
        else
        B(2, xs);
        foreach (var c in xs)
        while (a > c)
        a--;
    }
}
//-- becomes
class A
{
    void B(int a, List<int> xs)
    {
        if (a > 1)
            B(1, xs);
        else if (a > 0)
            B(0, xs);
        else
            B(2, xs);
        foreach (var c in xs)
            while (a > c)
                a--;
    }
}
//---- a line in the middle of a statement keeps its distance to the line where the statement begins
class A
{
    void B(int a)
    {
      a = 1
            + 2
          + 3;
      B(
        1);
    }
}
//-- becomes
class A
{
    void B(int a)
    {
        a = 1
              + 2
            + 3;
        B(
          1);
    }
}
//---- the lines in the { } of a value
class A
{
    public int X = 0;
    public List<int> Y = [];
    void B(int a)
    {
        var b = new A
        {
        X = 1,
        Y = [1, 2],
        };
        var c = a switch
        {
        1 => 2,
        _ =>
        3,
        };
    }
}
//-- becomes
class A
{
    public int X = 0;
    public List<int> Y = [];
    void B(int a)
    {
        var b = new A
        {
            X = 1,
            Y = [1, 2],
        };
        var c = a switch
        {
            1 => 2,
            _ =>
            3,
        };
    }
}
//---- the lines of a [ ] keep their distance too
class A
{
    void B(int a)
    {
      List<int> c = [
        1,
          2,
      ];
      B(
        1);
    }
}
//-- becomes
class A
{
    void B(int a)
    {
        List<int> c = [
          1,
          2,
      ];
        B(
          1);
    }
}
//---- the lines of a text are left alone
class A
{
  string b = """
      one
        two
      """;
}
//-- becomes
class A
{
    string b = """
      one
        two
      """;
}
