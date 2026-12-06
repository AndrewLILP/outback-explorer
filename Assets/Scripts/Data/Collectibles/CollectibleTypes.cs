// CollectibleTypes.cs
// Location: Assets/Scripts/Data/Collectibles/CollectibleTypes.cs
//
// Small shared types for the Collectibles system (same idea as SightingTypes.cs):
//   - CollectibleCategory : what KIND of thing an item is (for the pause page grouping)
//   - CollectibleRefresh  : how often a SOURCE (shop, pickup spot, parked car) can give again
//   - CollectibleCountEntry / SourceUseEntry : save-file rows
//
// Why the save rows are structs instead of a Dictionary:
//   JsonUtility can't serialize Dictionary<,>. It CAN serialize a List of a
//   [Serializable] struct, so each row becomes {"id":"food_sausage_roll","count":3}.
//   That's tidier than two parallel lists (zoneIDs + visitCounts) because the
//   id and its value can never get out of step.

using System;

namespace RelaxingDrive.Data
{
    /// <summary>What kind of collectible this is. Used to group the Collection page.</summary>
    public enum CollectibleCategory
    {
        Food,       // sausage roll, lamington... (from shops)
        Keepsake,   // feathers, gum nuts, bottle caps (found in the world)
        Souvenir,   // one per town / road, e.g. an Albury fridge magnet
        Vehicle     // collectable cars
    }

    /// <summary>
    /// How often a SOURCE can give its item. This belongs to the source, not the item:
    /// the same sausage roll can come from a shop (daily) or a one-off picnic table.
    /// </summary>
    public enum CollectibleRefresh
    {
        OncePerDay, // shops and world pickups - available again when a new day dawns
        OnceEver    // e.g. a collectable car - claimed once per save file
    }

    /// <summary>Save row: how many of one collectible the player has.</summary>
    [Serializable]
    public struct CollectibleCountEntry
    {
        public string id;
        public int count;

        public CollectibleCountEntry(string id, int count)
        {
            this.id = id;
            this.count = count;
        }
    }

    /// <summary>Save row: which day a source (shop, pickup, car) was last used.</summary>
    [Serializable]
    public struct SourceUseEntry
    {
        public string sourceId;
        public int day;

        public SourceUseEntry(string sourceId, int day)
        {
            this.sourceId = sourceId;
            this.day = day;
        }
    }
}