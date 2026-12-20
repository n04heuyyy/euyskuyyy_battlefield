// TerrainTypeDefinition.cs
// Letakkan di: Assets/Scripts/Map/TerrainTypeDefinition.cs (folder mana pun di luar "Editor")

using UnityEngine;

namespace Game.Map
{
    [CreateAssetMenu(fileName = "TerrainType_", menuName = "Map/Terrain Type Definition")]
    public class TerrainTypeDefinition : ScriptableObject
    {
        [Tooltip("ID unik, harus sama persis dengan id di file map JSON / custom property tile di Tiled. Contoh: \"grass\", \"water\", \"road\".")]
        public string id;

        public bool walkable = true;
        [Tooltip("Tile air: satu-satunya tempat jembatan (BuildingDefinition.isBridge) bisa dibangun.")]
        public bool isWater = false;

        [Tooltip("Biaya pergerakan untuk masuk ke sel dengan terrain ini.")]
        public float moveCost = 1f;

        public Sprite sprite;

        [Tooltip("Warna terrain ini di icon/preview peta otomatis. Alpha 0 (belum diisi) = perkiraan dari rata-rata sprite / nama id.")]
        public Color previewColor = new Color(0f, 0f, 0f, 0f);
    }
}