using System.Collections.Generic;

namespace UIKit;

internal static class KeyValueExt
{
    internal static void Deconstruct<K, V>(
        this KeyValuePair<K, V> pair,
        out K key,
        out V value
    )
    {
        key = pair.Key;
        value = pair.Value;
    }
}
