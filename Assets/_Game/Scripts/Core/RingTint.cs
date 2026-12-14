using UnityEngine;

namespace OpenSC3
{
    /// <summary>Tints a shared ring material per instance, so one material serves every team and state.</summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Renderer))]
    public class RingTint : MonoBehaviour
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] Color color = Color.white;

        public Color Color
        {
            get => color;
            set { color = value; Apply(); }
        }

        void OnEnable() => Apply();
        void OnValidate() => Apply();

        void Apply()
        {
            var r = GetComponent<Renderer>();
            if (!r) return;
            var mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mpb.SetColor(BaseColorId, color);
            r.SetPropertyBlock(mpb);
        }
    }
}
