using System.Globalization;
using System.Text;

Console.OutputEncoding = Encoding.UTF8;
if (args is ["--help"] or ["-h"])
{
    Console.WriteLine("dotnet run -- [--exact] <вместимость> <размер1> <размер2> ...");
    return 0;
}

try
{
    var exact = args.Length > 0 && args[0] == "--exact";
    var input = exact ? args[1..] : args;
    if (input.Length is < 2 or > 2001)
        throw new FormatException("Укажите вместимость и размеры от 1 до 2000 грузов.");
    if (exact && input.Length > 31)
        throw new FormatException("Точный поиск поддерживает до 30 грузов.");

    var capacity = Size(input[0]);
    var items = input.Skip(1).Select((size, index) => new Cargo(index + 1, Size(size))).ToArray();
    if (items.Any(item => item.Size > capacity))
        throw new FormatException("Размер груза превышает вместимость контейнера.");

    var solution = new Optimizer(capacity, items).Pack(exact);
    Console.WriteLine($"Контейнеров: {solution.Bins.Count}.");
    Console.WriteLine($"Нижняя оценка: {solution.LowerBound}.");
    if (solution.Proven)
        Console.WriteLine("Минимум доказан.");
    else if (solution.LimitReached)
        Console.WriteLine("Лимит перебора достигнут. Показано лучшее найденное решение.");
    else
        Console.WriteLine("Показано решение эвристики.");

    for (var index = 0; index < solution.Bins.Count; index++)
    {
        var bin = solution.Bins[index];
        Console.WriteLine($"{index + 1}: {bin.Sum(item => item.Size)}/{capacity} — " +
                          string.Join(", ", bin.Select(item => $"#{item.Id}({item.Size})")));
    }
    return 0;
}
catch (FormatException error)
{
    Console.Error.WriteLine($"Ошибка ввода: {error.Message}");
    return 2;
}

static int Size(string text) =>
    int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var size) && size > 0
        ? size
        : throw new FormatException($"Ожидается положительное целое число: {text}.");

sealed record Cargo(int Id, int Size);
sealed record Packing(List<List<Cargo>> Bins, int LowerBound, bool Proven, bool LimitReached);

sealed class Optimizer
{
    private const int SearchBudget = 500_000;
    private readonly int capacity;
    private readonly Cargo[] cargo;
    private readonly long[] suffixTotal;
    private readonly int lowerBound;
    private readonly List<Cargo>[] working;
    private readonly int[] remaining;
    private List<List<Cargo>> best = [];
    private int visited;
    private bool limitReached;

    public Optimizer(int capacity, Cargo[] items)
    {
        this.capacity = capacity;
        cargo = items.OrderByDescending(item => item.Size).ThenBy(item => item.Id).ToArray();
        suffixTotal = new long[cargo.Length + 1];
        for (var index = cargo.Length - 1; index >= 0; index--)
            suffixTotal[index] = cargo[index].Size + suffixTotal[index + 1];
        lowerBound = Ceiling(suffixTotal[0]);
        working = Enumerable.Range(0, cargo.Length).Select(_ => new List<Cargo>()).ToArray();
        remaining = new int[cargo.Length];
    }

    public Packing Pack(bool exact)
    {
        best = Greedy();
        if (exact && best.Count > lowerBound)
            Search(0, 0, 0);
        return new Packing(best, lowerBound, best.Count == lowerBound || exact && !limitReached, limitReached);
    }

    private List<List<Cargo>> Greedy()
    {
        var bins = new List<List<Cargo>>();
        var free = new List<int>();
        foreach (var item in cargo)
        {
            var selected = -1;
            for (var index = 0; index < free.Count; index++)
            {
                if (free[index] >= item.Size && (selected < 0 || free[index] < free[selected]))
                    selected = index;
            }
            if (selected < 0)
            {
                selected = bins.Count;
                bins.Add([]);
                free.Add(capacity);
            }
            bins[selected].Add(item);
            free[selected] -= item.Size;
        }
        return bins;
    }

    private void Search(int itemIndex, int used, long freeTotal)
    {
        if (best.Count == lowerBound || limitReached)
            return;
        if (++visited > SearchBudget)
        {
            limitReached = true;
            return;
        }
        if (used + Ceiling(Math.Max(0, suffixTotal[itemIndex] - freeTotal)) >= best.Count)
            return;
        if (itemIndex == cargo.Length)
        {
            best = working.Take(used).Select(bin => bin.ToList()).ToList();
            return;
        }

        var item = cargo[itemIndex];
        var seenCapacity = new HashSet<int>();
        for (var index = 0; index < used; index++)
        {
            if (remaining[index] < item.Size || !seenCapacity.Add(remaining[index]))
                continue;
            working[index].Add(item);
            remaining[index] -= item.Size;
            Search(itemIndex + 1, used, freeTotal - item.Size);
            remaining[index] += item.Size;
            working[index].RemoveAt(working[index].Count - 1);
            if (best.Count == lowerBound || limitReached)
                return;
        }

        if (used + 1 < best.Count)
        {
            working[used].Add(item);
            remaining[used] = capacity - item.Size;
            Search(itemIndex + 1, used + 1, freeTotal + remaining[used]);
            working[used].Clear();
        }
    }

    private int Ceiling(long value) => (int)((value + capacity - 1) / capacity);
}
