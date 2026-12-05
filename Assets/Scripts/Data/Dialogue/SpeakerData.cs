// SpeakerData.cs
// Location: Assets/Scripts/Data/Dialogue/SpeakerData.cs
//
// Who is talking. One asset per character (the Player, the Shopkeeper, Murray...).
// A line of dialogue points at a SpeakerData instead of typing the name each time,
// so renaming a character is one edit, and later we can add a portrait or voice
// here without touching any dialogue.
//
// Create via: Right-click → Create → Relaxing Drive → Dialogue → Speaker

using UnityEngine;

namespace RelaxingDrive.Data
{
    [CreateAssetMenu(fileName = "NewSpeaker", menuName = "Relaxing Drive/Dialogue/Speaker")]
    public class SpeakerData : ScriptableObject
    {
        [Tooltip("Name shown above the line, e.g. \"You\" or \"Shopkeeper\".")]
        [SerializeField] private string displayName = "Shopkeeper";

        [Tooltip("Tick for the player's own speaker asset. The dialogue box styles player lines differently.")]
        [SerializeField] private bool isPlayer;

        public string DisplayName => displayName;
        public bool IsPlayer => isPlayer;
    }
}