using UnityEngine;
using UnityEngine.AI;

namespace OpenSC3
{
    public static class GameUtil
    {
        public static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        public static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

        public static Vector3 SnapToNavMesh(Vector3 p, float maxDistance = 6f) =>
            NavMesh.SamplePosition(p, out var hit, maxDistance, NavMesh.AllAreas) ? hit.position : p;

        /// <summary>Height of the ground (terrain, or y = 0 without one) under a point.</summary>
        public static float GroundHeight(Vector3 p)
        {
            var t = Terrain.activeTerrain;
            return t ? t.SampleHeight(p) + t.transform.position.y : 0f;
        }

        public static Vector3 OnGround(Vector3 p) => new(p.x, GroundHeight(p), p.z);

        /// <summary>Where a screen ray meets the ground, ignoring units, buildings and rocks.</summary>
        public static bool GroundRaycast(Ray ray, out Vector3 point)
        {
            var t = Terrain.activeTerrain;
            if (t && t.TryGetComponent<TerrainCollider>(out var tc) && tc.Raycast(ray, out var hit, 2000f))
            {
                point = hit.point;
                return true;
            }
            if (new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float d))
            {
                point = OnGround(ray.GetPoint(d));
                return true;
            }
            point = default;
            return false;
        }

        public static void RemoveCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (!c) return;
            if (Application.isPlaying) Object.Destroy(c);
            else Object.DestroyImmediate(c);
        }
    }
}
