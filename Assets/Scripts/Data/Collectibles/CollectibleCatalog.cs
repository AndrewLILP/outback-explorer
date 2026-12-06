// CollectibleCatalog.cs
// Location: Assets/Scripts/Data/Collectibles/CollectibleCatalog.cs
//
// One asset listing EVERY collectible in the game, in display order. Same
// pattern as AnimalRoster:
//   - CollectibleManager loads it to turn saved ids back into CollectibleData
//     (icons, names) after a load.
//   - The pause-menu Collection page (step 5) will list items from it,
//     including ones not found yet ("???").
// Adding a new item = create the asset + drag it in here. No code changes.
//
// SETUP: Create via Right-click > Create > Relaxing Drive > Collectibles > Catalog,
// name it exactly "CollectibleCatalog" and save it in Assets/Resources/
// (the same folder as AnimalRoster). The manager has no Inspector slot because
// it creates itself, so Resources.Load is how it finds the catalog.

using System.Collections.Generic;
using UnityEngine;

namespace RelaxingDrive.Data
{
    [CreateAssetMenu(fileName = "CollectibleCatalog", menuName = "Relaxing Drive/Collectibles/Catalog")]
    public class CollectibleCatalog : ScriptableObject
    {
        /// <summary>Asset name inside any Resources folder.</summary>
        public const string ResourcePath = "CollectibleCatalog";

        [Tooltip("Every collectible in the game, in the order the Collection page shows them.")]
        [SerializeField] private List<CollectibleData> items = new List<CollectibleData>();

        /// <summary>Read-only view so nothing edits the list at runtime.</summary>
        public IReadOnlyList<CollectibleData> Items => items;

        public int Count => items.Count;

        /// <summary>Loads the catalog from Resources. Logs a warning if it's missing.</summary>
        public static CollectibleCatalog Load()
        {
            CollectibleCatalog catalog = Resources.Load<CollectibleCatalog>(ResourcePath);
            if (catalog == null)
            {
                Debug.LogWarning($"[CollectibleCatalog] No asset named '{ResourcePath}' in a Resources folder. " +
                                 "Collecting still works, but saved items can't show names/icons and the " +
                                 "Collection page will be empty. Create one via " +
                                 "Create > Relaxing Drive > Collectibles > Catalog.");
            }
            return catalog;
        }

        private void OnValidate()
        {
            // Catch problems in the Editor, long before a player's save is affected.
            var seenAssets = new HashSet<CollectibleData>();
            var seenIds = new HashSet<string>();

            foreach (CollectibleData item in items)
            {
                if (item == null)
                {
                    Debug.LogWarning("[CollectibleCatalog] Empty slot in the list.", this);
                    continue;
                }

                if (!seenAssets.Add(item))
                    Debug.LogWarning($"[CollectibleCatalog] '{item.name}' is listed twice.", this);
                else if (!item.IsValid)
                    Debug.LogWarning($"[CollectibleCatalog] '{item.name}' has no Id.", this);
                else if (!seenIds.Add(item.Id))
                    Debug.LogWarning($"[CollectibleCatalog] Two items share the Id \"{item.Id}\" - their counts would merge.", this);
            }
        }
    }
}