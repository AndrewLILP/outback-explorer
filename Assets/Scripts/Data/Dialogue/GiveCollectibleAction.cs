// GiveCollectibleAction.cs
// Location: Assets/Scripts/Data/Dialogue/GiveCollectibleAction.cs
//
// A DialogueAction that gives the player a collectible when its line is shown.
// It replaces LogMessageAction on the shopkeeper's "here's your sausage roll" line.
//
// Each asset is ONE SOURCE (one shop handing over one item). The Source Id is what
// CollectibleManager remembers, so the shop gives once per day - even across a
// quit and reload, because the manager saves which day each source was used.
//
//   One shop, one item  -> one asset, e.g. Action_Give_SausageRoll_AlburyStore
//   Second shop         -> Ctrl+D the asset, change Source Id (e.g. "store_bathurst")
//   Same shop, 2nd item -> a second asset with its own Source Id
//                          (e.g. "store_albury_lamington"), on its own line
//
// Why does the action hold the source id instead of the NPC? DialogueManager calls
// Execute() with no arguments - it doesn't know who's talking, and that's on purpose
// (Strategy pattern: dialogue code never changes for new kinds of action). So the
// action has to carry everything it needs. One asset per shop keeps that simple.
//
// If the shop has already given today, nothing is added and CollectibleManager fires
// OnSourceAlreadyUsed - the toast (step 4) will show "Already picked one up today".
// The conversation itself still plays the same; branching dialogue can fix the
// wording later.
//
// Create via: Right-click > Create > Relaxing Drive > Dialogue > Actions > Give Collectible

using UnityEngine;
using RelaxingDrive.Core; // CollectibleManager

namespace RelaxingDrive.Data
{
    [CreateAssetMenu(fileName = "NewGiveCollectibleAction", menuName = "Relaxing Drive/Dialogue/Actions/Give Collectible")]
    public class GiveCollectibleAction : DialogueAction
    {
        [Tooltip("What the player receives.")]
        [SerializeField] private CollectibleData item;

        [Min(1)]
        [SerializeField] private int amount = 1;

        [Tooltip("Unique per shop + item, e.g. store_albury_sausage_roll. Saved, so don't change it " +
                 "after release. Falls back to this asset's name if empty.")]
        [SerializeField] private string sourceId;

        [Tooltip("Shops refresh each day. OnceEver suits a one-time gift from an NPC.")]
        [SerializeField] private CollectibleRefresh refresh = CollectibleRefresh.OncePerDay;

        /// <summary>The id CollectibleManager tracks - the field, or the asset name as a fallback.</summary>
        public string SourceId => string.IsNullOrWhiteSpace(sourceId) ? name : sourceId;

        public override void Execute()
        {
            if (item == null)
            {
                // Never fail silently: name the asset so a Console click finds it.
                Debug.LogWarning($"[GiveCollectibleAction] '{name}' has no Item assigned - nothing given.", this);
                return;
            }

            CollectibleManager manager = CollectibleManager.Instance;
            if (manager == null) return; // only null while the game is quitting

            bool given = manager.TryCollectFromSource(SourceId, refresh, item, amount);
            Debug.Log($"[GiveCollectibleAction] {SourceId}: {(given ? $"gave {amount} x {item.DisplayName}" : "already given - nothing added")}", this);
        }

        private void OnValidate()
        {
            if (item == null)
                Debug.LogWarning($"[GiveCollectibleAction] '{name}' has no Item assigned.", this);

            if (string.IsNullOrWhiteSpace(sourceId))
                Debug.LogWarning($"[GiveCollectibleAction] '{name}' has no Source Id - using the asset name. " +
                                 "Set one now: renaming the asset later would reset this shop for players.", this);
        }
    }
}