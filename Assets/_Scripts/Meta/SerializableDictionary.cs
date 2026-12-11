using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectB.Meta
{
    /// <summary>
    /// Обертка для сериализации словаря в JSON средствами Unity (JsonUtility).
    /// </summary>
    [Serializable]
    public class SerializableDictionary<TKey, TValue> : IEnumerable<KeyValuePair<TKey, TValue>>, ISerializationCallbackReceiver
    {
        [SerializeField] private List<TKey> keys = new List<TKey>();
        [SerializeField] private List<TValue> values = new List<TValue>();

        private Dictionary<TKey, int> indexCache = new Dictionary<TKey, int>();

        public int Count => keys.Count;

        public void OnBeforeSerialize()
        {
            // Do nothing, lists are already synced during runtime operations
        }

        public void OnAfterDeserialize()
        {
            indexCache.Clear();
            int count = Mathf.Min(keys.Count, values.Count);
            if (keys.Count > count) keys.RemoveRange(count, keys.Count - count);
            if (values.Count > count) values.RemoveRange(count, values.Count - count);

            for (int i = 0; i < count; i++)
            {
                if (!indexCache.ContainsKey(keys[i]))
                {
                    indexCache.Add(keys[i], i);
                }
            }
        }

        public TValue this[TKey key]
        {
            get
            {
                if (indexCache.TryGetValue(key, out int index))
                {
                    return values[index];
                }
                throw new KeyNotFoundException($"Key '{key}' not found.");
            }
            set
            {
                if (indexCache.TryGetValue(key, out int index))
                {
                    values[index] = value;
                }
                else
                {
                    Add(key, value);
                }
            }
        }

        public void Add(TKey key, TValue value)
        {
            if (indexCache.ContainsKey(key))
            {
                throw new ArgumentException($"An element with the same key '{key}' already exists.");
            }
            keys.Add(key);
            values.Add(value);
            indexCache.Add(key, keys.Count - 1);
        }

        public bool ContainsKey(TKey key)
        {
            return indexCache.ContainsKey(key);
        }

        public bool TryGetValue(TKey key, out TValue value)
        {
            if (indexCache.TryGetValue(key, out int index))
            {
                value = values[index];
                return true;
            }
            value = default;
            return false;
        }

        public bool Remove(TKey key)
        {
            if (indexCache.TryGetValue(key, out int index))
            {
                keys.RemoveAt(index);
                values.RemoveAt(index);
                // Rebuild cache because indices have shifted
                OnAfterDeserialize();
                return true;
            }
            return false;
        }

        public void Clear()
        {
            keys.Clear();
            values.Clear();
            indexCache.Clear();
        }

        /// <summary>
        /// Struct enumerator: <c>foreach</c> over the dictionary allocates nothing (the old <c>yield</c> iterator
        /// allocated one object per loop, e.g. on every <c>SaveManager.HasAnyTalent</c> check).
        /// </summary>
        public Enumerator GetEnumerator() => new Enumerator(this);

        IEnumerator<KeyValuePair<TKey, TValue>> IEnumerable<KeyValuePair<TKey, TValue>>.GetEnumerator() => GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public struct Enumerator : IEnumerator<KeyValuePair<TKey, TValue>>
        {
            private readonly SerializableDictionary<TKey, TValue> owner;
            private int index;

            internal Enumerator(SerializableDictionary<TKey, TValue> owner)
            {
                this.owner = owner;
                index = -1;
            }

            public KeyValuePair<TKey, TValue> Current =>
                new KeyValuePair<TKey, TValue>(owner.keys[index], owner.values[index]);

            object IEnumerator.Current => Current;

            public bool MoveNext() => ++index < owner.keys.Count;

            public void Reset() => index = -1;

            public void Dispose() { }
        }
    }
}
