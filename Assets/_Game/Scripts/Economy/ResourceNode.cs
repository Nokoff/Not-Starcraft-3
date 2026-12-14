using System.Collections.Generic;
using UnityEngine;

namespace OpenSC3
{
    /// <summary>A crystal deposit that workers harvest. Shrinks as it runs out and disappears when empty.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // reset by ResetStatics below
    public class ResourceNode : MonoBehaviour
    {
        public static readonly List<ResourceNode> All = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();

        [SerializeField] int amount = 750;
        [SerializeField] float radius = 1.1f;
        [SerializeField] Transform visual;

        int startAmount;
        Vector3 startScale = Vector3.one;

        public int Amount => amount;
        public float Radius => radius;
        public bool Depleted => amount <= 0;

        public void Configure(int startingAmount, float nodeRadius, Transform visualRoot)
        {
            amount = startingAmount;
            radius = nodeRadius;
            visual = visualRoot;
        }

        void Awake()
        {
            startAmount = Mathf.Max(1, amount);
            if (visual) startScale = visual.localScale;
        }

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() => All.Remove(this);

        public int Harvest(int wanted)
        {
            int got = Mathf.Min(wanted, amount);
            amount -= got;
            if (visual) visual.localScale = startScale * Mathf.Lerp(0.45f, 1f, (float)amount / startAmount);
            if (amount <= 0)
            {
                All.Remove(this);
                Destroy(gameObject);
            }
            return got;
        }

        public float EdgeDistance(Vector3 from) =>
            Mathf.Max(0f, GameUtil.FlatDistance(transform.position, from) - radius);

        public Vector3 ClosestPoint(Vector3 from)
        {
            var dir = GameUtil.Flat(from - transform.position);
            if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
            return transform.position + dir.normalized * radius;
        }

        /// <summary>Workers that should share one deposit. A third is allowed only when the whole field is full.</summary>
        public const int GoodGatherers = 2;
        public const int MaxGatherers = 3;
        /// <summary>Deposits this close together count as one field when spreading workers out.</summary>
        const float FieldRadius = 16f;

        /// <summary>How many workers (other than <paramref name="except"/>) are mining this deposit.</summary>
        public int GathererCount(Unit except = null)
        {
            int n = 0;
            foreach (var e in Entity.All)
                if (e is Unit u && u != except && u.IsAlive && u.GatherNode == this) n++;
            return n;
        }

        /// <summary>
        /// Pick the deposit a worker should mine when sent to <paramref name="wanted"/>: that one if it has room,
        /// otherwise the nearest deposit in the same field with room, otherwise the least crowded nearby.
        /// </summary>
        public static ResourceNode Assign(Unit worker, ResourceNode wanted)
        {
            if (!wanted) return null;
            if (wanted.GathererCount(worker) < GoodGatherers) return wanted;
            var from = worker.transform.position;
            for (int limit = GoodGatherers; limit <= MaxGatherers; limit++)
            {
                ResourceNode best = null;
                float bestScore = float.MaxValue;
                foreach (var n in All)
                {
                    if (!n || n.Depleted) continue;
                    float field = GameUtil.FlatDistance(n.transform.position, wanted.transform.position);
                    if (field > FieldRadius || n.GathererCount(worker) >= limit) continue;
                    // Prefer deposits close to the one clicked, then close to the worker.
                    float score = field + GameUtil.FlatDistance(n.transform.position, from) * 0.25f;
                    if (score < bestScore) { bestScore = score; best = n; }
                }
                if (best) return best;
            }
            return wanted;
        }

        /// <summary>
        /// After a delivery, sometimes send the worker to a different deposit in the same field that still has room,
        /// so mining looks less mechanical. Nearer deposits are likelier.
        /// </summary>
        public static ResourceNode Vary(Unit worker, ResourceNode current, float chance = 0.35f)
        {
            if (!current || current.Depleted || Random.value > chance) return current;
            var options = new List<ResourceNode>();
            var weights = new List<float>();
            float total = 0f;
            foreach (var n in All)
            {
                if (!n || n == current || n.Depleted) continue;
                float d = GameUtil.FlatDistance(n.transform.position, current.transform.position);
                if (d > FieldRadius || n.GathererCount(worker) >= GoodGatherers) continue;
                float w = 1f / (1f + d * 0.3f);
                options.Add(n); weights.Add(w); total += w;
            }
            if (options.Count == 0) return current;
            float r = Random.value * total;
            for (int i = 0; i < options.Count; i++)
            {
                r -= weights[i];
                if (r <= 0f) return options[i];
            }
            return options[^1];
        }

        public static ResourceNode FindNearest(Vector3 point, float maxDistance)
        {
            ResourceNode best = null;
            float bestDist = maxDistance;
            foreach (var n in All)
            {
                if (!n || n.Depleted) continue;
                float d = GameUtil.FlatDistance(point, n.transform.position);
                if (d < bestDist) { bestDist = d; best = n; }
            }
            return best;
        }
    }
}
