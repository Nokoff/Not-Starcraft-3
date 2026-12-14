using UnityEngine;

namespace OpenSC3
{
    /// <summary>
    /// Lightweight combat feedback: one shared world-space particle system for sparks, flashes and
    /// debris, plus short-lived tracer lines for ranged shots.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // reset by ResetStatics below
    public static class Effects
    {
        static ParticleSystem system, smokeSystem;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { system = null; smokeSystem = null; }

        static ParticleSystem System => system ? system : system = Create("FX Particles", 1.2f, false);
        /// <summary>Rising, growing puffs: smoke, dust, steam.</summary>
        static ParticleSystem SmokeSystem => smokeSystem ? smokeSystem : smokeSystem = Create("FX Smoke", -0.08f, true);

        static ParticleSystem Create(string name, float gravity, bool grow)
        {
            {
                var cfg = GameManager.Instance ? GameManager.Instance.Config : null;
                var go = new GameObject(name);
                var system = go.AddComponent<ParticleSystem>();
                system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

                var main = system.main;
                main.loop = false;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 3000;
                main.gravityModifier = gravity;
                var emission = system.emission;
                emission.enabled = false;
                var shape = system.shape;
                shape.enabled = false;

                var size = system.sizeOverLifetime;
                size.enabled = true;
                size.size = grow
                    ? new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.4f, 1f, 1.6f))
                    : new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
                var color = system.colorOverLifetime;
                color.enabled = true;
                var grad = new Gradient();
                grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
                color.color = grad;

                var renderer = go.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                if (cfg && cfg.particleMaterial) renderer.sharedMaterial = cfg.particleMaterial;
                system.Play();
                return system;
            }
        }

        /// <summary>Slow puffs that drift up and swell.</summary>
        public static void Smoke(Vector3 position, Color color, int count, float size, float lifetime)
        {
            var ps = SmokeSystem;
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                p.position = position + Random.insideUnitSphere * size * 0.3f;
                p.velocity = new Vector3(Random.Range(-0.3f, 0.3f), Random.Range(0.6f, 1.4f), Random.Range(-0.3f, 0.3f));
                p.startColor = color;
                p.startSize = size * Random.Range(0.7f, 1.2f);
                p.startLifetime = lifetime * Random.Range(0.7f, 1.1f);
                p.rotation = Random.Range(0f, 360f);
                ps.Emit(p, 1);
            }
        }

        /// <summary>Emit <paramref name="count"/> particles flying out from a point.</summary>
        public static void Burst(Vector3 position, Color color, int count, float speed, float size, float lifetime, float upBias = 0.6f)
        {
            var ps = System;
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                var dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) + upBias;
                p.position = position;
                p.velocity = dir.normalized * (speed * Random.Range(0.4f, 1f));
                p.startColor = color;
                p.startSize = size * Random.Range(0.6f, 1.2f);
                p.startLifetime = lifetime * Random.Range(0.6f, 1.1f);
                ps.Emit(p, 1);
            }
        }

        /// <summary>A single bright flash that does not move (muzzle flash, impact glow).</summary>
        public static void Flash(Vector3 position, Color color, float size, float lifetime = 0.08f)
        {
            var p = new ParticleSystem.EmitParams
            {
                position = position,
                velocity = Vector3.up * 0.01f,
                startColor = color,
                startSize = size,
                startLifetime = lifetime,
                applyShapeToPosition = false,
            };
            System.Emit(p, 1);
        }

        public static void Hit(Vector3 position, bool ranged)
        {
            var c = ranged ? new Color(1f, 0.75f, 0.35f) : new Color(1f, 0.95f, 0.85f);
            Flash(position, c, ranged ? 0.55f : 0.7f, 0.07f);
            Burst(position, c, ranged ? 5 : 7, 4f, 0.12f, 0.3f);
        }

        public static void Death(Vector3 position, Color teamColor, float scale)
        {
            Flash(position, new Color(1f, 0.85f, 0.5f), 1.6f * scale, 0.12f);
            Burst(position, new Color(1f, 0.65f, 0.25f), Mathf.RoundToInt(14 * scale), 6f * Mathf.Sqrt(scale), 0.22f, 0.5f);
            Burst(position, teamColor, Mathf.RoundToInt(10 * scale), 5f * Mathf.Sqrt(scale), 0.18f, 0.8f, 1f);
            Burst(position, new Color(0.25f, 0.25f, 0.27f, 0.8f), Mathf.RoundToInt(8 * scale), 1.5f, 0.9f * Mathf.Sqrt(scale), 1.1f, 1.5f);
        }

        /// <summary>A short-lived line, used for ranged shots.</summary>
        public static void Tracer(Vector3 from, Vector3 to, Material material, Color color, float duration = 0.08f, float width = 0.12f)
        {
            var go = new GameObject("Tracer");
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.positionCount = 2;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            line.startWidth = width;
            line.endWidth = width * 0.45f;
            line.startColor = line.endColor = color;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            Object.Destroy(go, duration);
        }
    }
}
