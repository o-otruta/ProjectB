using UnityEngine;

namespace ProjectB.Data
{
    [CreateAssetMenu(fileName = "MapCatalog", menuName = "ProjectB/Data/Map Catalog")]
    public sealed class MapCatalog : ScriptableObject
    {
        public const string ResourcePath = "Maps/MapCatalog";
        public MapData[] maps = new MapData[0];
    }
}
