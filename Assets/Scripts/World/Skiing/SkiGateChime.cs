// SkiGateChime.cs
// Location: Assets/Scripts/World/Skiing/SkiGateChime.cs
//
// Plays a soft chime each time the skier passes between two flags. Every gate in
// a run plays the next note of a scale, so a full run makes a little tune.
// Missing a gate is never punished: no sound, no reset, no score.
//
// THE NOTES: a pentatonic scale (five notes, like the black keys on a piano).
// None of its notes clash, so any order and any timing sounds pleasant.
//
// THE SOUND is made in code: three sine waves added together, each fading out.
// The higher ones fade sooner, which is what makes a bell sound like a bell.
//
// SETUP: add to the Skis object (next to SkiRunMover). Drag MainMixer's SFX
// group into 'Output'. If it's empty, the group from SkiSound is used.

using UnityEngine;
using UnityEngine.Audio;

namespace RelaxingDrive.World
{
    [RequireComponent(typeof(SkiRunMover))]
    public class SkiGateChime : MonoBehaviour
    {
        [Tooltip("The SFX group from MainMixer, so the volume sliders work.")]
        [SerializeField] private AudioMixerGroup output;
        [SerializeField, Range(0f, 1f)] private float volume = 0.35f;
        [Tooltip("Lowest note, in Hz. 523 is the C above middle C.")]
        [SerializeField, Range(200f, 1200f)] private float lowestNote = 523.25f;

        // Steps above the lowest note, in semitones (piano keys, black and white).
        // Up the scale and back down, then it repeats.
        private static readonly int[] Tune = { 0, 2, 4, 7, 9, 12, 9, 7, 4, 2 };

        private const int SampleRate = 44100;
        private const float NoteSeconds = 1.8f;

        private SkiRunMover skis;
        private AudioSource source;
        private AudioClip[] notes; // one for each step of the tune
        private int nextNote;
        private bool wasMoving;
        private Vector3 lastPosition;

        private void Awake()
        {
            skis = GetComponent<SkiRunMover>();

            notes = new AudioClip[Tune.Length];
            for (int i = 0; i < Tune.Length; i++)
            {
                // The way back down reuses the clips from the way up.
                int earlier = System.Array.IndexOf(Tune, Tune[i]);
                notes[i] = earlier < i ? notes[earlier] : CreateNote(Tune[i]);
            }
        }

        // Start, not Awake: SkiSound sets its own AudioSource up in Awake.
        private void Start()
        {
            if (output == null)
            {
                AudioSource skiSource = GetComponent<AudioSource>();
                if (skiSource != null) output = skiSource.outputAudioMixerGroup;
                Debug.LogWarning(output != null
                    ? $"[SkiGateChime] 'output' slot was empty - using '{output.name}' from SkiSound."
                    : "[SkiGateChime] 'output' slot is empty - the chime will ignore the volume settings. Drag in MainMixer's SFX group.", this);
            }

            // On its own child object: the low-pass filter on the skis would muffle
            // every sound that shares their GameObject.
            var holder = new GameObject("Gate Chime (generated)");
            holder.transform.SetParent(transform, false);
            source = holder.AddComponent<AudioSource>();
            source.outputAudioMixerGroup = output;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
        }

        // LateUpdate: SkiRunMover has finished moving the skis by now.
        private void LateUpdate()
        {
            if (!skis.IsMoving)
            {
                wasMoving = false;
                return;
            }

            Vector3 position = transform.position;
            if (!wasMoving)
            {
                wasMoving = true;
                nextNote = 0; // new run, start the tune again
            }
            else
            {
                SkiGate gate = SkiGate.FindCrossed(lastPosition, position);
                if (gate != null) Chime(gate);
            }
            lastPosition = position;
        }

        private void Chime(SkiGate gate)
        {
            // PlayOneShot lets the last note keep ringing underneath the new one.
            source.PlayOneShot(notes[nextNote], volume);
            nextNote = (nextNote + 1) % notes.Length;
            gate.Wobble();
        }

        /// <summary>
        /// Going up one octave doubles the frequency, in 12 equal steps. So each
        /// semitone multiplies it by the 12th root of 2: frequency = lowest × 2^(steps/12)
        /// </summary>
        private AudioClip CreateNote(int semitones)
        {
            float frequency = lowestNote * Mathf.Pow(2f, semitones / 12f);
            float[] samples = CreateBell(frequency, (int)(SampleRate * NoteSeconds), SampleRate);

            AudioClip clip = AudioClip.Create($"Generated chime +{semitones}", samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static float[] CreateBell(float frequency, int length, int sampleRate)
        {
            var samples = new float[length];
            for (int i = 0; i < length; i++)
            {
                float time = i / (float)sampleRate;
                float turn = 2f * Mathf.PI * frequency * time;

                // e^(-k t) is a smooth fade-out. Bigger k = gone sooner.
                float sound = Mathf.Sin(turn) * Mathf.Exp(-3.5f * time)
                            + 0.3f * Mathf.Sin(turn * 2f) * Mathf.Exp(-6f * time)
                            + 0.12f * Mathf.Sin(turn * 3.01f) * Mathf.Exp(-11f * time); // slightly off = shimmer

                float attack = Mathf.Clamp01(time / 0.012f);                           // soft start, no click
                float ending = Mathf.Clamp01((length - 1 - i) / (sampleRate * 0.05f)); // reach exact silence
                samples[i] = sound * attack * ending * 0.7f;
            }
            return samples;
        }
    }
}