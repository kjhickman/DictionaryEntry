using BenchmarkDotNet.Attributes;

namespace DictionaryEntry.Benchmarks.BasicOps;

/// <summary>
/// Removes every key and inserts it again, so each insert reuses a freed slot, as a cache with eviction does.
/// </summary>
public class RefillBenchmarks : IntIntBenchmarkBase
{
    private static void RemoveTraditional(Dictionary<int, int> dict, int key)
    {
        dict.Remove(key, out _);
    }

    private static void RemoveEntry(Dictionary<int, int> dict, int key)
    {
        if (dict.Entry(key).TryGetOccupied(out var occupied))
        {
            occupied.Remove();
        }
    }

    private static void AddTraditional(Dictionary<int, int> dict, int key)
    {
        if (!dict.TryGetValue(key, out _))
        {
            dict[key] = 10;
        }
    }

    private static void AddEntry(Dictionary<int, int> dict, int key)
    {
        dict.Entry(key).OrInsert(10);
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = BatchSize * 2), BenchmarkCategory("Refill")]
    public int Refill_Traditional()
    {
        for (var i = 0; i < BatchSize; i++)
        {
            RemoveTraditional(_existingDictionary, i);
        }

        for (var i = 0; i < BatchSize; i++)
        {
            AddTraditional(_existingDictionary, i);
        }

        return _existingDictionary.Count;
    }

    [Benchmark(OperationsPerInvoke = BatchSize * 2), BenchmarkCategory("Refill")]
    public int Refill_Entry()
    {
        for (var i = 0; i < BatchSize; i++)
        {
            RemoveEntry(_existingDictionary, i);
        }

        for (var i = 0; i < BatchSize; i++)
        {
            AddEntry(_existingDictionary, i);
        }

        return _existingDictionary.Count;
    }
}
