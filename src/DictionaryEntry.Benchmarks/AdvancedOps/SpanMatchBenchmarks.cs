using BenchmarkDotNet.Attributes;

namespace DictionaryEntry.Benchmarks.AdvancedOps;

public class SpanMatchBenchmarks : StringIntBenchmarkBase
{
    private static int SpanMatchTraditional(Dictionary<string, int> dict, ReadOnlySpan<char> key)
    {
        return dict.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(key, out var value) ? value : 1;
    }

    private static int SpanMatchEntry(Dictionary<string, int> dict, ReadOnlySpan<char> key)
    {
        return dict.Entry(key).Match(
            occupied => occupied.Value,
            _ => 1);
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = BatchSize), BenchmarkCategory("Exists")]
    public int SpanMatch_Traditional_Exists()
    {
        var sum = 0;
        for (var i = 0; i < BatchSize; i++)
        {
            sum += SpanMatchTraditional(_existingDictionary, _keys[i]);
        }

        return sum;
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = BatchSize), BenchmarkCategory("NotExists")]
    public int SpanMatch_Traditional_NotExists()
    {
        var sum = 0;
        for (var i = 0; i < BatchSize; i++)
        {
            sum += SpanMatchTraditional(_emptyDictionary, _keys[i]);
        }

        return sum;
    }

    [Benchmark(OperationsPerInvoke = BatchSize), BenchmarkCategory("Exists")]
    public int SpanMatch_EntryMatch_Exists()
    {
        var sum = 0;
        for (var i = 0; i < BatchSize; i++)
        {
            sum += SpanMatchEntry(_existingDictionary, _keys[i]);
        }

        return sum;
    }

    [Benchmark(OperationsPerInvoke = BatchSize), BenchmarkCategory("NotExists")]
    public int SpanMatch_EntryMatch_NotExists()
    {
        var sum = 0;
        for (var i = 0; i < BatchSize; i++)
        {
            sum += SpanMatchEntry(_emptyDictionary, _keys[i]);
        }

        return sum;
    }
}
