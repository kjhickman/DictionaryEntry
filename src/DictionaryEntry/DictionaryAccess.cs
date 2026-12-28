using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace DictionaryEntry;

internal static class DictionaryAccess
{
    internal const int UnknownIndex = -1;

    /// <summary>
    /// Matches <c>Dictionary&lt;TKey, TValue&gt;.StartOfFreeList</c> (<c>-3</c>).
    /// </summary>
    internal const int StartOfFreeList = -3;

    /// <summary>
    /// Matches <c>HashHelpers.HashCollisionThreshold</c> (<c>100</c>), above which <see cref="string"/>-keyed
    /// dictionaries may upgrade from non-randomized to randomized hashing during insertion.
    /// </summary>
    internal const uint HashCollisionThreshold = 100;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint FastMod(uint value, uint divisor, ulong multiplier) =>
        (uint)(((((multiplier * value) >> 32) + 1) * divisor) >> 32);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint GetFastOrdinalHashCode(string key)
    {
        uint hash1 = (5381 << 16) + 5381;
        uint hash2 = hash1;

        ref uint ptr = ref Unsafe.As<char, uint>(ref Unsafe.AsRef(in key.GetPinnableReference()));
        int length = key.Length;

        while (length > 2)
        {
            length -= 4;
            hash1 = (BitOperations.RotateLeft(hash1, 5) + hash1) ^ ptr;
            hash2 = (BitOperations.RotateLeft(hash2, 5) + hash2) ^ Unsafe.Add(ref ptr, 1);
            ptr = ref Unsafe.Add(ref ptr, 2);
        }

        if (length > 0)
        {
            hash2 = (BitOperations.RotateLeft(hash2, 5) + hash2) ^ ptr;
        }

        return hash1 + (hash2 * 1566083941);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint GetFastOrdinalHashCode(ReadOnlySpan<char> key)
    {
        uint hash1 = (5381 << 16) + 5381;
        uint hash2 = hash1;

        ref uint ptr = ref Unsafe.As<char, uint>(ref MemoryMarshal.GetReference(key));
        int length = key.Length;

        while (length >= 4)
        {
            length -= 4;
            hash1 = (BitOperations.RotateLeft(hash1, 5) + hash1) ^ ptr;
            hash2 = (BitOperations.RotateLeft(hash2, 5) + hash2) ^ Unsafe.Add(ref ptr, 1);
            ptr = ref Unsafe.Add(ref ptr, 2);
        }

        if (length > 0)
        {
            uint tail;
            if (length >= 2)
            {
                if (length == 3)
                {
                    hash1 = (BitOperations.RotateLeft(hash1, 5) + hash1) ^ ptr;
                    tail = Unsafe.Add(ref Unsafe.As<uint, char>(ref ptr), 2);
                }
                else
                {
                    tail = ptr;
                }
            }
            else
            {
                tail = Unsafe.As<uint, char>(ref ptr);
            }

            hash2 = (BitOperations.RotateLeft(hash2, 5) + hash2) ^ tail;
        }

        return hash1 + (hash2 * 1566083941);
    }

    /// <summary>
    /// Computes the hash <c>Dictionary</c> uses for <see cref="StringComparer.OrdinalIgnoreCase"/> keys.
    /// </summary>
    /// <returns><c>false</c> if <paramref name="key"/> has a non-ASCII character, which only the BCL can case-fold.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryGetFastOrdinalIgnoreCaseHashCode(ReadOnlySpan<char> key, out uint hashCode)
    {
        const uint LowercaseBits = 0x0020_0020;
        const uint NonAsciiBits = 0xFF80_FF80;

        uint hash1 = (5381 << 16) + 5381;
        uint hash2 = hash1;

        ref byte ptr = ref Unsafe.As<char, byte>(ref MemoryMarshal.GetReference(key));
        int length = key.Length;

        while (length >= 4)
        {
            uint p0 = Unsafe.ReadUnaligned<uint>(ref ptr);
            uint p1 = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref ptr, sizeof(uint)));
            if (((p0 | p1) & NonAsciiBits) != 0)
            {
                hashCode = 0;
                return false;
            }

            length -= 4;
            hash1 = (BitOperations.RotateLeft(hash1, 5) + hash1) ^ (p0 | LowercaseBits);
            hash2 = (BitOperations.RotateLeft(hash2, 5) + hash2) ^ (p1 | LowercaseBits);
            ptr = ref Unsafe.Add(ref ptr, sizeof(ulong));
        }

        uint seen = 0;
        if (length > 0)
        {
            uint tail;
            if (length == 1)
            {
                tail = key[^1];
            }
            else
            {
                tail = Unsafe.ReadUnaligned<uint>(ref ptr);
                if (length == 3)
                {
                    seen = tail;
                    hash1 = (BitOperations.RotateLeft(hash1, 5) + hash1) ^ (tail | LowercaseBits);
                    tail = key[^1];
                }
            }

            seen |= tail;
            hash2 = (BitOperations.RotateLeft(hash2, 5) + hash2) ^ (tail | LowercaseBits);
        }

        hashCode = hash1 + (hash2 * 1566083941);
        return (seen & NonAsciiBits) == 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool SpanEqualsOrdinalIgnoreCase(ReadOnlySpan<char> span, string target) =>
        span.Length == target.Length &&
        (Unsafe.AreSame(ref MemoryMarshal.GetReference(span), ref Unsafe.AsRef(in target.GetPinnableReference())) ||
         span.Equals(target, StringComparison.OrdinalIgnoreCase));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool StringEqualsNonNull(string a, string b) =>
        ReferenceEquals(a, b) ||
        (a.Length == b.Length &&
         MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in a.GetPinnableReference()), a.Length)
             .SequenceEqual(MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in b.GetPinnableReference()), b.Length)));

    /// <summary>
    /// Longest key compared inline. Past about 28 chars the call to the vectorized comparison is faster.
    /// </summary>
    private const int MaxInlineEqualsLength = 24;

    /// <summary>
    /// Compares two short strings with no calls, so an inlined lookup does not spill registers around it.
    /// </summary>
    /// <returns><c>true</c> if the strings are equal; <c>false</c> if they differ or are too long to compare inline.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool ShortStringEquals(string a, string b)
    {
        int length = a.Length;
        if (length != b.Length || length > MaxInlineEqualsLength)
        {
            return false;
        }

        ref byte x = ref Unsafe.As<char, byte>(ref Unsafe.AsRef(in a.GetPinnableReference()));
        ref byte y = ref Unsafe.As<char, byte>(ref Unsafe.AsRef(in b.GetPinnableReference()));
        if (length < 4)
        {
            // Two reads that may overlap. The last one takes in the null terminator.
            return length == 0 ||
                   (Unsafe.ReadUnaligned<uint>(ref x) == Unsafe.ReadUnaligned<uint>(ref y) &&
                    Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref x, (length - 1) * sizeof(char))) ==
                    Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref y, (length - 1) * sizeof(char))));
        }

        // The last read may overlap the one before it.
        nint last = (nint)(length - 4) * sizeof(char);
        for (nint offset = 0; offset < last; offset += sizeof(ulong))
        {
            if (Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref x, offset)) !=
                Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref y, offset)))
            {
                return false;
            }
        }

        return Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref x, last)) ==
               Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref y, last));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool SpanEqualsNonNullString(ReadOnlySpan<char> span, string target) =>
        span.Length == target.Length &&
        span.SequenceEqual(MemoryMarshal.CreateReadOnlySpan(ref Unsafe.AsRef(in target.GetPinnableReference()), target.Length));
}

internal static class StringSpanComparerCache
{
    public static readonly IEqualityComparer<string>? Ordinal =
        DictionaryAccess<string, byte>.GetComparer(new Dictionary<string, byte>(StringComparer.Ordinal));

    public static readonly IEqualityComparer<string>? Default =
        DictionaryAccess<string, byte>.GetComparer(new Dictionary<string, byte>());

    public static readonly IEqualityComparer<string>? OrdinalIgnoreCase =
        DictionaryAccess<string, byte>.GetComparer(new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase));

    public static readonly IAlternateEqualityComparer<ReadOnlySpan<char>, string>? OrdinalIgnoreCaseSpan =
        OrdinalIgnoreCase as IAlternateEqualityComparer<ReadOnlySpan<char>, string>;

    public static readonly bool UseFastOrdinalHash = VerifyFastOrdinalHash();

    public static readonly bool UseFastOrdinalIgnoreCaseHash = VerifyFastOrdinalIgnoreCaseHash();

    private static bool VerifyFastOrdinalIgnoreCaseHash()
    {
        if (!BitConverter.IsLittleEndian || OrdinalIgnoreCase is null || OrdinalIgnoreCaseSpan is null)
        {
            return false;
        }

        ReadOnlySpan<string> samples =
            ["", "a", "aB", "AbC", "abCD", "[\\]^_`", "Content-Length", "a\0B", "{key_255}", "header_KEY_255"];

        foreach (var sample in samples)
        {
            if (!DictionaryAccess.TryGetFastOrdinalIgnoreCaseHashCode(sample, out uint actual) ||
                actual != (uint)OrdinalIgnoreCase.GetHashCode(sample))
            {
                return false;
            }
        }

        return true;
    }

    private static bool VerifyFastOrdinalHash()
    {
        if (!BitConverter.IsLittleEndian ||
            Ordinal is not IAlternateEqualityComparer<ReadOnlySpan<char>, string> altOrdinal ||
            Default is null)
        {
            return false;
        }

        ReadOnlySpan<string> samples =
        [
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
            "header_key_255",
            "αβγδεζη",
        ];

        foreach (var sample in samples)
        {
            uint expected = (uint)Ordinal.GetHashCode(sample);
            if ((uint)Default.GetHashCode(sample) != expected)
            {
                return false;
            }

            if (DictionaryAccess.GetFastOrdinalHashCode(sample) != expected)
            {
                return false;
            }

            var padded = $"Z{sample}W";
            var span = padded.AsSpan(1, sample.Length);
            if ((uint)altOrdinal.GetHashCode(span) != expected ||
                DictionaryAccess.GetFastOrdinalHashCode(span) != expected)
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// Provides direct, zero-overhead access to <see cref="Dictionary{TKey, TValue}"/> internals via
/// <see cref="UnsafeAccessorAttribute"/> so vacant insertions reuse the already-computed hash code
/// and <see cref="OccupiedEntry{TKey, TValue}"/> / <see cref="AlternateOccupiedEntry{TKey, TValue, TAlternateKey}"/>
/// update or remove the entry slot in O(1) when the dictionary has not been structurally modified.
/// </summary>
internal static class DictionaryAccess<TKey, TValue> where TKey : notnull
{
    internal struct RawEntry
    {
        public uint hashCode;
        public int next;
        public TKey key;
        public TValue value;
    }

    private sealed class RawDictionary
    {
#pragma warning disable CS0649 // Populated by Dictionary<TKey, TValue>; accessed via Unsafe.As
        public int[]? _buckets;
        public RawEntry[]? _entries;
#pragma warning restore CS0649
    }

    private static class FastMod64
    {
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_fastModMultiplier")]
        public static extern ref ulong GetFastModMultiplier(Dictionary<TKey, TValue> dictionary);
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_buckets")]
    public static extern ref int[]? GetBuckets(Dictionary<TKey, TValue> dictionary);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_comparer")]
    public static extern ref IEqualityComparer<TKey>? GetComparer(Dictionary<TKey, TValue> dictionary);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_count")]
    public static extern ref int GetCount(Dictionary<TKey, TValue> dictionary);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_freeList")]
    public static extern ref int GetFreeList(Dictionary<TKey, TValue> dictionary);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_freeCount")]
    public static extern ref int GetFreeCount(Dictionary<TKey, TValue> dictionary);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_version")]
    public static extern ref int GetVersion(Dictionary<TKey, TValue> dictionary);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "Resize")]
    public static extern void Resize(Dictionary<TKey, TValue> dictionary);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int ForceBclFallbackVersion(Dictionary<TKey, TValue> dictionary) =>
        ~GetVersion(dictionary);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint GetBucketIndex(Dictionary<TKey, TValue> dictionary, int[] buckets, uint hashCode) =>
        IntPtr.Size == 8
            ? DictionaryAccess.FastMod(hashCode, (uint)buckets.Length, FastMod64.GetFastModMultiplier(dictionary))
            : hashCode % (uint)buckets.Length;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static RawEntry[]? GetEntries(Dictionary<TKey, TValue> dictionary) =>
        Unsafe.As<RawDictionary>(dictionary)._entries;

    /// <summary>
    /// Captures <c>(_freeCount, _version)</c>.
    /// Paired with a <c>(uint)entryIndex &lt; (uint)_count</c> check at mutation time, any structural change
    /// (insert/resize/trim increments <c>_version</c>, <c>Remove</c> increments <c>_freeCount</c>,
    /// and <c>Clear</c> resets <c>_count</c> to <c>0</c>) invalidates the cached slot.
    /// </summary>
    /// <remarks>
    /// Do not merge the two reads into one 64-bit load. Inserts and removes write these fields as 32-bit stores,
    /// which the CPU cannot forward to a wider load, so the next entry after a mutation would stall.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong GetOccupiedStamp(Dictionary<TKey, TValue> dictionary) =>
        ((ulong)(uint)GetVersion(dictionary) << 32) | (uint)GetFreeCount(dictionary);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void WriteOccupiedValue(Dictionary<TKey, TValue> dictionary, int entryIndex, TValue newValue) =>
        Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(GetEntries(dictionary)!), (nint)(uint)entryIndex).value = newValue;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TValue RemoveOccupied(
        Dictionary<TKey, TValue> dictionary,
        int entryIndex,
        int prevOrBucket,
        out TKey actualKey)
    {
        ref RawEntry firstEntry = ref MemoryMarshal.GetArrayDataReference(GetEntries(dictionary)!);
        ref RawEntry target = ref Unsafe.Add(ref firstEntry, (nint)(uint)entryIndex);

        int next = target.next;
        actualKey = target.key;
        TValue value = target.value;

        if (prevOrBucket < 0)
        {
            if (typeof(TKey).IsValueType)
            {
                int[] buckets = GetBuckets(dictionary)!;
                uint bucketIndex = GetBucketIndex(dictionary, buckets, target.hashCode);
                Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(buckets), (nint)bucketIndex) = next + 1;
            }
            else
            {
                Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(GetBuckets(dictionary)!), (nint)(uint)~prevOrBucket) = next + 1;
            }
        }
        else
        {
            Unsafe.Add(ref firstEntry, (nint)(uint)prevOrBucket).next = next;
        }

        target.next = DictionaryAccess.StartOfFreeList - GetFreeList(dictionary);

        if (RuntimeHelpers.IsReferenceOrContainsReferences<TKey>())
        {
            target.key = default!;
        }

        if (RuntimeHelpers.IsReferenceOrContainsReferences<TValue>())
        {
            target.value = default!;
        }

        GetFreeList(dictionary) = entryIndex;
        GetFreeCount(dictionary)++;
        return value;
    }

    private readonly ref struct SlowFindResult
    {
        public readonly ref TValue ValueRef;
        public readonly ulong State;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public SlowFindResult(ref TValue valueRef, ulong state)
        {
            ValueRef = ref valueRef;
            State = state;
        }
    }

    // Unused outs are set to 0 because Unsafe.SkipInit keeps the caller's zero-init live across the lookup,
    // which the JIT spills to the stack on every call.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref TValue FindValue(
        Dictionary<TKey, TValue> dictionary,
        TKey key,
        out int indexOrHash,
        out int prevOrVersion,
        out int emptyBucketIndex)
    {
        if (key is null)
        {
            DictionaryThrowHelper.ThrowKeyNull();
        }

        int[]? buckets = GetBuckets(dictionary);
        if (buckets is null)
        {
            indexOrHash = 0;
            prevOrVersion = ForceBclFallbackVersion(dictionary);
            emptyBucketIndex = -1;
            return ref Unsafe.NullRef<TValue>();
        }

        uint hashCode;
        uint bucketIndex;
        IEqualityComparer<TKey>? comparer = GetComparer(dictionary);
        if (typeof(TKey).IsValueType && comparer is null)
        {
            hashCode = (uint)EqualityComparer<TKey>.Default.GetHashCode(key);
            bucketIndex = GetBucketIndex(dictionary, buckets, hashCode);
            int i = Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(buckets), (nint)bucketIndex) - 1;
            RawEntry[] entries = GetEntries(dictionary)!;
            if ((uint)i < (uint)entries.Length)
            {
                int last = -1;
                uint collisionCount = 0;
                do
                {
                    ref RawEntry entry = ref entries[i];
                    if (entry.hashCode == hashCode && EqualityComparer<TKey>.Default.Equals(entry.key, key))
                    {
                        indexOrHash = i;
                        prevOrVersion = last;
                        emptyBucketIndex = 0;
                        return ref entry.value;
                    }

                    last = i;
                    i = entry.next;
                    collisionCount++;
                    if (collisionCount > (uint)entries.Length)
                    {
                        DictionaryThrowHelper.ThrowConcurrentOperations();
                    }
                } while ((uint)i < (uint)entries.Length);

                emptyBucketIndex = -1;
            }
            else
            {
                emptyBucketIndex = (int)bucketIndex;
            }
        }
        else
        {
            hashCode = (uint)comparer!.GetHashCode(key);
            buckets = GetBuckets(dictionary)!;
            bucketIndex = GetBucketIndex(dictionary, buckets, hashCode);
            int i = Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(buckets), (nint)bucketIndex) - 1;
            RawEntry[] entries = GetEntries(dictionary)!;
            if ((uint)i < (uint)entries.Length)
            {
                int prev = typeof(TKey).IsValueType ? -1 : ~(int)bucketIndex;
                uint collisionCount = 0;
                do
                {
                    ref RawEntry entry = ref entries[i];
                    if (entry.hashCode == hashCode && comparer.Equals(entry.key, key))
                    {
                        indexOrHash = i;
                        prevOrVersion = prev;
                        emptyBucketIndex = 0;
                        return ref entry.value;
                    }

                    prev = i;
                    i = entry.next;
                    collisionCount++;
                    if (collisionCount > (uint)entries.Length)
                    {
                        DictionaryThrowHelper.ThrowConcurrentOperations();
                    }
                } while ((uint)i < (uint)entries.Length);

                if (typeof(TKey) == typeof(string) && collisionCount > DictionaryAccess.HashCollisionThreshold)
                {
                    indexOrHash = (int)hashCode;
                    prevOrVersion = ForceBclFallbackVersion(dictionary);
                    emptyBucketIndex = -1;
                    return ref Unsafe.NullRef<TValue>();
                }

                emptyBucketIndex = -1;
            }
            else
            {
                emptyBucketIndex = (int)bucketIndex;
            }
        }

        indexOrHash = (int)hashCode;
        prevOrVersion = GetVersion(dictionary);
        return ref Unsafe.NullRef<TValue>();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref TValue FindStringValue(
        Dictionary<TKey, TValue> dictionary,
        string key,
        out int indexOrHash,
        out int prevOrVersion,
        out int emptyBucketIndex)
    {
        if (key is null)
        {
            DictionaryThrowHelper.ThrowKeyNull();
        }

        int[]? buckets = GetBuckets(dictionary);
        if (buckets is null)
        {
            indexOrHash = 0;
            prevOrVersion = ForceBclFallbackVersion(dictionary);
            emptyBucketIndex = -1;
            return ref Unsafe.NullRef<TValue>();
        }

        IEqualityComparer<TKey>? comparer = GetComparer(dictionary);
        if (!ReferenceEquals(comparer, StringSpanComparerCache.Default) &&
            !ReferenceEquals(comparer, StringSpanComparerCache.Ordinal))
        {
            SlowFindResult slow = FindValueWithComparer(dictionary, (TKey)(object)key, comparer!);
            indexOrHash = (int)slow.State;
            prevOrVersion = (int)(slow.State >> 32);
            emptyBucketIndex = -1;
            return ref slow.ValueRef;
        }

        uint hashCode = DictionaryAccess.GetFastOrdinalHashCode(key);
        uint bucketIndex = GetBucketIndex(dictionary, buckets, hashCode);
        int i = Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(buckets), (nint)bucketIndex) - 1;
        if (i >= 0)
        {
            RawEntry[] entries = GetEntries(dictionary)!;
            if ((uint)i < (uint)entries.Length)
            {
                ref RawEntry entry = ref entries[i];
                ulong prevAndIndex;
                if (entry.hashCode == hashCode)
                {
#if NET10_0_OR_GREATER
                    if (ReferenceEquals(entry.key, key) ||
                        DictionaryAccess.ShortStringEquals(Unsafe.As<string>(entry.key), key))
#else
                    // Comparing inline slows misses and inserts by 20-50% on .NET 9, so the outlined lookup does it there.
                    if (ReferenceEquals(entry.key, key))
#endif
                    {
                        indexOrHash = i;
                        prevOrVersion = ~(int)bucketIndex;
                        emptyBucketIndex = 0;
                        return ref entry.value;
                    }

                    prevAndIndex = ((ulong)(uint)~(int)bucketIndex << 32) | (uint)i;
                }
                else
                {
                    int next = entry.next;
                    if ((uint)next >= (uint)entries.Length)
                    {
                        goto NonEmptyMiss;
                    }

                    prevAndIndex = ((ulong)(uint)i << 32) | (uint)next;
                }

                SlowFindResult slow = FindStringOrdinalChain(
                    dictionary,
                    key,
                    hashCode,
                    prevAndIndex);
                indexOrHash = (int)slow.State;
                prevOrVersion = (int)(slow.State >> 32);
                emptyBucketIndex = -1;
                return ref slow.ValueRef;
            }

        NonEmptyMiss:
            emptyBucketIndex = -1;
        }
        else
        {
            emptyBucketIndex = (int)bucketIndex;
        }

        indexOrHash = (int)hashCode;
        prevOrVersion = GetVersion(dictionary);
        return ref Unsafe.NullRef<TValue>();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static SlowFindResult FindStringOrdinalChain(
        Dictionary<TKey, TValue> dictionary,
        string key,
        uint hashCode,
        ulong prevAndIndex)
    {
        RawEntry[] entries = GetEntries(dictionary)!;
        int prev = (int)(prevAndIndex >> 32);
        int i = (int)prevAndIndex;
        uint collisionCount = prev < 0 ? 0u : 1u;
        do
        {
            ref RawEntry entry = ref entries[i];
            if (entry.hashCode == hashCode &&
                DictionaryAccess.StringEqualsNonNull(Unsafe.As<string>(entry.key), key))
            {
                return new SlowFindResult(ref entry.value, ((ulong)(uint)prev << 32) | (uint)i);
            }

            prev = i;
            i = entry.next;
            collisionCount++;
            if (collisionCount > (uint)entries.Length)
            {
                DictionaryThrowHelper.ThrowConcurrentOperations();
            }
        } while ((uint)i < (uint)entries.Length);

        if (collisionCount > DictionaryAccess.HashCollisionThreshold)
        {
            return new SlowFindResult(
                ref Unsafe.NullRef<TValue>(),
                ((ulong)(uint)ForceBclFallbackVersion(dictionary) << 32) | hashCode);
        }

        return new SlowFindResult(
            ref Unsafe.NullRef<TValue>(),
            ((ulong)(uint)GetVersion(dictionary) << 32) | hashCode);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static SlowFindResult FindStringOrdinalIgnoreCase(Dictionary<TKey, TValue> dictionary, ReadOnlySpan<char> key)
    {
        if (!DictionaryAccess.TryGetFastOrdinalIgnoreCaseHashCode(key, out uint hashCode))
        {
            hashCode = (uint)StringSpanComparerCache.OrdinalIgnoreCaseSpan!.GetHashCode(key);
        }

        int[] buckets = GetBuckets(dictionary)!;
        uint bucketIndex = GetBucketIndex(dictionary, buckets, hashCode);
        int i = Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(buckets), (nint)bucketIndex) - 1;
        RawEntry[] entries = GetEntries(dictionary)!;
        int prev = ~(int)bucketIndex;
        uint collisionCount = 0;
        while ((uint)i < (uint)entries.Length)
        {
            ref RawEntry entry = ref entries[i];
            if (entry.hashCode == hashCode &&
                DictionaryAccess.SpanEqualsOrdinalIgnoreCase(key, Unsafe.As<string>(entry.key)))
            {
                return new SlowFindResult(ref entry.value, ((ulong)(uint)prev << 32) | (uint)i);
            }

            prev = i;
            i = entry.next;
            collisionCount++;
            if (collisionCount > (uint)entries.Length)
            {
                DictionaryThrowHelper.ThrowConcurrentOperations();
            }
        }

        int version = collisionCount > DictionaryAccess.HashCollisionThreshold
            ? ForceBclFallbackVersion(dictionary)
            : GetVersion(dictionary);
        return new SlowFindResult(ref Unsafe.NullRef<TValue>(), ((ulong)(uint)version << 32) | hashCode);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static SlowFindResult FindValueWithComparer(
        Dictionary<TKey, TValue> dictionary,
        TKey key,
        IEqualityComparer<TKey> comparer)
    {
        if (!typeof(TKey).IsValueType &&
            StringSpanComparerCache.UseFastOrdinalIgnoreCaseHash &&
            ReferenceEquals(comparer, StringSpanComparerCache.OrdinalIgnoreCase))
        {
            return FindStringOrdinalIgnoreCase(dictionary, Unsafe.As<string>(key));
        }

        uint hashCode = (uint)comparer.GetHashCode(key);
        int[] buckets = GetBuckets(dictionary)!;
        uint bucketIndex = GetBucketIndex(dictionary, buckets, hashCode);
        int i = Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(buckets), (nint)bucketIndex) - 1;
        RawEntry[] entries = GetEntries(dictionary)!;
        if ((uint)i < (uint)entries.Length)
        {
            int prev = typeof(TKey).IsValueType ? -1 : ~(int)bucketIndex;
            uint collisionCount = 0;
            do
            {
                ref RawEntry entry = ref entries[i];
                if (entry.hashCode == hashCode && comparer.Equals(entry.key, key))
                {
                    return new SlowFindResult(ref entry.value, ((ulong)(uint)prev << 32) | (uint)i);
                }

                prev = i;
                i = entry.next;
                collisionCount++;
                if (collisionCount > (uint)entries.Length)
                {
                    DictionaryThrowHelper.ThrowConcurrentOperations();
                }
            } while ((uint)i < (uint)entries.Length);

            if (typeof(TKey) == typeof(string) && collisionCount > DictionaryAccess.HashCollisionThreshold)
            {
                return new SlowFindResult(
                    ref Unsafe.NullRef<TValue>(),
                    ((ulong)(uint)ForceBclFallbackVersion(dictionary) << 32) | hashCode);
            }
        }

        return new SlowFindResult(
            ref Unsafe.NullRef<TValue>(),
            ((ulong)(uint)GetVersion(dictionary) << 32) | hashCode);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref TValue FindStringSpanOrdinalValue(
        Dictionary<TKey, TValue> dictionary,
        ReadOnlySpan<char> span,
        out int indexOrHash,
        out int prevOrVersion,
        out int emptyBucketIndex)
    {
        int[]? buckets = GetBuckets(dictionary);
        if (buckets is null)
        {
            indexOrHash = 0;
            prevOrVersion = ForceBclFallbackVersion(dictionary);
            emptyBucketIndex = -1;
            return ref Unsafe.NullRef<TValue>();
        }

        uint hashCode = DictionaryAccess.GetFastOrdinalHashCode(span);
        uint bucketIndex = GetBucketIndex(dictionary, buckets, hashCode);
        int i = Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(buckets), (nint)bucketIndex) - 1;
        if (i >= 0)
        {
            RawEntry[] entries = GetEntries(dictionary)!;
            if ((uint)i < (uint)entries.Length)
            {
                ref RawEntry entry = ref entries[i];
                if (entry.hashCode == hashCode &&
                    DictionaryAccess.SpanEqualsNonNullString(span, Unsafe.As<string>(entry.key)))
                {
                    indexOrHash = i;
                    prevOrVersion = ~(int)bucketIndex;
                    emptyBucketIndex = 0;
                    return ref entry.value;
                }

                int next = entry.next;
                if ((uint)next < (uint)entries.Length)
                {
                    SlowFindResult slow = FindStringSpanOrdinalChain(
                        dictionary,
                        span,
                        hashCode,
                        ((ulong)(uint)i << 32) | (uint)next);
                    indexOrHash = (int)slow.State;
                    prevOrVersion = (int)(slow.State >> 32);
                    emptyBucketIndex = -1;
                    return ref slow.ValueRef;
                }
            }

            emptyBucketIndex = -1;
        }
        else
        {
            emptyBucketIndex = (int)bucketIndex;
        }

        indexOrHash = (int)hashCode;
        prevOrVersion = GetVersion(dictionary);
        return ref Unsafe.NullRef<TValue>();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static SlowFindResult FindStringSpanOrdinalChain(
        Dictionary<TKey, TValue> dictionary,
        ReadOnlySpan<char> span,
        uint hashCode,
        ulong prevAndIndex)
    {
        RawEntry[] entries = GetEntries(dictionary)!;
        int prev = (int)(prevAndIndex >> 32);
        int i = (int)prevAndIndex;
        uint collisionCount = 1;
        do
        {
            ref RawEntry entry = ref entries[i];
            if (entry.hashCode == hashCode &&
                DictionaryAccess.SpanEqualsNonNullString(span, Unsafe.As<string>(entry.key)))
            {
                return new SlowFindResult(ref entry.value, ((ulong)(uint)prev << 32) | (uint)i);
            }

            prev = i;
            i = entry.next;
            collisionCount++;
            if (collisionCount > (uint)entries.Length)
            {
                DictionaryThrowHelper.ThrowConcurrentOperations();
            }
        } while ((uint)i < (uint)entries.Length);

        if (collisionCount > DictionaryAccess.HashCollisionThreshold)
        {
            return new SlowFindResult(
                ref Unsafe.NullRef<TValue>(),
                ((ulong)(uint)ForceBclFallbackVersion(dictionary) << 32) | hashCode);
        }

        return new SlowFindResult(
            ref Unsafe.NullRef<TValue>(),
            ((ulong)(uint)GetVersion(dictionary) << 32) | hashCode);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref TValue FindAlternateValue<TAlternateKey>(
        Dictionary<TKey, TValue> dictionary,
        TAlternateKey key,
        out int indexOrHash,
        out int prevOrVersion,
        out int emptyBucketIndex)
        where TAlternateKey : notnull, allows ref struct
    {
        if (typeof(TKey) == typeof(string) && typeof(TAlternateKey) == typeof(ReadOnlySpan<char>) &&
            StringSpanComparerCache.UseFastOrdinalHash)
        {
            IEqualityComparer<TKey>? rawComparer = GetComparer(dictionary);
            if (ReferenceEquals(rawComparer, StringSpanComparerCache.Ordinal) ||
                ReferenceEquals(rawComparer, StringSpanComparerCache.Default))
            {
                return ref FindStringSpanOrdinalValue(
                    dictionary,
                    Unsafe.As<TAlternateKey, ReadOnlySpan<char>>(ref key),
                    out indexOrHash,
                    out prevOrVersion,
                    out emptyBucketIndex);
            }

            return ref FindAlternateValueSlowUnpacked(
                dictionary,
                key,
                out indexOrHash,
                out prevOrVersion,
                out emptyBucketIndex);
        }

        if (GetBuckets(dictionary) is null)
        {
            indexOrHash = 0;
            prevOrVersion = ForceBclFallbackVersion(dictionary);
            emptyBucketIndex = -1;
            return ref Unsafe.NullRef<TValue>();
        }

        var comparer = Unsafe.As<IAlternateEqualityComparer<TAlternateKey, TKey>>(GetComparer(dictionary)!);
        uint hashCode = (uint)comparer.GetHashCode(key);
        int[] buckets = GetBuckets(dictionary)!;
        uint bucketIndex = GetBucketIndex(dictionary, buckets, hashCode);
        int i = Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(buckets), (nint)bucketIndex) - 1;
        RawEntry[] entries = GetEntries(dictionary)!;
        if ((uint)i < (uint)entries.Length)
        {
            int prev = typeof(TKey).IsValueType ? -1 : ~(int)bucketIndex;
            uint collisionCount = 0;
            do
            {
                ref RawEntry entry = ref entries[i];
                if (entry.hashCode == hashCode && comparer.Equals(key, entry.key))
                {
                    indexOrHash = i;
                    prevOrVersion = prev;
                    emptyBucketIndex = 0;
                    return ref entry.value;
                }

                prev = i;
                i = entry.next;
                collisionCount++;
                if (collisionCount > (uint)entries.Length)
                {
                    DictionaryThrowHelper.ThrowConcurrentOperations();
                }
            } while ((uint)i < (uint)entries.Length);

            if (typeof(TKey) == typeof(string) && collisionCount > DictionaryAccess.HashCollisionThreshold)
            {
                indexOrHash = (int)hashCode;
                prevOrVersion = ForceBclFallbackVersion(dictionary);
                emptyBucketIndex = -1;
                return ref Unsafe.NullRef<TValue>();
            }

            emptyBucketIndex = -1;
        }
        else
        {
            emptyBucketIndex = (int)bucketIndex;
        }

        indexOrHash = (int)hashCode;
        prevOrVersion = GetVersion(dictionary);
        return ref Unsafe.NullRef<TValue>();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ref TValue FindAlternateValueSlowUnpacked<TAlternateKey>(
        Dictionary<TKey, TValue> dictionary,
        TAlternateKey key,
        out int indexOrHash,
        out int prevOrVersion,
        out int emptyBucketIndex)
        where TAlternateKey : notnull, allows ref struct
    {
        SlowFindResult slow = FindAlternateValueSlow(dictionary, key);
        indexOrHash = (int)slow.State;
        prevOrVersion = (int)(slow.State >> 32);
        emptyBucketIndex = -1;
        return ref slow.ValueRef;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static SlowFindResult FindAlternateValueSlow<TAlternateKey>(
        Dictionary<TKey, TValue> dictionary,
        TAlternateKey key)
        where TAlternateKey : notnull, allows ref struct
    {
        if (GetBuckets(dictionary) is null)
        {
            return new SlowFindResult(
                ref Unsafe.NullRef<TValue>(),
                (ulong)(uint)ForceBclFallbackVersion(dictionary) << 32);
        }

        if (typeof(TAlternateKey) == typeof(ReadOnlySpan<char>) &&
            StringSpanComparerCache.UseFastOrdinalIgnoreCaseHash &&
            ReferenceEquals(GetComparer(dictionary), StringSpanComparerCache.OrdinalIgnoreCase))
        {
            return FindStringOrdinalIgnoreCase(dictionary, Unsafe.As<TAlternateKey, ReadOnlySpan<char>>(ref key));
        }

        var comparer = Unsafe.As<IAlternateEqualityComparer<TAlternateKey, TKey>>(GetComparer(dictionary)!);
        uint hashCode = (uint)comparer.GetHashCode(key);
        int[] buckets = GetBuckets(dictionary)!;
        uint bucketIndex = GetBucketIndex(dictionary, buckets, hashCode);
        int i = Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(buckets), (nint)bucketIndex) - 1;
        RawEntry[] entries = GetEntries(dictionary)!;
        if ((uint)i < (uint)entries.Length)
        {
            int prev = typeof(TKey).IsValueType ? -1 : ~(int)bucketIndex;
            uint collisionCount = 0;
            do
            {
                ref RawEntry entry = ref entries[i];
                if (entry.hashCode == hashCode && comparer.Equals(key, entry.key))
                {
                    return new SlowFindResult(ref entry.value, ((ulong)(uint)prev << 32) | (uint)i);
                }

                prev = i;
                i = entry.next;
                collisionCount++;
                if (collisionCount > (uint)entries.Length)
                {
                    DictionaryThrowHelper.ThrowConcurrentOperations();
                }
            } while ((uint)i < (uint)entries.Length);

            if (typeof(TKey) == typeof(string) && collisionCount > DictionaryAccess.HashCollisionThreshold)
            {
                return new SlowFindResult(
                    ref Unsafe.NullRef<TValue>(),
                    ((ulong)(uint)ForceBclFallbackVersion(dictionary) << 32) | hashCode);
            }
        }

        return new SlowFindResult(
            ref Unsafe.NullRef<TValue>(),
            ((ulong)(uint)GetVersion(dictionary) << 32) | hashCode);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref TValue AddVacant(
        Dictionary<TKey, TValue> dictionary,
        TKey key,
        uint hashCode,
        int snapshotVersion,
        int emptyBucketIndex,
        bool overwriteIfStale = false)
    {
        if (GetVersion(dictionary) != snapshotVersion)
        {
            return ref AddStaleOrUninitialized(dictionary, key, overwriteIfStale);
        }

        return ref InsertWithKnownHash(dictionary, key, hashCode, snapshotVersion, emptyBucketIndex);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref TValue AddVacant(
        Dictionary<TKey, TValue> dictionary,
        TKey key,
        TValue value,
        uint hashCode,
        int snapshotVersion,
        int emptyBucketIndex,
        bool overwriteIfStale = false)
    {
        if (GetVersion(dictionary) != snapshotVersion)
        {
            ref TValue staleSlot = ref AddStaleOrUninitialized(dictionary, key, overwriteIfStale);
            staleSlot = value;
            return ref staleSlot;
        }

        return ref InsertWithKnownHash(dictionary, key, value, hashCode, snapshotVersion, emptyBucketIndex);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void AddVacantValue(
        Dictionary<TKey, TValue> dictionary,
        TKey key,
        TValue value,
        uint hashCode,
        int snapshotVersion,
        int emptyBucketIndex,
        bool overwriteIfStale = false)
    {
        if (GetVersion(dictionary) != snapshotVersion)
        {
            AddStaleOrUninitialized(dictionary, key, overwriteIfStale) = value;
            return;
        }

        InsertWithKnownHashValue(dictionary, key, value, hashCode, snapshotVersion, emptyBucketIndex);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref TValue AddAlternateVacant<TAlternateKey>(
        Dictionary<TKey, TValue> dictionary,
        TAlternateKey key,
        uint hashCode,
        int snapshotVersion,
        int emptyBucketIndex,
        bool overwriteIfStale = false)
        where TAlternateKey : notnull, allows ref struct
    {
        if (GetVersion(dictionary) != snapshotVersion)
        {
            return ref AddAlternateStaleOrUninitialized(dictionary, key, overwriteIfStale);
        }

        if (typeof(TKey) == typeof(string) && typeof(TAlternateKey) == typeof(ReadOnlySpan<char>))
        {
            IEqualityComparer<TKey>? rawComparer = GetComparer(dictionary);
            if (ReferenceEquals(rawComparer, StringSpanComparerCache.Ordinal) ||
                ReferenceEquals(rawComparer, StringSpanComparerCache.Default) ||
                ReferenceEquals(rawComparer, StringSpanComparerCache.OrdinalIgnoreCase))
            {
                string created = Unsafe.As<TAlternateKey, ReadOnlySpan<char>>(ref key).ToString();
                return ref InsertWithKnownHash(
                    dictionary,
                    Unsafe.As<string, TKey>(ref created),
                    hashCode,
                    snapshotVersion,
                    emptyBucketIndex);
            }
        }

        TKey actualKey = CreateAlternateKey(dictionary, key);
        if (GetVersion(dictionary) != snapshotVersion)
        {
            return ref AddStaleOrUninitialized(dictionary, actualKey, overwriteIfStale);
        }

        return ref InsertWithKnownHash(dictionary, actualKey, hashCode, snapshotVersion, emptyBucketIndex);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ref TValue AddAlternateVacant<TAlternateKey>(
        Dictionary<TKey, TValue> dictionary,
        TAlternateKey key,
        TValue value,
        uint hashCode,
        int snapshotVersion,
        int emptyBucketIndex,
        bool overwriteIfStale = false)
        where TAlternateKey : notnull, allows ref struct
    {
        if (GetVersion(dictionary) != snapshotVersion)
        {
            ref TValue staleSlot = ref AddAlternateStaleOrUninitialized(dictionary, key, overwriteIfStale);
            staleSlot = value;
            return ref staleSlot;
        }

        if (typeof(TKey) == typeof(string) && typeof(TAlternateKey) == typeof(ReadOnlySpan<char>))
        {
            IEqualityComparer<TKey>? rawComparer = GetComparer(dictionary);
            if (ReferenceEquals(rawComparer, StringSpanComparerCache.Ordinal) ||
                ReferenceEquals(rawComparer, StringSpanComparerCache.Default) ||
                ReferenceEquals(rawComparer, StringSpanComparerCache.OrdinalIgnoreCase))
            {
                string created = Unsafe.As<TAlternateKey, ReadOnlySpan<char>>(ref key).ToString();
                return ref InsertWithKnownHash(
                    dictionary,
                    Unsafe.As<string, TKey>(ref created),
                    value,
                    hashCode,
                    snapshotVersion,
                    emptyBucketIndex);
            }
        }

        TKey actualKey = CreateAlternateKey(dictionary, key);
        if (GetVersion(dictionary) != snapshotVersion)
        {
            ref TValue staleSlot = ref AddStaleOrUninitialized(dictionary, actualKey, overwriteIfStale);
            staleSlot = value;
            return ref staleSlot;
        }

        return ref InsertWithKnownHash(dictionary, actualKey, value, hashCode, snapshotVersion, emptyBucketIndex);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void AddAlternateVacantValue<TAlternateKey>(
        Dictionary<TKey, TValue> dictionary,
        TAlternateKey key,
        TValue value,
        uint hashCode,
        int snapshotVersion,
        int emptyBucketIndex,
        bool overwriteIfStale = false)
        where TAlternateKey : notnull, allows ref struct
    {
        if (GetVersion(dictionary) != snapshotVersion)
        {
            AddAlternateStaleOrUninitialized(dictionary, key, overwriteIfStale) = value;
            return;
        }

        if (typeof(TKey) == typeof(string) && typeof(TAlternateKey) == typeof(ReadOnlySpan<char>))
        {
            IEqualityComparer<TKey>? rawComparer = GetComparer(dictionary);
            if (ReferenceEquals(rawComparer, StringSpanComparerCache.Ordinal) ||
                ReferenceEquals(rawComparer, StringSpanComparerCache.Default) ||
                ReferenceEquals(rawComparer, StringSpanComparerCache.OrdinalIgnoreCase))
            {
                string created = Unsafe.As<TAlternateKey, ReadOnlySpan<char>>(ref key).ToString();
                InsertWithKnownHashValue(
                    dictionary,
                    Unsafe.As<string, TKey>(ref created),
                    value,
                    hashCode,
                    snapshotVersion,
                    emptyBucketIndex);
                return;
            }
        }

        TKey actualKey = CreateAlternateKey(dictionary, key);
        if (GetVersion(dictionary) != snapshotVersion)
        {
            AddStaleOrUninitialized(dictionary, actualKey, overwriteIfStale) = value;
            return;
        }

        InsertWithKnownHashValue(dictionary, actualKey, value, hashCode, snapshotVersion, emptyBucketIndex);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static TKey CreateAlternateKey<TAlternateKey>(Dictionary<TKey, TValue> dictionary, TAlternateKey key)
        where TAlternateKey : notnull, allows ref struct
    {
        var comparer = Unsafe.As<IAlternateEqualityComparer<TAlternateKey, TKey>>(GetComparer(dictionary)!);
        TKey actualKey = comparer.Create(key);
        if (actualKey is null)
        {
            DictionaryThrowHelper.ThrowKeyNull();
        }

        return actualKey;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ref TValue InsertWithKnownHash(
        Dictionary<TKey, TValue> dictionary,
        TKey key,
        uint hashCode,
        int snapshotVersion,
        int emptyBucketIndex)
    {
        RawEntry[] entries = GetEntries(dictionary)!;
        int count = GetCount(dictionary);

        // Fast path: no free-list entries and spare capacity (collision threshold was already verified during FindValue).
        if (GetFreeCount(dictionary) == 0 && (uint)count < (uint)entries.Length)
        {
            int[] buckets = GetBuckets(dictionary)!;
            int next;
            if (emptyBucketIndex >= 0)
            {
                next = -1;
                Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(buckets), (nint)(uint)emptyBucketIndex) = count + 1;
            }
            else
            {
                uint bucketIndex = GetBucketIndex(dictionary, buckets, hashCode);
                ref int bucket = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(buckets), (nint)bucketIndex);
                next = bucket - 1;
                bucket = count + 1;
            }

            GetCount(dictionary) = count + 1;
            GetVersion(dictionary) = snapshotVersion + 1;
            ref RawEntry entry = ref entries[count];
            entry.hashCode = hashCode;
            entry.next = next;
            entry.key = key;
            return ref entry.value;
        }

        return ref InsertWithKnownHashSlow(dictionary, key, hashCode);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ref TValue InsertWithKnownHash(
        Dictionary<TKey, TValue> dictionary,
        TKey key,
        TValue value,
        uint hashCode,
        int snapshotVersion,
        int emptyBucketIndex)
    {
        RawEntry[] entries = GetEntries(dictionary)!;
        int count = GetCount(dictionary);

        if (GetFreeCount(dictionary) == 0 && (uint)count < (uint)entries.Length)
        {
            int[] buckets = GetBuckets(dictionary)!;
            int next;
            if (emptyBucketIndex >= 0)
            {
                next = -1;
                Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(buckets), (nint)(uint)emptyBucketIndex) = count + 1;
            }
            else
            {
                uint bucketIndex = GetBucketIndex(dictionary, buckets, hashCode);
                ref int bucket = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(buckets), (nint)bucketIndex);
                next = bucket - 1;
                bucket = count + 1;
            }

            GetCount(dictionary) = count + 1;
            GetVersion(dictionary) = snapshotVersion + 1;
            ref RawEntry entry = ref entries[count];
            entry.hashCode = hashCode;
            entry.next = next;
            if (!RuntimeHelpers.IsReferenceOrContainsReferences<TValue>())
            {
                entry.value = value;
                entry.key = key;
            }
            else
            {
                entry.key = key;
                entry.value = value;
            }

            return ref entry.value;
        }

        ref TValue slowSlot = ref InsertWithKnownHashSlow(dictionary, key, hashCode);
        slowSlot = value;
        return ref slowSlot;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void InsertWithKnownHashValue(
        Dictionary<TKey, TValue> dictionary,
        TKey key,
        TValue value,
        uint hashCode,
        int snapshotVersion,
        int emptyBucketIndex)
    {
        RawEntry[] entries = GetEntries(dictionary)!;
        int count = GetCount(dictionary);

        if (GetFreeCount(dictionary) == 0 && (uint)count < (uint)entries.Length)
        {
            int[] buckets = GetBuckets(dictionary)!;
            int next;
            if (emptyBucketIndex >= 0)
            {
                next = -1;
                Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(buckets), (nint)(uint)emptyBucketIndex) = count + 1;
            }
            else
            {
                uint bucketIndex = GetBucketIndex(dictionary, buckets, hashCode);
                ref int bucket = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(buckets), (nint)bucketIndex);
                next = bucket - 1;
                bucket = count + 1;
            }

            GetCount(dictionary) = count + 1;
            GetVersion(dictionary) = snapshotVersion + 1;
            ref RawEntry entry = ref entries[count];
            entry.hashCode = hashCode;
            entry.next = next;
            if (!RuntimeHelpers.IsReferenceOrContainsReferences<TValue>())
            {
                entry.value = value;
                entry.key = key;
            }
            else
            {
                entry.key = key;
                entry.value = value;
            }

            return;
        }

        InsertWithKnownHashSlow(dictionary, key, hashCode) = value;
    }

    // Growth is a separate call so that reusing a freed slot needs no stack frame.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ref TValue InsertWithKnownHashSlow(
        Dictionary<TKey, TValue> dictionary,
        TKey key,
        uint hashCode)
    {
        int freeCount = GetFreeCount(dictionary);
        if (freeCount == 0)
        {
            return ref ResizeAndInsert(dictionary, key, hashCode);
        }

        int index = GetFreeList(dictionary);
        ref RawEntry entry = ref GetEntries(dictionary)![index];
        GetFreeList(dictionary) = DictionaryAccess.StartOfFreeList - entry.next;
        GetFreeCount(dictionary) = freeCount - 1;

        int[] buckets = GetBuckets(dictionary)!;
        uint bucketIndex = GetBucketIndex(dictionary, buckets, hashCode);
        ref int bucket = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(buckets), (nint)bucketIndex);
        entry.hashCode = hashCode;
        entry.next = bucket - 1;
        entry.value = default!;
        bucket = index + 1;
        GetVersion(dictionary)++;
        entry.key = key;

        return ref entry.value;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ref TValue ResizeAndInsert(
        Dictionary<TKey, TValue> dictionary,
        TKey key,
        uint hashCode)
    {
        Resize(dictionary);
        return ref InsertWithKnownHash(dictionary, key, hashCode, GetVersion(dictionary), DictionaryAccess.UnknownIndex);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ref TValue AddStaleOrUninitialized(
        Dictionary<TKey, TValue> dictionary,
        TKey key,
        bool overwriteIfStale)
    {
        ref var slot = ref CollectionsMarshal.GetValueRefOrAddDefault(dictionary, key, out var existed);
        if (existed && !overwriteIfStale)
        {
            throw new ArgumentException($"An item with the same key has already been added. Key: {key}");
        }

        return ref slot!;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ref TValue AddAlternateStaleOrUninitialized<TAlternateKey>(
        Dictionary<TKey, TValue> dictionary,
        TAlternateKey key,
        bool overwriteIfStale)
        where TAlternateKey : notnull, allows ref struct
    {
        ref var slot = ref CollectionsMarshal.GetValueRefOrAddDefault(dictionary.GetAlternateLookup<TAlternateKey>(), key, out var existed);
        if (existed && !overwriteIfStale)
        {
            throw new ArgumentException($"An item with the same key has already been added. Key: {DictionaryThrowHelper.FormatAlternateKey(dictionary, key)}");
        }

        return ref slot!;
    }
}
