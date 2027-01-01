// ParkedCarTestKey.cs
// Location: Assets/Scripts/World/ParkedCarTestKey.cs
//
// Dev-only shortcut: sets up "the car has been brought to the parking spot"
// instantly, so the conversation that follows can be tested on its own.
//
//   Hold ` + U
//     1. Puts the player on foot beside the parking spot.
//     2. Moves the spot's car onto the spot.
//     3. Marks the earlier conversations as completed (e.g. Rilla's clue).
//     4. Marks the conversation being tested as never used, so it can be repeated.
//     5. Prints a report: which conditions are met, and what the NPC will say next.
//
// Nothing is faked for the condition itself: the real car really is in the circle,
// and the real conditions are asked. If it works here, only the driving is untested.
//
// The changed use counts DO go into the save file at the next auto-save.
// Hold 1 = new game when you've finished testing.
//
// Removes itself from release builds (Debug.isDebugBuild is false there), and the
// key is built in code so the main .inputactions asset isn't touched - the same as
// DayCycleDebugKeys and CollectibleDebugKeys.
//
// Setup: add to the ParkingSpot GameObject and fill the slots.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using RelaxingDrive.Core;   // ConversationTracker, DialogueManager
using RelaxingDrive.Data;   // DialogueData, DialogueCondition, ConversationUseEntry
using RelaxingDrive.Player; // PlayerStateManager

namespace RelaxingDrive.World
{
    public class ParkedCarTestKey : MonoBehaviour
    {
        [Tooltip("The spot to test. Leave empty to use the one on this GameObject.")]
        [SerializeField] private ParkingSpot spot;

        [Tooltip("Who the player talks to afterwards, e.g. Rilla.")]
        [SerializeField] private TalkableNPC npc;

        [Tooltip("The conversation that should play, e.g. Rilla_ThanksForUte.")]
        [SerializeField] private DialogueData conversationToTest;

        [Tooltip("Conversations the player would already have had, e.g. the one with Rilla's balloon clue.")]
        [SerializeField] private List<DialogueData> alreadyCompleted = new List<DialogueData>();

        [Tooltip("Hold ` and press this key. Give each spot a different key.")]
        [SerializeField] private string testKey = "u";

        [Tooltip("How far to the right of the spot the player is placed (metres).")]
        [SerializeField, Min(1f)] private float playerOffset = 3f;

        private InputAction testAction;

        // Reused buffer for the ground check (no garbage).
        private readonly RaycastHit[] groundHits = new RaycastHit[16];

        private void Awake()
        {
            if (!Debug.isDebugBuild)
            {
                Destroy(this);
                return;
            }

            if (spot == null)
            {
                spot = GetComponent<ParkingSpot>();
                if (spot == null) spot = FindFirstObjectByType<ParkingSpot>();
                WarnEmptySlot("Spot", spot);
            }

            if (npc == null)
            {
                npc = GetComponent<TalkableNPC>();
                if (npc == null) npc = FindFirstObjectByType<TalkableNPC>();
                WarnEmptySlot("Npc", npc);
            }

            if (conversationToTest == null)
                Debug.LogWarning($"[ParkedCarTestKey] '{name}': 'Conversation To Test' slot is empty.", this);

            testAction = new InputAction("DevParkedCar", InputActionType.Button);
            testAction.AddCompositeBinding("OneModifier")
                .With("Modifier", "<Keyboard>/backquote")
                .With("Binding", $"<Keyboard>/{testKey.Trim().ToLowerInvariant()}");
        }

        private void OnEnable() => testAction?.Enable();
        private void OnDisable() => testAction?.Disable();
        private void OnDestroy() => testAction?.Dispose();

        private void Update()
        {
            if (testAction != null && testAction.WasPerformedThisFrame()) SetUpTest();
        }

        // Also on the component's right-click menu, in case the key is awkward.
        [ContextMenu("Set Up Parked Car Test")]
        private void SetUpTest()
        {
            if (!Application.isPlaying)
            {
                Debug.Log("[ParkedCarTestKey] Only works in Play mode.", this);
                return;
            }

            PlayerStateManager player = PlayerStateManager.Instance;
            if (spot == null || spot.Car == null || player == null)
            {
                Debug.LogWarning("[ParkedCarTestKey] Needs a ParkingSpot with a car, and a PlayerStateManager in the scene.", this);
                return;
            }

            bool talking = DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive;
            if (talking || !(player.IsDriving || player.IsOnFoot))
            {
                Debug.Log("[ParkedCarTestKey] Finish the conversation or ride first.", this);
                return;
            }

            // Player first: if they're driving this very car, getting out also freezes it,
            // which makes it safe to move.
            Transform place = spot.transform;
            Vector3 standAt = place.position + place.right * playerOffset;
            if (TryFindGround(standAt, out float standHeight)) standAt.y = standHeight;
            player.SwitchToOnFootAt(standAt, Quaternion.Euler(0f, place.eulerAngles.y, 0f));

            MoveCarToSpot(spot.Car);
            SetConversationCounts();
            PrintReport();
        }

        /// <summary>Moves the car, keeping its pivot as far above the ground as it is now.</summary>
        private void MoveCarToSpot(DrivableVehicle car)
        {
            Transform carTransform = car.transform;

            float clearance = 0f;
            if (TryFindGround(carTransform.position, out float oldGround))
                clearance = Mathf.Clamp(carTransform.position.y - oldGround, 0f, 2f);

            Vector3 target = spot.transform.position;
            if (TryFindGround(target, out float newGround)) target.y = newGround + clearance;
            Quaternion rotation = Quaternion.Euler(0f, spot.transform.eulerAngles.y, 0f);

            // Parked cars are frozen (kinematic). Freeze this one too if it's still settling.
            Rigidbody body = car.GetComponent<Rigidbody>();
            if (body != null)
            {
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                    body.isKinematic = true;
                }
                body.position = target;
                body.rotation = rotation;
            }
            carTransform.SetPositionAndRotation(target, rotation);
        }

        /// <summary>
        /// Height of the ground under a point. Cars and people are ignored, so a car
        /// already parked here isn't mistaken for the ground.
        /// </summary>
        private bool TryFindGround(Vector3 point, out float height)
        {
            height = 0f;
            float closest = float.MaxValue;
            int count = Physics.RaycastNonAlloc(point + Vector3.up * 2f, Vector3.down, groundHits, 10f,
                                                ~0, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider hit = groundHits[i].collider;
                if (hit is CharacterController || hit.GetComponentInParent<DrivableVehicle>() != null) continue;
                if (groundHits[i].distance >= closest) continue;

                closest = groundHits[i].distance;
                height = groundHits[i].point.y;
            }
            return closest < float.MaxValue;
        }

        /// <summary>
        /// Earlier conversations = completed today. The tested one = never used.
        /// Uses the tracker's save/load methods, so no test-only code is needed there.
        /// (Loading also clears all cooldowns.)
        /// </summary>
        private void SetConversationCounts()
        {
            ConversationTracker tracker = ConversationTracker.Instance;
            if (tracker == null) return;

            List<ConversationUseEntry> entries = tracker.GetUseEntries();

            foreach (DialogueData earlier in alreadyCompleted)
            {
                if (earlier == null || tracker.HasEverCompleted(earlier)) continue;
                entries.Add(new ConversationUseEntry(earlier.ConversationId, 1, tracker.CurrentDay));
            }

            if (conversationToTest != null)
                entries.RemoveAll(entry => entry.id == conversationToTest.ConversationId);

            tracker.LoadUseData(entries);
        }

        private void PrintReport()
        {
            var text = new System.Text.StringBuilder();
            DialogueData next = npc != null ? npc.Conversation : null;
            bool passed = conversationToTest != null && next == conversationToTest;

            text.AppendLine($"[ParkedCarTestKey] {(passed ? "READY" : "PROBLEM")} - " +
                            $"{(npc != null ? npc.name : "no NPC")} will say: {(next != null ? next.name : "nothing")}");
            text.AppendLine($"  {spot.Describe()}");

            if (conversationToTest != null)
            {
                text.AppendLine($"  {conversationToTest.name} ({conversationToTest.LineCount} lines) conditions:");
                foreach (DialogueCondition condition in conversationToTest.Conditions)
                    text.AppendLine(condition == null
                        ? "    [NOT MET] (empty condition slot)"
                        : $"    [{(condition.IsMet() ? "met" : "NOT MET")}] {condition.name}" +
                          $"{(condition.SetupProblem != null ? $" - {condition.SetupProblem}" : "")}");

                if (!passed && conversationToTest.LineCount > 0 && conversationToTest.AreConditionsMet())
                    text.AppendLine($"  Conditions are fine, so check that it's in the NPC's list, above '{(next != null ? next.name : "the others")}', " +
                                    $"and that its Conversation Id ('{conversationToTest.ConversationId}') isn't shared.");
            }

            if (passed) Debug.Log(text.ToString(), this);
            else Debug.LogWarning(text.ToString(), this);
        }

        private void WarnEmptySlot(string slot, Object found)
        {
            Debug.LogWarning(found != null
                ? $"[ParkedCarTestKey] '{name}': '{slot}' slot was empty - using '{found.name}'."
                : $"[ParkedCarTestKey] '{name}': '{slot}' slot is empty and none was found.", this);
        }
    }
}