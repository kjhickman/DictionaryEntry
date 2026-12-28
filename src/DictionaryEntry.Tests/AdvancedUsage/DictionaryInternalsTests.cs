using System.Reflection;

namespace DictionaryEntry.Tests.AdvancedUsage;

public class DictionaryInternalsTests
{
    [Fact]
    public void FreeListReuse_AndResize_MaintainExactParityWithStandardDictionary()
    {
        var actual = new Dictionary<string, string?>(capacity: 4);
        var expected = new Dictionary<string, string?>(capacity: 4);
        var lookup = actual.GetAlternateLookup<ReadOnlySpan<char>>();

        // 1. Insert across multiple resizes via OrInsert, VacantEntry.Insert, and AlternateLookup
        for (var i = 0; i < 80; i++)
        {
            var key = $"item_{i}";
            var val = i % 5 == 0 ? null : $"val_{i}";

            switch (i % 3)
            {
                case 0:
                    actual.Entry(key).OrInsert(val);
                    break;
                case 1:
                    actual.Entry(key).ToVacant().Insert(val);
                    break;
                default:
                    lookup.Entry(key.AsSpan()).OrInsert(val);
                    break;
            }

            expected[key] = val;
        }

        DictionaryAssert.Equal(expected, actual);

        // 2. Remove every 2nd item to populate _freeList / _freeCount
        for (var i = 0; i < 80; i += 2)
        {
            var key = $"item_{i}";
            if (i % 4 == 0)
            {
                actual.Entry(key).ToOccupied().Remove();
            }
            else
            {
                actual.Remove(key);
            }

            expected.Remove(key);
        }

        DictionaryAssert.Equal(expected, actual);

        // 3. Insert new keys to consume _freeList slots and then grow again
        for (var i = 80; i < 150; i++)
        {
            var key = $"item_{i}";
            var val = $"new_{i}";

            if ((i & 1) == 0)
            {
                actual.Entry(key).OrInsert(val);
            }
            else
            {
                lookup.Entry(key.AsSpan()).ToVacant().Insert(val);
            }

            expected[key] = val;
        }

        DictionaryAssert.Equal(expected, actual);
    }

    [Fact]
    public void OccupiedInsert_SurvivesCompactingGcAndHandlesReferenceTypeWriteBarriers()
    {
        var dict = new Dictionary<string, string> { ["target"] = "initial" };
        var occupied = dict.Entry("target").ToOccupied();

        // Allocate pinned/unpinned objects and force a compacting Gen2 GC to encourage heap movement
        var anchor = new List<byte[]>();
        for (var i = 0; i < 200; i++)
        {
            anchor.Add(new byte[1024]);
        }
        anchor.RemoveRange(0, 100);
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);

        occupied.Insert(new string('x', 32));
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);

        Assert.Equal(new string('x', 32), dict["target"]);
        Assert.Equal("initial", occupied.Value);
        GC.KeepAlive(anchor);
    }

    [Fact]
    public void OccupiedInsert_FallsBackSafelyAcrossAllExternalStructuralMutations()
    {
        // 1. External Remove of ANOTHER key (freeCount changes, version unchanged)
        var d1 = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 };
        var occ1 = d1.Entry("a").ToOccupied();
        d1.Remove("b");
        occ1.Insert(10);
        Assert.Equal(10, d1["a"]);
        Assert.False(d1.ContainsKey("b"));

        // 2. External Remove of target key + Add of another key (Count unchanged, version changes, slot reused!)
        var d2 = new Dictionary<string, int>(capacity: 4) { ["a"] = 1, ["b"] = 2 };
        var occ2 = d2.Entry("a").ToOccupied();
        d2.Remove("a");
        d2.Add("c", 3); // reuses 'a's slot on _freeList!
        occ2.Insert(99);
        Assert.Equal(99, d2["a"]);
        Assert.Equal(3, d2["c"]); // 'c' must NOT have been overwritten through occ2's stale slot location!

        // 3. External Clear() when freeCount was 0 (version unchanged, Count becomes 0)
        var d3 = new Dictionary<string, int> { ["a"] = 1 };
        var occ3 = d3.Entry("a").ToOccupied();
        d3.Clear();
        occ3.Insert(42);
        Assert.Equal(42, d3["a"]);
        Assert.Single(d3);

        // 4. External EnsureCapacity / Resize (Count unchanged, version changes, _entries replaced)
        var d4 = new Dictionary<string, int>(capacity: 3) { ["a"] = 1 };
        var occ4 = d4.Entry("a").ToOccupied();
        d4.EnsureCapacity(200);
        occ4.Insert(77);
        Assert.Equal(77, d4["a"]);

        // 5. External TrimExcess (Count unchanged, version changes, _entries replaced)
        var d5 = new Dictionary<string, int>(capacity: 200) { ["a"] = 1 };
        var occ5 = d5.Entry("a").ToOccupied();
        d5.TrimExcess();
        occ5.Insert(88);
        Assert.Equal(88, d5["a"]);

        // 6. AlternateOccupiedEntry with Remove + Add slot reuse
        var d6 = new Dictionary<string, int>(StringComparer.Ordinal) { ["a"] = 1, ["b"] = 2 };
        var lookup = d6.GetAlternateLookup<ReadOnlySpan<char>>();
        var altOcc = lookup.Entry("a".AsSpan()).ToOccupied();
        d6.Remove("a");
        d6.Add("c", 3);
        altOcc.Insert(55);
        Assert.Equal(55, d6["a"]);
        Assert.Equal(3, d6["c"]);
    }

    [Fact]
    public void StringAndAlternateCollisions_Exceeding100Threshold_DelegateCleanlyAndPreserveAllEntries()
    {
        var dict = new Dictionary<string, int>(LowEntropySpanStringComparer.Colliding);
        var lookup = dict.GetAlternateLookup<ReadOnlySpan<char>>();

        for (var i = 0; i < 140; i++)
        {
            var key = $"colliding_{i}";
            if ((i & 1) == 0)
            {
                dict.Entry(key).OrInsert(i * 3);
            }
            else
            {
                lookup.Entry(key.AsSpan()).OrInsert(i * 3);
            }
        }

        Assert.Equal(140, dict.Count);
        for (var i = 0; i < 140; i++)
        {
            var key = $"colliding_{i}";
            Assert.Equal(i * 3, dict[key]);
            Assert.Equal(i * 3, lookup.Entry(key.AsSpan()).ToOccupied().Value);
        }
    }

    [Fact]
    public void ValueTypeKey_WithCustomComparer_RespectsComparerForLookupAndInsert()
    {
        // Keys equal modulo 10
        var dict = new Dictionary<int, int>(Mod10Comparer.Instance);

        dict.Entry(3).OrInsert(100);
        Assert.True(dict.Entry(13).IsOccupied);
        dict.Entry(23).AndModify(static v => v + 50).OrInsert(0);

        Assert.Single(dict);
        Assert.Equal(150, dict[3]);
        Assert.Equal(150, dict[33]);
    }

    [Fact]
    public void VacantInsertions_IncrementVersionAndInvalidateActiveEnumerator()
    {
        var dict = new Dictionary<string, int> { ["a"] = 1 };
        using var enumerator = dict.GetEnumerator();
        Assert.True(enumerator.MoveNext());

        dict.Entry("b").OrInsert(2);

        Assert.Throws<InvalidOperationException>(() => enumerator.MoveNext());
    }

    [Fact]
    public void OccupiedRemove_FallsBackSafelyAcrossAllExternalStructuralMutations()
    {
        // 1. External Remove of ANOTHER key in the same collision chain before occupied.Remove()
        var d1 = new Dictionary<string, int>(LowEntropySpanStringComparer.Colliding)
        {
            ["a"] = 1,
            ["b"] = 2,
            ["c"] = 3,
        };
        var occ1 = d1.Entry("a").ToOccupied();
        d1.Remove("b"); // changes predecessor link for 'a' and changes _freeCount
        Assert.Equal(1, occ1.Remove());
        Assert.Equal(3, d1["c"]);
        Assert.Single(d1);

        // 2. External Remove of target key + Add of another key reusing its slot
        var d2 = new Dictionary<string, int>(capacity: 4) { ["a"] = 1, ["b"] = 2 };
        var occ2 = d2.Entry("a").ToOccupied();
        d2.Remove("a");
        d2.Add("c", 3);
        Assert.Throws<KeyNotFoundException>(() => occ2.Remove());
        Assert.Equal(3, d2["c"]);

        // 3. External EnsureCapacity / Resize before occupied.Remove()
        var d3 = new Dictionary<string, int>(capacity: 3) { ["a"] = 10, ["b"] = 20 };
        var occ3 = d3.Entry("a").ToOccupied();
        d3.EnsureCapacity(200);
        Assert.Equal(("a", 10), occ3.RemoveEntry());
        Assert.Single(d3);

        // 4. AlternateOccupiedEntry.Remove and RemoveEntry across collision chain and external resize
        var d4 = new Dictionary<string, int>(LowEntropySpanStringComparer.Colliding)
        {
            ["k1"] = 10,
            ["k2"] = 20,
            ["k3"] = 30,
        };
        var lookup = d4.GetAlternateLookup<ReadOnlySpan<char>>();
        // Remove middle ('k2'), tail ('k1'), and head ('k3') via fast path
        Assert.Equal(("k2", 20), lookup.Entry("k2".AsSpan()).ToOccupied().RemoveEntry());
        Assert.Equal(10, lookup.Entry("k1".AsSpan()).ToOccupied().Remove());
        Assert.Equal(30, lookup.Entry("k3".AsSpan()).ToOccupied().Remove());
        Assert.Empty(d4);
    }

    [Fact]
    public void LocalEntry_TransitionedFromVacantToOccupied_SupportsSubsequentOccupiedInsertAndRemove()
    {
        var dict = new Dictionary<string, int>(StringComparer.Ordinal);
        var lookup = dict.GetAlternateLookup<ReadOnlySpan<char>>();

        var e1 = dict.Entry("k1");
        e1.OrInsert(10);
        var o1 = e1.ToOccupied();
        Assert.Equal(15, o1.Insert(15));
        Assert.Equal(15, o1.Remove());
        Assert.Empty(dict);

        var e2 = dict.Entry("k2");
        e2.OrDefault() = 20;
        var o2 = e2.ToOccupied();
        Assert.Equal(("k2", 20), o2.RemoveEntry());
        Assert.Empty(dict);

        var e3 = lookup.Entry("k3".AsSpan());
        e3.OrInsert(30);
        var o3 = e3.ToOccupied();
        Assert.Equal(35, o3.Insert(35));
        Assert.Equal(("k3", 35), o3.RemoveEntry());
        Assert.Empty(dict);
    }

    [Fact]
    public void OrdinalFastPath_MatchesBclHashAndLookupAcrossLengthsUnicodeEmbeddedNulAndSlicedSpans()
    {
        var defaultDict = new Dictionary<string, int>(capacity: 64);
        var ordinalDict = new Dictionary<string, int>(capacity: 64, StringComparer.Ordinal);
        var ordinalLookup = ordinalDict.GetAlternateLookup<ReadOnlySpan<char>>();

        var keys = new List<string>
        {
            "",
            "a",
            "ab",
            "abc",
            "abcd",
            "abcde",
            "abcdef",
            "abcdefg",
            "abcdefgh",
            "a\0b",
            "ab\0cd",
            "\0",
            "αβγδεζηθικλμ",
            "emoji_🚀_key_with_surrogates",
        };

        var rng = new Random(42);
        for (var len = 0; len <= 64; len++)
        {
            var chars = new char[len];
            for (var j = 0; j < len; j++)
            {
                chars[j] = (j % 7 == 0) ? (char)rng.Next(0x0370, 0x0400) : (char)rng.Next(32, 127);
            }

            keys.Add(new string(chars));
        }

        // Insert half via Entry/AlternateEntry and half via BCL Add, then cross-verify every key
        // with both freshly-allocated string copies and non-null-terminated sliced spans.
        for (var i = 0; i < keys.Count; i++)
        {
            var key = keys[i];
            if ((i & 1) == 0)
            {
                defaultDict.Entry(key).OrInsert(i);
                var padded = $"Z{key}W";
                ordinalLookup.Entry(padded.AsSpan(1, key.Length)).OrInsert(i);
            }
            else
            {
                defaultDict.TryAdd(key, i);
                ordinalDict.TryAdd(key, i);
            }
        }

        for (var i = 0; i < keys.Count; i++)
        {
            var expected = defaultDict[keys[i]];
            Assert.Equal(expected, ordinalDict[keys[i]]);

            var freshKey = new string(keys[i].AsSpan());
            Assert.True(defaultDict.Entry(freshKey).IsOccupied);
            Assert.Equal(expected, defaultDict.Entry(freshKey).ValueRef);
            Assert.True(ordinalDict.Entry(freshKey).IsOccupied);
            Assert.Equal(expected, ordinalDict.Entry(freshKey).ValueRef);

            var padded = $"X{keys[i]}Y";
            var span = padded.AsSpan(1, keys[i].Length);
            Assert.True(defaultDict.Entry(span).IsOccupied);
            Assert.Equal(expected, defaultDict.Entry(span).ValueRef);
            Assert.True(ordinalLookup.Entry(span).IsOccupied);
            Assert.Equal(expected, ordinalLookup.Entry(span).ValueRef);
            Assert.True(ordinalDict.Entry(span).IsOccupied);
            Assert.Equal(expected, ordinalDict.Entry(span).ValueRef);
        }
    }

    [Theory]
    [InlineData(3, 0)]
    [InlineData(4, 0)]
    [InlineData(5, 1)]
    [InlineData(7, 0)]
    [InlineData(7, 4)]
    [InlineData(8, 0)]
    [InlineData(8, 4)]
    [InlineData(16, 0)]
    [InlineData(16, 8)]
    [InlineData(23, 20)]
    [InlineData(24, 0)]
    [InlineData(24, 12)]
    [InlineData(24, 20)]
    [InlineData(25, 0)]
    [InlineData(28, 24)]
    public void OrdinalKeys_WithEqualHashAndLength_StayDistinct(int length, int windowStart)
    {
        // Each pair of keys has the same hash and differs only inside a window of up to four chars.
        var pairs = FindHashCollisions(length, windowStart);
        Assert.NotEmpty(pairs);

        foreach (var (first, second) in pairs)
        {
            var dict = new Dictionary<string, int> { [first] = 1 };
            Assert.True(dict.Entry(second).IsVacant);
            Assert.True(dict.Entry(second.AsSpan()).IsVacant);

            dict.Entry(second).OrInsert(2);
            Assert.Equal(1, dict.Entry(new string(first.AsSpan())).ValueRef);
            Assert.Equal(2, dict.Entry(new string(second.AsSpan())).ValueRef);
        }
    }

    private static List<(string First, string Second)> FindHashCollisions(int length, int windowStart)
    {
        const int sampleCount = 250_000; // About seven 32-bit collisions are expected.
        var comparer = GetInternalComparer(new Dictionary<string, int>());
        var rng = new Random(42);
        var chars = Enumerable.Repeat('k', length).ToArray();
        var window = chars.AsSpan(windowStart, Math.Min(4, length - windowStart));
        var seen = new Dictionary<int, string>(sampleCount);
        var pairs = new List<(string, string)>();
        for (var i = 0; i < sampleCount; i++)
        {
            foreach (ref var c in window)
            {
                c = (char)rng.Next(1, char.MaxValue);
            }

            var key = new string(chars);
            if (!seen.TryAdd(comparer.GetHashCode(key), key) && seen[comparer.GetHashCode(key)] != key)
            {
                pairs.Add((seen[comparer.GetHashCode(key)], key));
            }
        }

        return pairs;
    }

    private static IEqualityComparer<string> GetInternalComparer(Dictionary<string, int> dictionary) =>
        (IEqualityComparer<string>)typeof(Dictionary<string, int>)
            .GetField("_comparer", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(dictionary)!;

    [Fact]
    public void OrdinalIgnoreCaseEntries_AgreeWithBclAcrossLengthsCasingUnicodeAndLookalikes()
    {
        var keys = new List<string> { "", "a", "ab", "abc", "abcd", "a\0b", "\0", "k", "\u212A", "ß", "é", "abcé", "abcdé" };

        // ASCII pairs that differ only in bit 0x20 but are different keys, at each position the hash treats specially.
        foreach (var pair in new[] { "[{", "]}", "@`", "^~", "\\|", "\0 " })
        {
            for (var prefix = 0; prefix < 5; prefix++)
            {
                keys.Add(new string('x', prefix) + pair[0]);
                keys.Add(new string('x', prefix) + pair[1]);
            }
        }

        var rng = new Random(42);
        for (var len = 1; len <= 40; len++)
        {
            var chars = new char[len];
            for (var j = 0; j < len; j++)
            {
                chars[j] = (char)rng.Next(32, 127);
            }

            keys.Add(new string(chars));
            chars[rng.Next(len)] = (char)rng.Next(0x0370, 0x0400);
            keys.Add(new string(chars));
        }

        var viaEntry = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var viaSpan = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var viaBcl = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < keys.Count; i++)
        {
            viaEntry.Entry(keys[i]).OrInsert(i);
            viaSpan.Entry($"Z{keys[i]}W".AsSpan(1, keys[i].Length)).OrInsert(i);
            viaBcl.TryAdd(keys[i], i);
        }

        Assert.Equal(viaBcl, viaEntry);
        Assert.Equal(viaBcl, viaSpan);

        foreach (var key in keys)
        {
            foreach (var probe in new[] { key, new string(key.AsSpan()), key.ToUpperInvariant(), key.ToLowerInvariant(), key + "x" })
            {
                var expected = viaBcl.TryGetValue(probe, out var value) ? value : -1;
                Assert.Equal(expected, viaEntry.TryGetValue(probe, out value) ? value : -1);
                Assert.Equal(expected, viaBcl.Entry(probe).Match(o => o.Value, _ => -1));
                Assert.Equal(expected, viaBcl.Entry($"Z{probe}W".AsSpan(1, probe.Length)).Match(o => o.Value, _ => -1));
            }
        }
    }

    [Fact]
    public void OrdinalIgnoreCaseCollisions_Exceeding100Threshold_PreserveAllEntries()
    {
        // Swapping 0x20 in non-letters keeps the case-insensitive hash equal while the keys stay distinct.
        var keys = Enumerable.Range(0, 256)
            .Select(i => string.Concat(Enumerable.Range(0, 8).Select(bit => (i >> bit & 1) == 0 ? '[' : '{')))
            .ToArray();

        var dict = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < keys.Length; i++)
        {
            if ((i & 1) == 0)
            {
                dict.Entry(keys[i]).OrInsert(i);
            }
            else
            {
                dict.Entry(keys[i].AsSpan()).OrInsert(i);
            }
        }

        Assert.Equal(keys.Length, dict.Count);
        for (var i = 0; i < keys.Length; i++)
        {
            Assert.Equal(i, dict[keys[i]]);
            Assert.Equal(i, dict.Entry(new string(keys[i].AsSpan())).ValueRef);
            Assert.Equal(i, dict.Entry(keys[i].AsSpan()).ValueRef);
        }
    }

    [Fact]
    public void OrdinalStringAndSpan_MultiEntryBucketChains_HandleFreshStringsAndRemovalCorrectly()
    {
        // High load factor forces many multi-entry hash bucket chains to exercise FindStringOrdinalChain
        // and FindStringSpanOrdinalChain for both hits, misses, and removals.
        var dict = new Dictionary<string, int>(capacity: 11, StringComparer.Ordinal);
        var lookup = dict.GetAlternateLookup<ReadOnlySpan<char>>();

        const int count = 200;
        for (var i = 0; i < count; i++)
        {
            dict[$"chain_key_{i}"] = i * 7;
        }

        for (var i = 0; i < count; i++)
        {
            var fresh = new string($"chain_key_{i}".AsSpan());
            Assert.Equal(i * 7, dict.Entry(fresh).OrInsert(-1));
            Assert.Equal(i * 7, lookup.Entry($"[{fresh}]".AsSpan(1, fresh.Length)).OrInsert(-1));
        }

        // Remove every 3rd key via fresh string and every 5th via span to verify predecessor tracking on chains
        for (var i = 0; i < count; i++)
        {
            var key = $"chain_key_{i}";
            if (i % 3 == 0)
            {
                var fresh = new string(key.AsSpan());
                Assert.Equal(i * 7, dict.Entry(fresh).ToOccupied().Remove());
                Assert.True(dict.Entry(fresh).IsVacant);
            }
            else if (i % 5 == 0)
            {
                var padded = $"<{key}>";
                Assert.Equal((key, i * 7), lookup.Entry(padded.AsSpan(1, key.Length)).ToOccupied().RemoveEntry());
                Assert.True(lookup.Entry(padded.AsSpan(1, key.Length)).IsVacant);
            }
        }

        for (var i = 0; i < count; i++)
        {
            var key = $"chain_key_{i}";
            var expectedPresent = i % 3 != 0 && i % 5 != 0;
            Assert.Equal(expectedPresent, dict.ContainsKey(key));
            Assert.Equal(expectedPresent, dict.Entry(new string(key.AsSpan())).IsOccupied);
            Assert.Equal(expectedPresent, lookup.Entry(key.AsSpan()).IsOccupied);
        }
    }

    [Fact]
    public void ToOccupiedRemove_OnEntryHeldAcrossResize_RemovesKeyWithoutCorruptingBuckets()
    {
        var grown = new Dictionary<int, int>(3) { [4] = 40 };
        var heldAcrossGrowth = grown.Entry(4);
        grown.EnsureCapacity(11);
        AssertRemovedCleanly(grown, heldAcrossGrowth.ToOccupied(), 4);

        var trimmed = new Dictionary<int, int>(1000) { [997] = 40 };
        var heldAcrossTrim = trimmed.Entry(997);
        trimmed.TrimExcess();
        AssertRemovedCleanly(trimmed, heldAcrossTrim.ToOccupied(), 997);

        static void AssertRemovedCleanly(Dictionary<int, int> dict, OccupiedEntry<int, int> occupied, int key)
        {
            Assert.Equal(40, occupied.Remove());
            Assert.False(dict.ContainsKey(key));

            for (var i = 0; i < 50; i++)
            {
                dict[i] = i;
            }

            Assert.Equal(Enumerable.Range(0, 50), dict.Keys.Order());
            Assert.All(Enumerable.Range(0, 50), i => Assert.Equal(i, dict[i]));
        }
    }

    [Fact]
    public void OccupiedRemove_AfterClear_ThrowsKeyNotFoundWithoutCorruptingDictionary()
    {
        var d1 = new Dictionary<string, int>(StringComparer.Ordinal) { ["a"] = 1, ["b"] = 2 };
        var occ1 = d1.Entry("a").ToOccupied();
        d1.Clear();
        Assert.Throws<KeyNotFoundException>(() => occ1.Remove());
        Assert.Empty(d1);

        var d2 = new Dictionary<string, int>(StringComparer.Ordinal) { ["a"] = 1, ["b"] = 2 };
        Assert.Throws<KeyNotFoundException>(() =>
        {
            var lookup = d2.GetAlternateLookup<ReadOnlySpan<char>>();
            var altOcc = lookup.Entry("a".AsSpan()).ToOccupied();
            d2.Clear();
            altOcc.Remove();
        });
        Assert.Empty(d2);
    }

    private sealed class Mod10Comparer : IEqualityComparer<int>
    {
        public static readonly Mod10Comparer Instance = new();
        public bool Equals(int x, int y) => Math.Abs(x % 10) == Math.Abs(y % 10);
        public int GetHashCode(int obj) => Math.Abs(obj % 10);
    }
}
