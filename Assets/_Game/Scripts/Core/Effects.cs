using UnityEngine;

namespace OpenSC3
{
    public static class Effects
    {
        /// <summary>A short-lived line, used for ranged shots.</summary>
        public static void Tracer(Vector3 from, Vector3 to, Material material, Color color, float duration = 0.08f)
        {
            var go = new GameObject("Tracer");
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = material;
            line.positionCount = 2;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            line.startWidth = 0.09f;
            line.endWidth = 0.04f;
            line.startColor = line.endColor = color;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            Object.Destroy(go, duration);
        }
    }
}
