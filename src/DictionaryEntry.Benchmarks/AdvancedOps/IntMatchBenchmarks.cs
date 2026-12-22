using BenchmarkDotNet.Attributes;

namespace DictionaryEntry.Benchmarks.AdvancedOps;

public class IntMatchBenchmarks : IntIntBenchmarkBase
{
    private static int IntMatchTraditional(Dictionary<int, int> dict, int key)
    {
        return dict.TryGetValue(key, out var value) ? value : 1;
    }

    private static int IntMatchEntry(Dictionary<int, int> dict, int key)
    {
        return dict.Entry(key).Match(
            occupied => occupied.Value,
            _ => 1);
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = BatchSize), BenchmarkCategory("Exists")]
    public int IntMatch_Traditional_Exists()
    {
        var sum = 0;
        for (var i = 0; i < BatchSize; i++)
        {
            sum += IntMatchTraditional(_existingDictionary, i);
        }

        return sum;
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = BatchSize), BenchmarkCategory("NotExists")]
    public int IntMatch_Traditional_NotExists()
    {
        var sum = 0;
        for (var i = 0; i < BatchSize; i++)
        {
            sum += IntMatchTraditional(_emptyDictionary, i);
        }

        return sum;
    }

    [Benchmark(OperationsPerInvoke = BatchSize), BenchmarkCategory("Exists")]
    public int IntMatch_EntryMatch_Exists()
    {
        var sum = 0;
        for (var i = 0; i < BatchSize; i++)
        {
            sum += IntMatchEntry(_existingDictionary, i);
        }

        return sum;
    }

    [Benchmark(OperationsPerInvoke = BatchSize), BenchmarkCategory("NotExists")]
    public int IntMatch_EntryMatch_NotExists()
    {
        var sum = 0;
        for (var i = 0; i < BatchSize; i++)
        {
            sum += IntMatchEntry(_emptyDictionary, i);
        }

        return sum;
    }
}
