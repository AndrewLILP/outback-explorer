// SkiSound.cs
// Location: Assets/Scripts/World/Skiing/SkiSound.cs
//
// The soft "shhh" of skis on snow. Quiet when gliding straight, fuller and
// brighter in a carve, silent in the air, with a small "fwsh" on landing.
//
// THERE IS NO SOUND FILE - the sound is made in code when the scene starts:
//   1. White noise: random numbers. Every pitch at once, like TV static. Harsh.
//   2. Low-pass filter: smooths the numbers, which removes the hiss at the top.
//   3. High-pass filter: removes the rumble at the bottom. What's left is "shhh".
//   4. The end is blended into the start, so the loop has no click.
// To use a recording later, drop it into 'Own Clip' and steps 1-4 are skipped.
//
// UPDATED (1 Jan 2027, speed control): changes marked "NEW (speed)".
//   - Braking scrapes like a carve.
//
// SETUP: add to the Skis object (next to SkiRunMover). An AudioSource and a
// low-pass filter are added with it; leave their settings alone, this script
// controls them. Drag MainMixer's SFX group into 'Output', so the player's
// volume settings work.

using UnityEngine;
using UnityEngine.Audio;

namespace RelaxingDrive.World
{
    [RequireComponent(typeof(SkiRunMover), typeof(AudioSource), typeof(AudioLowPassFilter))]
    public class SkiSound : MonoBehaviour
    {
        [Header("Sound")]
        [Tooltip("The SFX group from MainMixer, so the volume sliders work.")]
        [SerializeField] private AudioMixerGroup output;
        [Tooltip("Optional: a looping recording to use instead of the generated sound.")]
        [SerializeField] private AudioClip ownClip;

        [Header("Volume")]
        [Tooltip("Gliding straight at full speed.")]
        [SerializeField, Range(0f, 1f)] private float glideVolume = 0.12f;
        [Tooltip("In a full carve at full speed.")]
        [SerializeField, Range(0f, 1f)] private float carveVolume = 0.4f;
        [Tooltip("Extra volume for a moment after landing a jump.")]
        [SerializeField, Range(0f, 1f)] private float landingVolume = 0.3f;

        [Header("Tone (Hz)")]
        [Tooltip("Lower = softer and more muffled.")]
        [SerializeField, Range(500f, 8000f)] private float glideTone = 1800f;
        [Tooltip("Higher = brighter, scratchier carves.")]
        [SerializeField, Range(500f, 8000f)] private float carveTone = 4500f;

        private const int SampleRate = 44100;
        private const float LoopSeconds = 3f; // long enough not to hear it repeat

        private SkiRunMover skis;
        private AudioSource source;
        private AudioLowPassFilter toneFilter;
        private float landing; // 1 just after landing, fades to 0
        private bool wasGrounded = true;

        private void Awake()
        {
            skis = GetComponent<SkiRunMover>();
            source = GetComponent<AudioSource>();
            toneFilter = GetComponent<AudioLowPassFilter>();

            if (output == null)
                Debug.LogWarning("[SkiSound] 'output' slot is empty - the ski sound will ignore the volume settings. " +
                                 "Drag in MainMixer's SFX group.", this);

            source.clip = ownClip != null ? ownClip : CreateSnowClip();
            source.outputAudioMixerGroup = output;
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f; // 2D: it's always right under the player
            source.volume = 0f;
            source.Stop(); // in case 'Play On Awake' is ticked on the AudioSource
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            bool onSnow = skis.IsMoving && skis.IsGrounded;
            if (onSnow && !wasGrounded) landing = 1f;
            wasGrounded = skis.IsGrounded;
            landing = Mathf.MoveTowards(landing, 0f, dt / 0.35f);

            float carve = skis.Edging; // NEW (speed): carving OR braking
            float target = onSnow
                ? Mathf.Lerp(glideVolume, carveVolume, carve) * skis.Speed01 + landingVolume * landing
                : 0f;

            // Fade in gently, but cut out fast when the skis leave the snow.
            float response = target > source.volume ? 10f : 25f;
            source.volume = Mathf.Lerp(source.volume, target, 1f - Mathf.Exp(-response * dt));
            toneFilter.cutoffFrequency = Mathf.Lerp(glideTone, carveTone, carve);

            // Only play while there's something to hear.
            if (target > 0f && !source.isPlaying) source.Play();
            else if (target <= 0f && source.isPlaying && source.volume < 0.001f) source.Stop();
        }

        private void OnDisable()
        {
            if (source != null) source.Stop();
        }

        private static AudioClip CreateSnowClip()
        {
            float[] samples = CreateSnowSamples((int)(SampleRate * LoopSeconds), SampleRate);
            AudioClip clip = AudioClip.Create("Generated ski shhh", samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        /// <summary>Filtered noise that loops without a click. Values are -1 to 1, like any sound file.</summary>
        private static float[] CreateSnowSamples(int length, int sampleRate)
        {
            int blend = sampleRate / 4; // overlap a quarter of a second
            var raw = new float[length + blend];
            var random = new System.Random(7); // fixed seed = the same sound every time

            // One-pole filters: each output moves only part of the way to the new value.
            // Small steps = slow changes only = low pitches only.
            float highCut = FilterStep(5000f, sampleRate);
            float lowCut = FilterStep(500f, sampleRate);
            float smoothA = 0f, smoothB = 0f, rumble = 0f;

            for (int i = 0; i < raw.Length; i++)
            {
                float white = (float)(random.NextDouble() * 2.0 - 1.0);
                smoothA += (white - smoothA) * highCut;
                smoothB += (smoothA - smoothB) * highCut;  // twice = a softer top end
                rumble += (smoothB - rumble) * lowCut;     // keep only the lows...
                raw[i] = smoothB - rumble;                 // ...and take them away
            }

            // Blend the extra tail into the start. The square roots keep the loudness
            // even: two unrelated noises add up by power (a² + b²), not by height.
            var loop = new float[length];
            float peak = 0.0001f;
            for (int i = 0; i < length; i++)
            {
                float t = i < blend ? i / (float)blend : 1f;
                float tail = i < blend ? raw[length + i] * Mathf.Sqrt(1f - t) : 0f;
                loop[i] = raw[i] * Mathf.Sqrt(t) + tail;
                peak = Mathf.Max(peak, Mathf.Abs(loop[i]));
            }

            for (int i = 0; i < length; i++) loop[i] *= 0.9f / peak; // use the full range
            return loop;
        }

        private static float FilterStep(float cutoffHz, int sampleRate) =>
            1f - Mathf.Exp(-2f * Mathf.PI * cutoffHz / sampleRate);
    }
}