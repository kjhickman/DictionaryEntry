using System.Runtime.CompilerServices;

namespace DictionaryEntry;

/// <summary>
/// Represents an entry looked up via an alternate key that exists in the dictionary.
/// Provides members for inspecting and manipulating an existing dictionary entry without allocating a <typeparamref name="TKey"/>.
/// </summary>
/// <typeparam name="TKey">The type of the key stored in the dictionary.</typeparam>
/// <typeparam name="TValue">The type of the value stored in the dictionary.</typeparam>
/// <typeparam name="TAlternateKey">The type of the alternate key used for lookup.</typeparam>
public readonly ref struct AlternateOccupiedEntry<TKey, TValue, TAlternateKey>
    where TKey : notnull
    where TAlternateKey : notnull, allows ref struct
{
    private readonly Dictionary<TKey, TValue> _dictionary;
    private readonly TAlternateKey _key;
    private readonly TValue _value;
    private readonly int _entryIndex;
    private readonly int _prevOrBucket;
    private readonly ulong _stamp;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal AlternateOccupiedEntry(
        Dictionary<TKey, TValue> dictionary,
        TAlternateKey key,
        TValue value,
        int entryIndex,
        int prevOrBucket)
    {
        _dictionary = dictionary;
        _key = key;
        _value = value;
        _entryIndex = entryIndex;
        _prevOrBucket = prevOrBucket;
        _stamp = DictionaryAccess<TKey, TValue>.GetOccupiedStamp(dictionary);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal AlternateOccupiedEntry(
        Dictionary<TKey, TValue> dictionary,
        TAlternateKey key,
        TValue value)
    {
        _dictionary = dictionary;
        _key = key;
        _value = value;
        _entryIndex = DictionaryAccess.UnknownIndex;
        _prevOrBucket = DictionaryAccess.UnknownIndex;
        _stamp = 0;
    }

    /// <summary>
    /// Gets the alternate key associated with this entry.
    /// </summary>
    public TAlternateKey Key => _key;

    /// <summary>
    /// Gets the value associated with this entry at the time the entry was obtained.
    /// </summary>
    /// <remarks>
    /// This is a snapshot: it is not updated by <see cref="Insert"/> or by later changes to the dictionary.
    /// </remarks>
    public TValue Value => _value;

    /// <summary>
    /// Deconstructs this entry into its alternate key and snapshot value.
    /// </summary>
    /// <param name="key">The alternate key associated with this entry.</param>
    /// <param name="value">The value associated with this entry.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Deconstruct(out TAlternateKey key, out TValue value)
    {
        key = _key;
        value = _value;
    }

    /// <summary>
    /// Updates the value of this entry in the dictionary.
    /// </summary>
    /// <param name="newValue">The new value to set.</param>
    /// <returns>The newly set value.</returns>
    /// <exception cref="InvalidOperationException">Thrown if this is a <c>default</c> entry.</exception>
    /// <remarks>
    /// <see cref="Value"/> is a snapshot and is not updated by this method.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TValue Insert(TValue newValue)
    {
        DictionaryThrowHelper.ThrowIfDefault(_dictionary);

        if (DictionaryAccess<TKey, TValue>.GetOccupiedStamp(_dictionary) == _stamp &&
            (uint)_entryIndex < (uint)DictionaryAccess<TKey, TValue>.GetCount(_dictionary))
        {
            DictionaryAccess<TKey, TValue>.WriteOccupiedValue(_dictionary, _entryIndex, newValue);
            return newValue;
        }

        return InsertFallback(_dictionary, _key, newValue);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static TValue InsertFallback(
        Dictionary<TKey, TValue> dictionary,
        TAlternateKey key,
        TValue newValue)
    {
        dictionary.GetAlternateLookup<TAlternateKey>()[key] = newValue;
        return newValue;
    }

    /// <summary>
    /// Removes this entry from the dictionary and returns the value that was removed.
    /// </summary>
    /// <returns>
    /// The value that was actually removed from the dictionary, which reflects any changes made since the entry
    /// was obtained (for example via <see cref="Insert"/>), and may therefore differ from <see cref="Value"/>.
    /// </returns>
    /// <exception cref="InvalidOperationException">Thrown if this is a <c>default</c> entry.</exception>
    /// <exception cref="KeyNotFoundException">Thrown if the key is no longer present in the dictionary.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public TValue Remove() => RemoveEntry().Value;

    /// <summary>
    /// Removes this entry from the dictionary and returns both the stored <typeparamref name="TKey"/> and the removed <typeparamref name="TValue"/>.
    /// </summary>
    /// <returns>
    /// A tuple containing the actual <typeparamref name="TKey"/> and <typeparamref name="TValue"/> removed from the dictionary,
    /// which reflects any changes made since the entry was obtained and may therefore differ from <see cref="Value"/>.
    /// </returns>
    /// <exception cref="InvalidOperationException">Thrown if this is a <c>default</c> entry.</exception>
    /// <exception cref="KeyNotFoundException">Thrown if the key is no longer present in the dictionary.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (TKey Key, TValue Value) RemoveEntry()
    {
        DictionaryThrowHelper.ThrowIfDefault(_dictionary);

        if (DictionaryAccess<TKey, TValue>.GetOccupiedStamp(_dictionary) == _stamp &&
            (uint)_entryIndex < (uint)DictionaryAccess<TKey, TValue>.GetCount(_dictionary))
        {
            var value = DictionaryAccess<TKey, TValue>.RemoveOccupied(_dictionary, _entryIndex, _prevOrBucket, out var actualKey);
            return (actualKey, value);
        }

        return RemoveEntryFallback(_dictionary, _key);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (TKey Key, TValue Value) RemoveEntryFallback(
        Dictionary<TKey, TValue> dictionary,
        TAlternateKey key)
    {
        if (!dictionary.GetAlternateLookup<TAlternateKey>().Remove(key, out var actualKey, out var value))
        {
            DictionaryThrowHelper.ThrowAlternateVacantOrDefault(dictionary, key);
        }

        return (actualKey, value);
    }
}
