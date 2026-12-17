using System;
using System.Collections.Generic;

namespace FE.Core.Config
{
    /// <summary>
    /// Immutable indexed container providing List and Map views over an exported config sheet.
    /// </summary>
    public sealed class ConfigTable<T>
    {
        public static readonly ConfigTable<T> Empty =
            new ConfigTable<T>(Array.Empty<T>(), new Dictionary<int, T>());

        public IReadOnlyList<T> List { get; }

        public IReadOnlyDictionary<int, T> Map { get; }

        public int Count => List.Count;

        public ConfigTable(IReadOnlyList<T> list, IReadOnlyDictionary<int, T> map)
        {
            List = list ?? Array.Empty<T>();
            Map = map ?? new Dictionary<int, T>();
        }

        public T Get(int id)
        {
            if (Map.TryGetValue(id, out T value))
            {
                return value;
            }

            throw new KeyNotFoundException("Config row not found: " + typeof(T).Name + " id=" + id);
        }

        public bool TryGet(int id, out T value)
        {
            return Map.TryGetValue(id, out value);
        }
    }
}
