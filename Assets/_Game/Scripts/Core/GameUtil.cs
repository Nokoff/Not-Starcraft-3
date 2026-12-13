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

        public static void RemoveCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (!c) return;
            if (Application.isPlaying) Object.Destroy(c);
            else Object.DestroyImmediate(c);
        }
    }
}
