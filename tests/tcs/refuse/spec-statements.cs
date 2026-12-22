//---- a named loop is no body of an if
static class Search
{
    static int First(List<List<int>> rows, bool wanted)
    {
        var found = -1;
        if (wanted)
        rows: foreach (var row in rows) //! loop
                foreach (var cell in row)
                    if (cell > 0)
                    {
                        found = cell;
                        break rows;
                    }
        return found;
    }
}
