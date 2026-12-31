// GameSaveData.cs
// Location: Assets/Scripts/Core/GameSaveData.cs
//
// UPDATED (Nov 2026): save version 2 adds localSightings / remoteSightings
// for the sighting tiers. Version 1 saves still load: JsonUtility leaves
// missing fields at their default (empty list), so old saves just have no
// Local/Remote sightings yet.
//
// UPDATED (28 Nov 2026): save version 3 adds the time of day (day number,
// period, seconds in). Older saves have hasTimeOfDay = false, so they simply
// start at Day 1 Morning. Changes are marked "NEW (v3)".
//
// UPDATED (5 Dec 2026): save version 4 adds collectibles (item counts) and
// collectible sources (which shop/pickup/car was used on which day).
// Older saves load with both lists empty. Changes are marked "NEW (v4)".
//
// UPDATED (23 Dec 2026): save version 5 adds conversationUses (how many
// times each conversation was had, and on which day). Older saves load with
// the list empty, so every conversation is available. Marked "NEW (v5)".

using System;
using System.Collections.Generic;
using UnityEngine;
using RelaxingDrive.Data; // CollectibleCountEntry, SourceUseEntry (v4), ConversationUseEntry (v5)

namespace RelaxingDrive.Core
{
    /// <summary>
    /// Serializable data structure for saving and loading game state.
    /// Contains all data that needs to persist between game sessions.
    ///
    /// NOTE: Unity's JsonUtility doesn't support Dictionary serialization,
    /// so we use parallel lists (zoneIDs and visitCounts) instead.
    /// </summary>
    [System.Serializable]
    public class GameSaveData
    {
        #region Visit System Data

        /// <summary>
        /// List of zone IDs that have been visited.
        /// Parallel to visitCounts list.
        /// </summary>
        public List<string> zoneIDs = new List<string>();

        /// <summary>
        /// List of visit counts for each zone.
        /// Parallel to zoneIDs list (same index = same zone).
        /// </summary>
        public List<int> visitCounts = new List<int>();

        #endregion

        #region Animal Discovery Data

        /// <summary>
        /// List of animal names that have been discovered (= the First tier).
        /// Example: ["Kangaroo", "Emu", "Echidna"]
        /// </summary>
        public List<string> discoveredAnimals = new List<string>();

        // ===== NEW (v2) — sighting tiers ===========================================
        /// <summary>
        /// Species seen in the start area (Local) after the First tier was complete.
        /// </summary>
        public List<string> localSightings = new List<string>();

        /// <summary>
        /// Species seen in the wider world (Remote) after the First tier was complete.
        /// </summary>
        public List<string> remoteSightings = new List<string>();
        // ===== END NEW ===============================================================

        #endregion

        #region Building Activation Data

        /// <summary>
        /// List of unique IDs for buildings that have been activated.
        /// Example: ["building_house1", "building_house2"]
        /// </summary>
        public List<string> activatedBuildingIDs = new List<string>();

        #endregion

        #region Time of Day (NEW (v3))

        /// <summary>
        /// False in v1/v2 saves (JsonUtility leaves missing fields at default),
        /// which tells the loader there is no time to restore.
        /// </summary>
        public bool hasTimeOfDay;

        /// <summary>Day number, period index and seconds into that period.</summary>
        public TimeOfDayState timeOfDay;

        #endregion

        #region Collectibles (NEW (v4))

        /// <summary>
        /// How many of each collectible the player has.
        /// Each row looks like {"id":"food_sausage_roll","count":3} in the JSON.
        /// </summary>
        public List<CollectibleCountEntry> collectibles = new List<CollectibleCountEntry>();

        /// <summary>
        /// Which source (shop, pickup spot, parked car) was last used, and on which day.
        /// This is what stops a shop giving twice in one day after a quit and reload.
        /// </summary>
        public List<SourceUseEntry> collectibleSources = new List<SourceUseEntry>();

        #endregion

        #region Conversations (NEW (v5))

        /// <summary>
        /// How many times each conversation was had, and the day it was last had.
        /// Each row looks like {"id":"Store_SausageRoll","timesUsed":1,"lastDayUsed":2}.
        /// Cooldowns are not saved - a reload clears them.
        /// </summary>
        public List<ConversationUseEntry> conversationUses = new List<ConversationUseEntry>();

        #endregion

        #region Metadata

        /// <summary>
        /// Timestamp when this save was created.
        /// Useful for displaying "Last played: X hours ago"
        /// </summary>
        public string saveTimestamp;

        /// <summary>
        /// Save file version for future compatibility.
        /// v1 = original. v2 = added localSightings / remoteSightings.
        /// v3 = added hasTimeOfDay / timeOfDay.
        /// v4 = added collectibles / collectibleSources.
        /// v5 = added conversationUses.
        /// </summary>
        public int saveVersion = 5; // CHANGED (was 4)

        #endregion

        #region Helper Methods

        /// <summary>
        /// Constructor - initializes with current timestamp
        /// </summary>
        public GameSaveData()
        {
            saveTimestamp = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        }

        /// <summary>
        /// Adds a visit count entry (or updates if zone already exists)
        /// </summary>
        public void AddOrUpdateVisitCount(string zoneID, int count)
        {
            int index = zoneIDs.IndexOf(zoneID);

            if (index >= 0)
            {
                // Zone exists, update count
                visitCounts[index] = count;
            }
            else
            {
                // New zone, add to both lists
                zoneIDs.Add(zoneID);
                visitCounts.Add(count);
            }
        }

        /// <summary>
        /// Gets visit count for a specific zone (returns 0 if not found)
        /// </summary>
        public int GetVisitCount(string zoneID)
        {
            int index = zoneIDs.IndexOf(zoneID);
            return index >= 0 ? visitCounts[index] : 0;
        }

        /// <summary>
        /// Converts the parallel lists back to a Dictionary for easy use.
        /// Called by VisitManager when loading data.
        /// </summary>
        public Dictionary<string, int> GetVisitDictionary()
        {
            Dictionary<string, int> visitDict = new Dictionary<string, int>();

            for (int i = 0; i < zoneIDs.Count; i++)
            {
                if (i < visitCounts.Count) // Safety check
                {
                    visitDict[zoneIDs[i]] = visitCounts[i];
                }
            }

            return visitDict;
        }

        /// <summary>
        /// Populates the parallel lists from a Dictionary.
        /// Called by GameSaveManager when saving.
        /// </summary>
        public void SetVisitDictionary(Dictionary<string, int> visitDict)
        {
            zoneIDs.Clear();
            visitCounts.Clear();

            foreach (var kvp in visitDict)
            {
                zoneIDs.Add(kvp.Key);
                visitCounts.Add(kvp.Value);
            }
        }

        /// <summary>
        /// Checks if an animal has been discovered
        /// </summary>
        public bool IsAnimalDiscovered(string animalName)
        {
            return discoveredAnimals.Contains(animalName);
        }

        /// <summary>
        /// Adds a discovered animal (if not already in list)
        /// </summary>
        public void AddDiscoveredAnimal(string animalName)
        {
            if (!discoveredAnimals.Contains(animalName))
            {
                discoveredAnimals.Add(animalName);
            }
        }

        /// <summary>
        /// Checks if a building has been activated
        /// </summary>
        public bool IsBuildingActivated(string buildingID)
        {
            return activatedBuildingIDs.Contains(buildingID);
        }

        /// <summary>
        /// Adds an activated building ID (if not already in list)
        /// </summary>
        public void AddActivatedBuilding(string buildingID)
        {
            if (!activatedBuildingIDs.Contains(buildingID))
            {
                activatedBuildingIDs.Add(buildingID);
            }
        }

        /// <summary>
        /// Returns a summary string for debugging
        /// </summary>
        public override string ToString()
        {
            return $"GameSaveData [Version {saveVersion}]\n" +
                   $"- Saved: {saveTimestamp}\n" +
                   $"- Zones Visited: {zoneIDs.Count}\n" +
                   $"- Animals Discovered: {discoveredAnimals.Count}\n" +
                   $"- Local Sightings: {localSightings.Count}\n" +
                   $"- Remote Sightings: {remoteSightings.Count}\n" +
                   $"- Time of Day: {(hasTimeOfDay ? timeOfDay.ToString() : "none")}\n" +
                   $"- Collectibles: {collectibles.Count} items, {collectibleSources.Count} used sources\n" +
                   $"- Conversations Used: {conversationUses.Count}\n" + // NEW (v5)
                   $"- Buildings Activated: {activatedBuildingIDs.Count}";
        }

        #endregion
    }
}