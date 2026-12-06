// CollectibleData.cs
// Location: Assets/Scripts/Data/Collectibles/CollectibleData.cs
//
// One asset per collectible item: the sausage roll, a feather, an Albury magnet,
// the collectable car. It only DESCRIBES the item - it holds no counts.
// Counts live in CollectibleManager, so the asset never changes at runtime
// (ScriptableObjects edited in Play mode stay edited in the Editor - a classic trap).
//
// The Id is the save-file key. Pick it once (e.g. "food_sausage_roll") and
// never change it after players have save files, or their counts are orphaned.
// Display name, icon and description can change freely.
//
// Create via: Right-click > Create > Relaxing Drive > Collectibles > Collectible
// Then drag it into the CollectibleCatalog asset so the Collection page lists it.

using UnityEngine;

namespace RelaxingDrive.Data
{
    [CreateAssetMenu(fileName = "NewCollectible", menuName = "Relaxing Drive/Collectibles/Collectible")]
    public class CollectibleData : ScriptableObject
    {
        [Tooltip("Save-file key, e.g. food_sausage_roll. Lowercase, no spaces. " +
                 "NEVER change it once players have saves. Right-click the component header > " +
                 "'Set Id From Asset Name' to fill it quickly.")]
        [SerializeField] private string id;

        [Tooltip("Shown to the player, e.g. \"Sausage roll\". Falls back to the asset name if empty.")]
        [SerializeField] private string displayName;

        [Tooltip("Square icon for the toast and the Collection page (optional for now).")]
        [SerializeField] private Sprite icon;

        [TextArea(2, 4)]
        [Tooltip("One or two friendly lines for the Collection page.")]
        [SerializeField] private string description;

        [SerializeField] private CollectibleCategory category = CollectibleCategory.Food;

        public string Id => id;
        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
        public Sprite Icon => icon;
        public string Description => description;
        public CollectibleCategory Category => category;

        /// <summary>An item without an Id can't be saved, so the manager refuses it.</summary>
        public bool IsValid => !string.IsNullOrWhiteSpace(id);

        private void OnValidate()
        {
            // We don't auto-fill the Id here: a new asset is first called
            // "NewCollectible", and an Id copied at that moment would be wrong
            // after you rename it. A warning (plus the menu helper below) is safer.
            if (!IsValid)
                Debug.LogWarning($"[CollectibleData] '{name}' has no Id - it can't be collected or saved.", this);
            else if (id.Contains(" "))
                Debug.LogWarning($"[CollectibleData] '{name}' Id \"{id}\" contains spaces - use underscores.", this);
        }

        // Right-click the component header in the Inspector to run this.
        [ContextMenu("Set Id From Asset Name")]
        private void SetIdFromAssetName()
        {
            id = name.Trim().ToLowerInvariant().Replace(' ', '_');
#if UNITY_EDITOR
            // Changes made from code aren't saved unless the asset is marked dirty.
            UnityEditor.EditorUtility.SetDirty(this);
#endif
            Debug.Log($"[CollectibleData] Id set to \"{id}\".", this);
        }
    }
}