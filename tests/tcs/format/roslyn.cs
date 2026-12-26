// Where `dotnet format whitespace` writes something else (spaces.cs says how to read this). Behind `//-- to C#` stands what comes out there.
//---- in a $"...", no line ends behind a comment, because TinyC# would not read that
record struct A(int X)
{
    string B(A c) => $"{c with	/* one */ { X = 1 }}";
}
//-- becomes
record struct A(int X)
{
    string B(A c) => $"{c with  /* one */ { X = 1 }}";
}
//-- to C#
record struct A(int X)
{
    string B(A c) => $"{c with  /* one */
            { X = 1 }}";
}
//---- a tab behind a text of some lines is as wide as it is there, and not as if it stood where the text begins
class A
{
    List<string> B() => [
        """
        one line
        """	,
        "two"];
}
//-- becomes
class A
{
    List<string> B() => [
        """
        one line
        """ ,
        "two"];
}
//-- to C#
class A
{
    List<string> B() => [
        """
        one line
        """    ,
        "two"];
}
//---- a /** */ on a line of its own brings no space along where nothing stands behind it
class A
{
    int B(int c) => c
        /** one */+ 3;
}
//-- becomes
class A
{
    int B(int c) => c
        /** one */+ 3;
}
//-- to C#
class A
{
    int B(int c) => c
        /** one */ + 3;
}
