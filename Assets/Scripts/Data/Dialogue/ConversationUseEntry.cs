// ConversationUseEntry.cs
// Location: Assets/Scripts/Data/Dialogue/ConversationUseEntry.cs
//
// One row in the save file: how many times a conversation has been had, and
// on which day it was last had.
//
// Why a small struct instead of a Dictionary? JsonUtility can't save
// dictionaries (same reason GameSaveData uses parallel lists for visits and
// CollectibleCountEntry for collectibles). A list of these becomes:
//   {"id":"Store_SausageRoll","timesUsed":1,"lastDayUsed":2}
//
// lastDayUsed is what makes "Refresh Daily" work after a quit and reload:
// if it's earlier than today, the conversation's count is treated as 0.
//
// Cooldowns are NOT saved (decided Dec 2026) - reloading clears them.

using System;

namespace RelaxingDrive.Data
{
    [Serializable]
    public struct ConversationUseEntry
    {
        public string id;
        public int timesUsed;
        public int lastDayUsed;

        public ConversationUseEntry(string id, int timesUsed, int lastDayUsed)
        {
            this.id = id;
            this.timesUsed = timesUsed;
            this.lastDayUsed = lastDayUsed;
        }
    }
}