using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace OpenSC3
{
    public enum PlaceResult { Ok, Blocked, OutOfBounds, NotEnoughCrystal, Locked }

    /// <summary>Placement rules and foundation creation, shared by the player and the AI.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class Construction
    {
        /// <summary>Half-size of the playable square (the cliffs sit just outside it).</summary>
        public const float MapHalfSize = 66f;
        public const float GridStep = 1f;

        static readonly Collider[] overlaps = new Collider[32];

        public static Vector3 Snap(Vector3 p) =>
            GameUtil.OnGround(new Vector3(Mathf.Round(p.x / GridStep) * GridStep, 0f, Mathf.Round(p.z / GridStep) * GridStep));

        /// <summary>Most the ground may rise or fall across a footprint and still take a building.</summary>
        const float MaxUnevenness = 0.6f;

        /// <summary>Can <paramref name="type"/> stand at <paramref name="center"/>? Checks the map edge,
        /// other buildings, crystals, enemy units, and that the ground there is walkable.</summary>
        public static PlaceResult CheckSite(BuildingData type, Vector3 center, Quaternion rotation, int team)
        {
            var half = type.size * 0.5f;
            float reach = Mathf.Max(half.x, half.z);
            if (Mathf.Abs(center.x) + reach > MapHalfSize || Mathf.Abs(center.z) + reach > MapHalfSize)
                return PlaceResult.OutOfBounds;

            // Anything solid in the footprint (with a small gap so paths stay open).
            var boxCenter = center + Vector3.up * (type.size.y * 0.5f + 0.2f);
            var boxHalf = new Vector3(half.x + 0.4f, half.y, half.z + 0.4f);
            int n = Physics.OverlapBoxNonAlloc(boxCenter, boxHalf, overlaps, rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = overlaps[i];
                var e = c.GetComponentInParent<Entity>();
                if (e)
                {
                    if (!e.IsAlive) continue;
                    // Own units step aside when the foundation goes down.
                    if (e is Unit && e.Team == team) continue;
                    return PlaceResult.Blocked;
                }
                if (c.GetComponentInParent<ResourceNode>()) return PlaceResult.Blocked;
            }

            // Rocks, cliffs and carved holes have no walkable NavMesh: sample a grid over the footprint.
            // Slopes are no good either: the ground must be nearly level.
            float lo = float.MaxValue, hi = float.MinValue;
            for (float x = -half.x; x <= half.x + 0.01f; x += Mathf.Max(1f, type.size.x / 4f))
                for (float z = -half.z; z <= half.z + 0.01f; z += Mathf.Max(1f, type.size.z / 4f))
                {
                    var p = GameUtil.OnGround(center + rotation * new Vector3(x, 0f, z));
                    lo = Mathf.Min(lo, p.y);
                    hi = Mathf.Max(hi, p.y);
                    if (hi - lo > MaxUnevenness) return PlaceResult.Blocked;
                    if (!NavMesh.SamplePosition(p, out var hit, 0.6f, NavMesh.AllAreas)) return PlaceResult.Blocked;
                    if (GameUtil.FlatDistance(hit.position, p) > 0.35f) return PlaceResult.Blocked;
                }
            return PlaceResult.Ok;
        }

        public static PlaceResult CanAfford(BuildingData type, int team)
        {
            if (!Building.HasCompleted(team, type.requires)) return PlaceResult.Locked;
            if (GameManager.Instance.Crystals(team) < type.cost) return PlaceResult.NotEnoughCrystal;
            return PlaceResult.Ok;
        }

        /// <summary>Pay for and lay down a foundation, then send <paramref name="builder"/> to build it.</summary>
        public static Building PlaceFoundation(BuildingData type, int team, Vector3 center, Quaternion rotation, Unit builder, out PlaceResult result)
        {
            result = CanAfford(type, team);
            if (result != PlaceResult.Ok) return null;
            result = CheckSite(type, center, rotation, team);
            if (result != PlaceResult.Ok) return null;
            GameManager.Instance.TrySpend(team, type.cost);

            var building = EntityFactory.CreateBuilding(type, team, center, rotation, GameManager.Instance.Config);
            building.BeginConstruction();
            ClearFootprint(building, builder);
            if (builder) builder.CommandBuild(building);
            return building;
        }

        // Own units standing on the new foundation walk to its nearest edge.
        static void ClearFootprint(Building b, Unit builder)
        {
            var half = b.Data.size * 0.5f;
            foreach (var e in new List<Entity>(Entity.All))
            {
                if (e is not Unit u || u.Team != b.Team || u == builder) continue;
                var local = b.transform.InverseTransformPoint(u.transform.position);
                if (Mathf.Abs(local.x) > half.x + u.Radius || Mathf.Abs(local.z) > half.z + u.Radius) continue;
                var outDir = Mathf.Abs(local.x) / half.x > Mathf.Abs(local.z) / half.z
                    ? new Vector3(Mathf.Sign(local.x) * (half.x + u.Radius + 1f), 0f, local.z)
                    : new Vector3(local.x, 0f, Mathf.Sign(local.z) * (half.z + u.Radius + 1f));
                u.transform.position = b.transform.TransformPoint(outDir);
                var agent = u.GetComponent<NavMeshAgent>();
                if (agent && agent.isOnNavMesh) agent.Warp(GameUtil.SnapToNavMesh(u.transform.position));
            }
        }

        /// <summary>Find a valid spot for the AI: rings around <paramref name="near"/>, preferring the side facing <paramref name="toward"/>.</summary>
        public static bool FindSite(BuildingData type, int team, Vector3 near, Vector3 toward, out Vector3 site)
        {
            var baseDir = GameUtil.Flat(toward - near);
            baseDir = baseDir.sqrMagnitude > 0.01f ? baseDir.normalized : Vector3.forward;
            float start = Mathf.Max(type.size.x, type.size.z) * 0.5f + 7f;
            for (float r = start; r < start + 22f; r += 2.5f)
                for (int step = 0; step < 16; step++)
                {
                    // Alternate either side of the preferred direction, widening each step.
                    float angle = (step / 2) * 22.5f * (step % 2 == 0 ? 1f : -1f);
                    var p = Snap(near + Quaternion.Euler(0f, angle, 0f) * baseDir * r);
                    if (ResourceNode.FindNearest(p, Mathf.Max(type.size.x, type.size.z) * 0.5f + 3.5f)) continue; // keep mining lanes open
                    if (CheckSite(type, p, Quaternion.identity, team) == PlaceResult.Ok) { site = p; return true; }
                }
            site = default;
            return false;
        }
    }
}
