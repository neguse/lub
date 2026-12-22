// Queue, Grid, Random and Enum.
using TinySystem;

namespace LibRest;

enum Direction { Up, Right, Down, Left }

static class Program
{
    static void Main()
    {
        Queues();
        QueueAgainstNumbers();
        Grids();
        Randoms();
        Shares();
        Console.WriteLine(Enum.GetValues<Direction>().Select(d => d == Direction.Down ? "down" : "other").Join(" "));
        var directions = Enum.GetValues<Direction>();
        directions.RemoveAt(0);
        Console.WriteLine($"{directions.Count} {Enum.GetValues<Direction>().Count}");
    }

    static string Row(List<int> numbers) => numbers.Select(n => $"{n}").Join(" ");

    static void Queues()
    {
        Queue<int> queue = [];
        foreach (var n in Lists.Repeat(1, 3)) queue.Enqueue(queue.Count + n);
        queue.Enqueue(4);
        Console.WriteLine($"{queue.Dequeue()} {queue.Peek()} {queue.Dequeue()} {queue.Count}: {Row(queue.Items())}");
        queue.Enqueue(5);
        while (queue.Count > 0) Console.WriteLine($"{queue.Dequeue()}, {queue.Count} left");
        queue.Enqueue(6);
        queue.Clear();
        queue.Enqueue(7);
        Console.WriteLine($"{queue.Count}: {Row(queue.Items())}");
    }

    static void QueueAgainstNumbers()
    {
        var random = new Random { Seed = 5 };
        Queue<int> queue = [];
        var next = 0;
        var first = 0;
        var wrong = 0;
        for (var step = 0; step < 20000; step++)
        {
            if (queue.Count == 0 || random.Next(100) < (step / 1000 % 2 == 0 ? 70 : 30))
            {
                queue.Enqueue(next);
                next++;
            }
            else
            {
                if (queue.Dequeue() != first) wrong++;
                first++;
            }
            if (queue.Count != next - first) wrong++;
            if (step % 500 == 0)
            {
                var items = queue.Items();
                for (var i = 0; i < items.Count; i++)
                    if (items[i] != first + i) wrong++;
            }
        }
        Console.WriteLine($"queue wrong {wrong}");
    }

    static void Grids()
    {
        var grid = Grid<int>.Make(3, 2, 0);
        for (var y = 0; y < grid.Height(); y++)
            for (var x = 0; x < grid.Width(); x++) grid[x, y] = y * 10 + x;
        grid[2, 1] += 100;
        Console.WriteLine($"{grid.Width()} x {grid.Height()}: {grid[0, 0]} {grid[2, 0]} {grid[0, 1]} {grid[2, 1]}");
        Console.WriteLine($"{grid.Has(0, 0)} {grid.Has(2, 1)} {grid.Has(3, 0)} {grid.Has(0, 2)} {grid.Has(-1, 0)} {grid.Has(0, -1)}");
        Console.WriteLine($"{Grid<string>.Make(0, 5, "").Has(0, 0)}");
    }

    static void Randoms()
    {
        var random = new Random { Seed = 1234567 };
        List<long> bits = [];
        for (var i = 0; i < 5; i++) bits.Add(random.NextBits());
        Console.WriteLine(bits.Select(n => $"{n}").Join(" "));
        // The state is two plain numbers, so it can be written down and taken up again.
        var again = new Random { Seed = 1234567, Given = 3 };
        Console.WriteLine($"{again.NextBits() == bits[3]} {again.Given}");
        var small = new Random { Seed = 0 };
        Console.WriteLine($"{small.Next(6)} {small.Next(6)} {small.Next(6)} {small.Next(0)} {small.Next(1)} {small.Next(int.MaxValue)}");
        Console.WriteLine($"{small.NextSingle()} {small.NextDouble()} {small.Pick(["a", "b", "c"])}");
    }

    static void Shares()
    {
        var random = new Random { Seed = 99 };
        var seen = Lists.Repeat(0, 6);
        var least = 1f;
        var most = 0f;
        for (var i = 0; i < 60000; i++)
        {
            seen[random.Next(6)]++;
            var x = random.NextSingle();
            least = Math.Min(least, x);
            most = Math.Max(most, x);
        }
        Console.WriteLine($"{seen.All(n => n > 9600 && n < 10400)} {least >= 0f && least < 0.001f} {most < 1f && most > 0.999f}");
    }
}
