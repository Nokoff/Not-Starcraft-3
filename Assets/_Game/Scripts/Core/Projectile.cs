using UnityEngine;

namespace OpenSC3
{
    /// <summary>An arcing shell. Damage lands on impact, with splash to the target's allies nearby.</summary>
    public class Projectile : MonoBehaviour
    {
        Vector3 from, to;
        float duration, t, arc, damage, splash;
        Entity attacker, victim;
        int attackerTeam;
        Color color;

        public static void Launch(Entity attacker, Entity victim, Vector3 from, Vector3 to, float damage, float splash, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            GameUtil.RemoveCollider(go);
            go.name = "Shell";
            go.transform.localScale = Vector3.one * 0.32f;
            var cfg = GameManager.Instance ? GameManager.Instance.Config : null;
            var r = go.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (cfg && cfg.tracerMaterial) r.sharedMaterial = cfg.tracerMaterial;
            var p = go.AddComponent<Projectile>();
            p.from = from;
            p.to = to;
            float dist = Vector3.Distance(from, to);
            p.duration = 0.25f + dist / 16f;
            p.arc = 1f + dist * 0.25f;
            p.damage = damage;
            p.splash = splash;
            p.attacker = attacker;
            p.attackerTeam = attacker ? attacker.Team : -1;
            p.victim = victim;
            p.color = color;
            go.transform.position = from;
        }

        void Update()
        {
            // Follow a moving target so shells don't miss by the time they land.
            if (victim && victim.IsAlive) to = victim.ClosestPoint(from) + Vector3.up * 0.5f;
            t += Time.deltaTime / duration;
            var p = Vector3.Lerp(from, to, t) + Vector3.up * (Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI) * arc);
            transform.position = p;
            Effects.Smoke(p, new Color(0.7f, 0.7f, 0.7f, 0.45f), 1, 0.35f, 0.5f);
            if (t < 1f) return;

            Effects.Flash(to, color, 1.6f + splash * 0.5f, 0.12f);
            Effects.Burst(to, new Color(1f, 0.6f, 0.3f), 18, 5f, 0.5f, 0.5f);
            Effects.Smoke(to, new Color(0.3f, 0.28f, 0.26f, 0.8f), 5, 1.4f, 1.4f);
            SoundFX.PlayAt(Sfx.Explosion, to, 0.35f);

            if (victim && victim.IsAlive) victim.TakeDamage(damage, attacker);
            if (splash > 0f)
            {
                var hits = new System.Collections.Generic.List<Entity>();
                foreach (var e in Entity.All)
                    if (e != victim && e.IsAlive && e.Team != attackerTeam && e.EdgeDistance(to) < splash) hits.Add(e);
                foreach (var e in hits) e.TakeDamage(damage * 0.5f, attacker);
            }
            Destroy(gameObject);
        }
    }
}
