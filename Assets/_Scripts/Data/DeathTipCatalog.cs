using System;
using UnityEngine;

namespace ProjectB.Data
{
    [CreateAssetMenu(fileName = "DeathTipCatalog", menuName = "ProjectB/Data/Death Tip Catalog")]
    public sealed class DeathTipCatalog : ScriptableObject
    {
        public const string ResourcePath = "DeathTipCatalog";

        [Serializable]
        public struct Source
        {
            public string id;
            public string nameKey;
            public string category;
        }

        [Serializable]
        public struct Category
        {
            public string id;
            public string tipKey;
        }

        [SerializeField] private string unknownNameKey;
        [SerializeField] private Source[] sources;
        [SerializeField] private Category[] categories;

        public (string nameKey, string tipKey) Resolve(string sourceId)
        {
            if (string.IsNullOrEmpty(sourceId)) return (unknownNameKey, null);
            foreach (Source source in sources ?? Array.Empty<Source>())
            {
                if (!string.Equals(source.id, sourceId, StringComparison.Ordinal)) continue;
                foreach (Category category in categories ?? Array.Empty<Category>())
                {
                    if (category.id == source.category) return (source.nameKey, category.tipKey);
                }
                return (source.nameKey, null);
            }
            return (unknownNameKey, null);
        }
    }
}
