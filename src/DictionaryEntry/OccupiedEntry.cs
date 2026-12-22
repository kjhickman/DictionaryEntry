using System.Runtime.CompilerServices;

namespace DictionaryEntry;

/// <summary>
/// Represents an entry that exists in the dictionary.
/// Provides members for inspecting and manipulating an existing dictionary entry.
/// </summary>
/// <typeparam name="TKey">The type of the key in the dictionary.</typeparam>
/// <typeparam name="TValue">The type of the value in the dictionary.</typeparam>
public readonly struct OccupiedEntry<TKey, TValue> where TKey : notnull
{
    internal readonly Dictionary<TKey, TValue> _dictionary;
    private readonly TKey _key;
    private readonly TValue _value;
    private readonly int _entryIndex;
    private readonly int _prevOrBucket;
    private readonly ulong _stamp;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal OccupiedEntry(
        Dictionary<TKey, TValue> dictionary,
        TKey key,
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
    internal OccupiedEntry(
        Dictionary<TKey, TValue> dictionary,
        TKey key,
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
    /// Gets the lookup key associated with this entry.
    /// </summary>
    /// <remarks>
    /// Returns the key passed to <see cref="DictionaryExtensions.Entry{TKey, TValue}(Dictionary{TKey, TValue}, TKey)"/>,
    /// which may differ in representation from the key stored in the dictionary when using a custom <see cref="IEqualityComparer{T}"/>.
    /// </remarks>
    public TKey Key => _key;

    /// <summary>
    /// Gets the value associated with this entry at the time the entry was obtained.
    /// </summary>
    /// <remarks>
    /// This is a snapshot: it is not updated by <see cref="Insert"/> or by later changes to the dictionary.
    /// </remarks>
    public TValue Value => _value;

    /// <summary>
    /// Deconstructs this entry into its key and value.
    /// </summary>
    /// <param name="key">The key associated with this entry.</param>
    /// <param name="value">The value associated with this entry.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Deconstruct(out TKey key, out TValue value)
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
    private static TValue InsertFallback(Dictionary<TKey, TValue> dictionary, TKey key, TValue newValue)
    {
        dictionary[key] = newValue;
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
    public TValue Remove()
    {
        DictionaryThrowHelper.ThrowIfDefault(_dictionary);

        if (DictionaryAccess<TKey, TValue>.GetOccupiedStamp(_dictionary) == _stamp &&
            (uint)_entryIndex < (uint)DictionaryAccess<TKey, TValue>.GetCount(_dictionary))
        {
            return DictionaryAccess<TKey, TValue>.RemoveOccupied(_dictionary, _entryIndex, _prevOrBucket, out _);
        }

        return RemoveFallback(_dictionary, _key);
    }

    /// <summary>
    /// Removes this entry from the dictionary and returns its lookup key and the removed value.
    /// </summary>
    /// <returns>
    /// A tuple containing <see cref="Key"/> (the lookup key passed to <c>Entry(key)</c>) and the value that was actually
    /// removed from the dictionary, which reflects any changes made since the entry was obtained and may therefore
    /// differ from <see cref="Value"/>.
    /// </returns>
    /// <exception cref="InvalidOperationException">Thrown if this is a <c>default</c> entry.</exception>
    /// <exception cref="KeyNotFoundException">Thrown if the key is no longer present in the dictionary.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public (TKey Key, TValue Value) RemoveEntry() => (_key, Remove());

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static TValue RemoveFallback(Dictionary<TKey, TValue> dictionary, TKey key)
    {
        if (!dictionary.Remove(key, out var value))
        {
            DictionaryThrowHelper.ThrowVacantOrDefault(dictionary, key);
        }

        return value;
    }
}
