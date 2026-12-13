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
