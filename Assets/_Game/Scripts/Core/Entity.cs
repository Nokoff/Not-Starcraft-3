using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace OpenSC3
{
    /// <summary>Anything that belongs to a team, has health and can be selected: units and buildings.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // reset by ResetStatics below
    public abstract class Entity : MonoBehaviour
    {
        public static readonly List<Entity> All = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();

        [SerializeField] int team;
        [SerializeField] GameObject selectionRing;
        [SerializeField] Transform visualRoot;

        public int Team => team;
        public float Health { get; private set; }
        public bool IsAlive => Health > 0f;
        public float Radius { get; protected set; } = 0.5f;
        public Transform VisualRoot => visualRoot;

        public abstract string DisplayName { get; }
        public abstract float MaxHealth { get; }
        public abstract int Armor { get; }
        public abstract float SightRange { get; }
        public virtual float BarHeight => 2f;
        /// <summary>Roughly the middle of the body, for effects.</summary>
        public virtual Vector3 Center => transform.position + Vector3.up * (BarHeight * 0.45f);

        public event Action<Entity> Died;

        protected void SetupEntity(int team, GameObject ring, Transform visual)
        {
            this.team = team;
            selectionRing = ring;
            visualRoot = visual;
        }

        protected virtual void Awake()
        {
            Health = MaxHealth;
            SetSelected(false);
        }

        protected virtual void OnEnable()
        {
            if (Health > 0f && !All.Contains(this)) All.Add(this);
        }

        protected virtual void OnDisable() => All.Remove(this);

        /// <summary>True while the player's fog of war hides this (enemy) entity.</summary>
        public bool HiddenByFog { get; private set; }
        Renderer[] fogRenderers;

        public void SetHiddenByFog(bool hidden)
        {
            if (hidden == HiddenByFog) return;
            HiddenByFog = hidden;
            fogRenderers ??= GetComponentsInChildren<Renderer>(true);
            foreach (var r in fogRenderers) if (r) r.forceRenderingOff = hidden;
        }

        public void SetSelected(bool on)
        {
            if (selectionRing) selectionRing.SetActive(on);
        }

        /// <summary>Flat distance from a point to this entity's edge.</summary>
        public virtual float EdgeDistance(Vector3 from) =>
            Mathf.Max(0f, GameUtil.FlatDistance(transform.position, from) - Radius);

        /// <summary>Point on this entity's edge nearest to <paramref name="from"/>, at ground level.</summary>
        public virtual Vector3 ClosestPoint(Vector3 from)
        {
            var dir = GameUtil.Flat(from - transform.position);
            if (dir.sqrMagnitude < 0.0001f) return transform.position;
            return transform.position + dir.normalized * Radius;
        }

        public void TakeDamage(float amount, Entity attacker)
        {
            if (!IsAlive) return;
            Health -= Mathf.Max(0.5f, amount - Armor);
            OnDamaged(attacker);
            CallForHelp(attacker);
            if (GameManager.Instance) GameManager.Instance.ReportDamage(this);
            if (Health <= 0f) Die();
        }

        protected void SetHealth(float value) => Health = Mathf.Clamp(value, 0.01f, MaxHealth);

        public void Heal(float amount)
        {
            if (IsAlive) Health = Mathf.Min(MaxHealth, Health + amount);
        }

        protected virtual void OnDamaged(Entity attacker) { }

        const float HelpRadius = 12f;

        void CallForHelp(Entity attacker)
        {
            if (!attacker) return;
            foreach (var e in All)
                if (e != this && e is Unit ally && ally.Team == team && GameUtil.FlatDistance(ally.transform.position, transform.position) < HelpRadius + Radius)
                    ally.RespondTo(attacker);
        }
        protected virtual void OnDied() { }

        public void Die()
        {
            Health = 0f;
            All.Remove(this);
            SetSelected(false);
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            var cfg = GameManager.Instance ? GameManager.Instance.Config : null;
            float scale = Mathf.Clamp(Radius * 1.4f, 0.8f, 5f);
            Effects.Death(Center, cfg ? cfg.TeamColor(team) : Color.grey, scale);
            SoundFX.PlayAt(Radius > 2f ? Sfx.Explosion : Sfx.Death, transform.position, Radius > 2f ? 1f : 0.6f);
            OnDied();
            if (GameManager.Instance) GameManager.Instance.ReportDeath(this);
            Died?.Invoke(this);
            StartCoroutine(DeathRoutine());
        }

        /// <summary>Units keel over and sink; buildings collapse into the ground.</summary>
        protected virtual bool Topples => false;

        IEnumerator DeathRoutine()
        {
            var root = visualRoot ? visualRoot : transform;
            Vector3 scale = root.localScale, pos = root.localPosition;
            var rot = root.localRotation;
            if (Topples)
            {
                // Fall to one side, rest a moment, then sink out of sight.
                var axis = UnityEngine.Random.value < 0.5f ? Vector3.forward : Vector3.right;
                float sign = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                for (float t = 0f; t < 0.4f; t += Time.deltaTime)
                {
                    float k = t / 0.4f;
                    root.localRotation = rot * Quaternion.AngleAxis(sign * 80f * k * k, axis);
                    yield return null;
                }
                root.localRotation = rot * Quaternion.AngleAxis(sign * 80f, axis);
                yield return new WaitForSeconds(0.9f);
                for (float t = 0f; t < 0.8f; t += Time.deltaTime)
                {
                    root.localPosition = pos + Vector3.down * (t / 0.8f * Mathf.Max(1f, Radius * 1.6f));
                    yield return null;
                }
            }
            else
            {
                float duration = 1.1f;
                float depth = BarHeight;
                for (float t = 0f; t < duration; t += Time.deltaTime)
                {
                    float k = t / duration;
                    // Shudder while sinking.
                    var shake = new Vector3(Mathf.Sin(t * 53f), 0f, Mathf.Cos(t * 47f)) * 0.08f * (1f - k);
                    root.localScale = new Vector3(scale.x * (1f - k * 0.15f), scale.y * (1f - k * 0.6f), scale.z * (1f - k * 0.15f));
                    root.localPosition = pos + shake + Vector3.down * (k * k * depth * 0.5f);
                    if (UnityEngine.Random.value < 0.25f)
                        Effects.Smoke(transform.position + new Vector3(UnityEngine.Random.Range(-Radius, Radius), 0.3f, UnityEngine.Random.Range(-Radius, Radius)), new Color(0.45f, 0.42f, 0.38f, 0.8f), 2, 2f, 1.8f);
                    yield return null;
                }
            }
            Destroy(gameObject);
        }
    }
}
