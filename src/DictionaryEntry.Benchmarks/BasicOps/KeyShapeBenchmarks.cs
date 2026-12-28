using BenchmarkDotNet.Attributes;

namespace DictionaryEntry.Benchmarks.BasicOps;

/// <summary>
/// Probes with keys that are equal to the stored keys but are not the same instances, as parsed or deserialized keys are.
/// </summary>
public class KeyShapeBenchmarks : StringIntBenchmarkBase
{
    private Dictionary<string, int> _ignoreCaseDictionary = null!;
    private string[] _equalKeys = null!;
    private string[] _upperKeys = null!;

    public override void GlobalSetup()
    {
        base.GlobalSetup();
        _ignoreCaseDictionary = new Dictionary<string, int>(_existingDictionary, StringComparer.OrdinalIgnoreCase);
        _equalKeys = Array.ConvertAll(_keys, key => new string(key.AsSpan()));
        _upperKeys = Array.ConvertAll(_keys, key => key.ToUpperInvariant());
    }

    private static int LookupTraditional(Dictionary<string, int> dict, string key)
    {
        return dict.TryGetValue(key, out var value) ? value : 0;
    }

    private static int LookupEntry(Dictionary<string, int> dict, string key)
    {
        return dict.Entry(key) is { IsOccupied: true } entry ? entry.ValueRef : 0;
    }

    private static int LookupSpanTraditional(Dictionary<string, int> dict, ReadOnlySpan<char> key)
    {
        return dict.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(key, out var value) ? value : 0;
    }

    private static int LookupSpanEntry(Dictionary<string, int> dict, ReadOnlySpan<char> key)
    {
        return dict.Entry(key) is { IsOccupied: true } entry ? entry.ValueRef : 0;
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = BatchSize), BenchmarkCategory("EqualKey")]
    public int EqualKey_Traditional_Exists()
    {
        var sum = 0;
        for (var i = 0; i < BatchSize; i++)
        {
            sum += LookupTraditional(_existingDictionary, _equalKeys[i]);
        }

        return sum;
    }

    [Benchmark(OperationsPerInvoke = BatchSize), BenchmarkCategory("EqualKey")]
    public int EqualKey_Entry_Exists()
    {
        var sum = 0;
        for (var i = 0; i < BatchSize; i++)
        {
            sum += LookupEntry(_existingDictionary, _equalKeys[i]);
        }

        return sum;
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = BatchSize), BenchmarkCategory("IgnoreCase")]
    public int IgnoreCase_Traditional_Exists()
    {
        var sum = 0;
        for (var i = 0; i < BatchSize; i++)
        {
            sum += LookupTraditional(_ignoreCaseDictionary, _upperKeys[i]);
        }

        return sum;
    }

    [Benchmark(OperationsPerInvoke = BatchSize), BenchmarkCategory("IgnoreCase")]
    public int IgnoreCase_Entry_Exists()
    {
        var sum = 0;
        for (var i = 0; i < BatchSize; i++)
        {
            sum += LookupEntry(_ignoreCaseDictionary, _upperKeys[i]);
        }

        return sum;
    }

    [Benchmark(Baseline = true, OperationsPerInvoke = BatchSize), BenchmarkCategory("IgnoreCaseSpan")]
    public int IgnoreCaseSpan_Traditional_Exists()
    {
        var sum = 0;
        for (var i = 0; i < BatchSize; i++)
        {
            sum += LookupSpanTraditional(_ignoreCaseDictionary, _upperKeys[i]);
        }

        return sum;
    }

    [Benchmark(OperationsPerInvoke = BatchSize), BenchmarkCategory("IgnoreCaseSpan")]
    public int IgnoreCaseSpan_Entry_Exists()
    {
        var sum = 0;
        for (var i = 0; i < BatchSize; i++)
        {
            sum += LookupSpanEntry(_ignoreCaseDictionary, _upperKeys[i]);
        }

        return sum;
    }
}
