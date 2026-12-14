using System.Collections.Generic;
using UnityEngine;

namespace OpenSC3
{
    public enum Sfx { Select, Command, Shot, Melee, Death, Explosion, Ready, Error, Deposit, Alert, Drill }

    /// <summary>
    /// Placeholder sound effects synthesised at startup, so the game has audio feedback without any
    /// sound files. Swap in real clips later by replacing <see cref="Build"/>.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // reset by ResetStatics below
    public static class SoundFX
    {
        const int Rate = 44100;
        const int Voices = 12;

        static AudioClip[] clips;
        static AudioSource[] sources;
        static float[] lastPlayed;
        static int next;

        public static bool Muted { get; set; }
        public static float Volume { get; set; } = 0.7f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            clips = null;
            sources = null;
            lastPlayed = null;
            next = 0;
        }

        /// <summary>Play a UI sound (always heard).</summary>
        public static void Play(Sfx sfx, float volume = 1f) => PlayInternal(sfx, volume);

        /// <summary>Play a world sound: quieter the further it is from the centre of the screen, silent off screen.</summary>
        public static void PlayAt(Sfx sfx, Vector3 position, float volume = 1f)
        {
            var cam = Camera.main;
            if (!cam) return;
            var vp = cam.WorldToViewportPoint(position);
            if (vp.z < 0f) return;
            float off = Mathf.Max(Mathf.Abs(vp.x - 0.5f), Mathf.Abs(vp.y - 0.5f));
            if (off > 0.75f) return;
            PlayInternal(sfx, volume * Mathf.Lerp(1f, 0.25f, Mathf.InverseLerp(0.3f, 0.75f, off)));
        }

        static void PlayInternal(Sfx sfx, float volume)
        {
            if (Muted || !Application.isPlaying) return;
            Ensure();
            int i = (int)sfx;
            // Many units firing at once would otherwise stack into noise.
            if (Time.unscaledTime - lastPlayed[i] < 0.05f) return;
            lastPlayed[i] = Time.unscaledTime;
            var src = sources[next];
            next = (next + 1) % sources.Length;
            src.pitch = Random.Range(0.94f, 1.06f);
            src.PlayOneShot(clips[i], Volume * volume);
        }

        static void Ensure()
        {
            if (sources != null && sources[0]) return;
            var go = new GameObject("SoundFX");
            Object.DontDestroyOnLoad(go);
            sources = new AudioSource[Voices];
            for (int i = 0; i < Voices; i++)
            {
                sources[i] = go.AddComponent<AudioSource>();
                sources[i].playOnAwake = false;
                sources[i].spatialBlend = 0f;
            }
            if (clips == null) Build();
            lastPlayed = new float[clips.Length];
        }

        static void Build()
        {
            var rng = new System.Random(7);
            float Noise() => (float)rng.NextDouble() * 2f - 1f;
            clips = new AudioClip[System.Enum.GetValues(typeof(Sfx)).Length];

            clips[(int)Sfx.Select] = Make("select", 0.06f, (t, d) => Sine(1050f, t) * Env(t, d, 0.004f) * 0.35f);
            clips[(int)Sfx.Command] = Make("command", 0.11f, (t, d) => Sine(t < 0.05f ? 700f : 1000f, t) * Env(t, d, 0.004f) * 0.3f);
            float lp = 0f;
            clips[(int)Sfx.Shot] = Make("shot", 0.14f, (t, d) =>
            {
                lp += (Noise() - lp) * 0.35f;
                return (lp * 0.9f + Sine(220f - t * 900f, t) * 0.4f) * Mathf.Exp(-t * 32f) * 0.55f;
            });
            float lp2 = 0f;
            clips[(int)Sfx.Melee] = Make("melee", 0.12f, (t, d) =>
            {
                lp2 += (Noise() - lp2) * 0.2f;
                return (Sine(140f - t * 300f, t) * 0.7f + lp2 * 0.6f) * Mathf.Exp(-t * 30f) * 0.6f;
            });
            float lp3 = 0f;
            clips[(int)Sfx.Death] = Make("death", 0.45f, (t, d) =>
            {
                lp3 += (Noise() - lp3) * 0.12f;
                return (Sine(260f * Mathf.Exp(-t * 4f), t) * 0.5f + lp3 * 0.7f) * Env(t, d, 0.005f) * 0.5f;
            });
            float lp4 = 0f;
            clips[(int)Sfx.Explosion] = Make("explosion", 1.3f, (t, d) =>
            {
                lp4 += (Noise() - lp4) * 0.06f;
                return (lp4 * 1.6f + Sine(55f, t) * 0.5f * Mathf.Exp(-t * 3f)) * Mathf.Exp(-t * 2.6f) * 0.8f;
            });
            clips[(int)Sfx.Ready] = Make("ready", 0.32f, (t, d) =>
                (Sine(t < 0.12f ? 660f : 990f, t) + Sine(t < 0.12f ? 1320f : 1980f, t) * 0.25f) * Env(t, d, 0.006f) * 0.28f);
            clips[(int)Sfx.Error] = Make("error", 0.18f, (t, d) => Mathf.Sign(Sine(150f, t)) * Env(t, d, 0.005f) * 0.16f);
            clips[(int)Sfx.Deposit] = Make("deposit", 0.09f, (t, d) => Sine(1600f + t * 3000f, t) * Env(t, d, 0.003f) * 0.12f);
            float lp5 = 0f;
            clips[(int)Sfx.Drill] = Make("drill", 0.4f, (t, d) =>
            {
                // A grinding whine: a buzzy saw tooth, rattled at 28 Hz, over gritty noise.
                lp5 += (Noise() - lp5) * 0.5f;
                float saw = Mathf.Repeat(t * 180f, 1f) * 2f - 1f;
                float rattle = 0.6f + 0.4f * Sine(28f, t);
                return (saw * 0.35f + lp5 * 0.5f + Sine(720f, t) * 0.12f) * rattle * Env(t, d, 0.02f) * 0.22f;
            });
            clips[(int)Sfx.Alert] = Make("alert", 0.6f, (t, d) =>
            {
                float pulse = (t % 0.2f) < 0.13f ? 1f : 0f;
                return (Sine(520f, t) + Sine(780f, t) * 0.5f) * pulse * Env(t, d, 0.01f) * 0.22f;
            });
        }

        static float Sine(float freq, float t) => Mathf.Sin(2f * Mathf.PI * freq * t);

        // Short attack, then a decay to zero at the end.
        static float Env(float t, float duration, float attack) =>
            Mathf.Clamp01(t / attack) * Mathf.Clamp01(1f - t / duration);

        static AudioClip Make(string name, float duration, System.Func<float, float, float> sample)
        {
            int n = Mathf.CeilToInt(duration * Rate);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(sample(i / (float)Rate, duration), -1f, 1f);
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
