using System.Runtime.CompilerServices;

namespace DictionaryEntry;

/// <summary>
/// Represents an entry that does not exist in the dictionary.
/// Provides members for inserting values into the dictionary at the associated key.
/// </summary>
/// <typeparam name="TKey">The type of the key in the dictionary.</typeparam>
/// <typeparam name="TValue">The type of the value in the dictionary.</typeparam>
public readonly struct VacantEntry<TKey, TValue> where TKey : notnull
{
    internal readonly Dictionary<TKey, TValue> _dictionary;
    private readonly TKey _key;
    // Packed so each field fills an 8-byte slot. With two 4-byte fields in one slot, the JIT copies this struct through
    // a temporary each time Match passes it by value, which can double the cost of the vacant path.
    private readonly ulong _hashAndVersion;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal VacantEntry(
        Dictionary<TKey, TValue> dictionary,
        TKey key,
        uint hashCode,
        int version)
    {
        _dictionary = dictionary;
        _key = key;
        _hashAndVersion = ((ulong)(uint)version << 32) | hashCode;
    }

    /// <summary>
    /// Gets the key associated with this entry.
    /// </summary>
    public TKey Key => _key;

    /// <summary>
    /// Inserts a value into the dictionary with the key associated with this entry.
    /// </summary>
    /// <param name="value">The value to insert.</param>
    /// <returns>The inserted value.</returns>
    /// <exception cref="InvalidOperationException">Thrown if this is a <c>default</c> entry.</exception>
    /// <remarks>
    /// This method assumes the key does not already exist in the dictionary.
    /// If the key exists, the existing value will be overwritten.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TValue Insert(TValue value)
    {
        DictionaryThrowHelper.ThrowIfDefault(_dictionary);

        ref TValue slot = ref DictionaryAccess<TKey, TValue>.AddVacant(
            _dictionary,
            _key,
            (uint)_hashAndVersion,
            (int)(_hashAndVersion >> 32),
            DictionaryAccess.UnknownIndex,
            overwriteIfStale: true);
        slot = value;
        return value;
    }

    /// <summary>
    /// Inserts a value into the dictionary and returns an occupied entry for the newly inserted entry.
    /// </summary>
    /// <param name="value">The value to insert.</param>
    /// <returns>An <see cref="OccupiedEntry{TKey, TValue}"/> representing the newly inserted entry.</returns>
    /// <exception cref="InvalidOperationException">Thrown if this is a <c>default</c> entry.</exception>
    /// <remarks>
    /// This method provides a fluent interface for chaining operations on the newly inserted entry.
    /// If the key exists, the existing value will be overwritten.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public OccupiedEntry<TKey, TValue> InsertEntry(TValue value)
    {
        Insert(value);
        return new OccupiedEntry<TKey, TValue>(_dictionary, _key, value);
    }
}
