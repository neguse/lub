namespace TinySystem;

// Those that wait, the one that was added first at the front.
partial class Queue<T>
{
    // What waits is items[first] and all behind it. What stands before has been taken away and leaves when it is half of all.
    List<T> items = [];
    int first = 0;

    // To the end.
    public void Enqueue(T item)
    {
        items.Add(item);
    }

    // The first one. It stays where it is.
    public T Peek() => first < items.Count ? items[first] : throw new Exception("the queue is empty");

    // Takes the first one away.
    public T Dequeue()
    {
        var item = Peek();
        first++;
        if (first * 2 > items.Count)
        {
            items = items.Skip(first);
            first = 0;
        }
        return item;
    }

    public void Clear()
    {
        items = [];
        first = 0;
    }

    // A list of its own, the first one first: the queue may change while one walks it.
    public List<T> Items() => items.Skip(first);

    int Size() => items.Count - first;
}
