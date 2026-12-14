using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace OpenSC3
{
    /// <summary>
    /// Player fog of war. Keeps a visibility grid over the map from the player's units and buildings,
    /// darkens unseen ground with a full-screen pass, and hides enemies the player can't see.
    /// Enemy buildings stay shown once spotted, as a last-known position.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Instance is reassigned in Awake
    public class FogOfWar : MonoBehaviour
    {
        public static FogOfWar Instance { get; private set; }

        public const int Res = 128;
        public const float WorldMin = -72f;
        public const float WorldSize = 144f;
        const float CellSize = WorldSize / Res;

        [SerializeField] Material material;
        [SerializeField] bool fogEnabled = true;
        [SerializeField] Color unexploredColor = new(0.02f, 0.025f, 0.035f);
        [SerializeField, Range(0f, 1f)] float exploredLight = 0.42f;

        float[] visible, explored; // targets: visible is soft at the edge of sight
        float[] shownVisible, shownExplored;
        byte[] pixels;
        Texture2D texture;
        FogPass pass;
        float timer;

        static readonly int FogTexId = Shader.PropertyToID("_FogTex");
        static readonly int FogParamsId = Shader.PropertyToID("_FogParams");
        static readonly int FogColorId = Shader.PropertyToID("_FogColor");
        static readonly int FogLightId = Shader.PropertyToID("_FogExploredLight");

        public bool Active => fogEnabled && material;
        /// <summary>Visibility of each cell, for the minimap: x = visible, y = explored, both 0..1.</summary>
        public Vector2 CellState(int x, int z) => new(shownVisible[z * Res + x], shownExplored[z * Res + x]);

        void Awake()
        {
            Instance = this;
            visible = new float[Res * Res];
            explored = new float[Res * Res];
            shownVisible = new float[Res * Res];
            shownExplored = new float[Res * Res];
            pixels = new byte[Res * Res * 2];
            texture = new Texture2D(Res, Res, TextureFormat.RG16, false, true)
            {
                name = "Fog of War",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            if (material) pass = new FogPass(material);
        }

        void OnEnable() => RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        void OnDisable() => RenderPipelineManager.beginCameraRendering -= OnBeginCamera;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (texture) Destroy(texture);
        }

        void OnBeginCamera(ScriptableRenderContext context, Camera cam)
        {
            if (!Active || pass == null || cam.cameraType != CameraType.Game) return;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data && data.scriptableRenderer != null) data.scriptableRenderer.EnqueuePass(pass);
        }

        public static bool Contains(Vector3 p) => Cell(p, out _, out _);

        static bool Cell(Vector3 p, out int x, out int z)
        {
            x = Mathf.FloorToInt((p.x - WorldMin) / CellSize);
            z = Mathf.FloorToInt((p.z - WorldMin) / CellSize);
            return x >= 0 && z >= 0 && x < Res && z < Res;
        }

        /// <summary>Can the player see this point right now?</summary>
        public bool IsVisible(Vector3 p)
        {
            if (!Active) return true;
            return Cell(p, out int x, out int z) && visible[z * Res + x] > 0.5f;
        }

        public bool IsExplored(Vector3 p)
        {
            if (!Active) return true;
            return Cell(p, out int x, out int z) && explored[z * Res + x] > 0.5f;
        }

        /// <summary>Visible anywhere within <paramref name="radius"/> of the point (for big targets).</summary>
        public bool IsVisible(Vector3 p, float radius)
        {
            if (!Active) return true;
            if (IsVisible(p)) return true;
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI * 0.25f;
                if (IsVisible(p + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius)) return true;
            }
            return false;
        }

        void Update()
        {
            var gm = GameManager.Instance;
            if (!gm) return;
            timer -= Time.unscaledDeltaTime;
            if (timer <= 0f)
            {
                timer = 0.1f;
                Recompute(gm.PlayerTeam);
            }
            Blend(Time.unscaledDeltaTime);
            UpdateEntities(gm.PlayerTeam);
        }

        float[] cellHeight;
        /// <summary>Ground this much higher than the viewer can't be seen from below.</summary>
        const float HighGroundStep = 1.2f;

        void Recompute(int team)
        {
            if (cellHeight == null)
            {
                cellHeight = new float[Res * Res];
                for (int z = 0; z < Res; z++)
                    for (int x = 0; x < Res; x++)
                        cellHeight[z * Res + x] = GameUtil.GroundHeight(new Vector3(WorldMin + (x + 0.5f) * CellSize, 0f, WorldMin + (z + 0.5f) * CellSize));
            }
            Array.Clear(visible, 0, visible.Length);
            foreach (var e in Entity.All)
                if (e.Team == team && e.IsAlive)
                    Reveal(e.transform.position, e.SightRange + (e is Building ? e.Radius * 0.6f : 0f), GameUtil.GroundHeight(e.transform.position));
        }

        void Reveal(Vector3 center, float range, float eye)
        {
            Cell(center, out int cx, out int cz);
            float rc = range / CellSize;
            int r = Mathf.CeilToInt(rc);
            const float Soft = 1.6f; // cells of soft edge
            float fx = (center.x - WorldMin) / CellSize - 0.5f, fz = (center.z - WorldMin) / CellSize - 0.5f;
            for (int z = Mathf.Max(0, cz - r); z <= Mathf.Min(Res - 1, cz + r); z++)
                for (int x = Mathf.Max(0, cx - r); x <= Mathf.Min(Res - 1, cx + r); x++)
                {
                    float dx = x - fx, dz = z - fz;
                    float v = Mathf.Clamp01((rc - Mathf.Sqrt(dx * dx + dz * dz)) / Soft + 0.5f);
                    if (v <= 0f) continue;
                    int i = z * Res + x;
                    if (cellHeight[i] > eye + HighGroundStep) continue;
                    if (v > visible[i]) visible[i] = v;
                    if (v > explored[i]) explored[i] = v;
                }
        }

        void Blend(float dt)
        {
            float fade = dt * 5f;
            for (int i = 0; i < visible.Length; i++)
            {
                shownVisible[i] = Mathf.MoveTowards(shownVisible[i], visible[i], fade);
                shownExplored[i] = Mathf.MoveTowards(shownExplored[i], explored[i], fade);
                pixels[i * 2] = (byte)(shownVisible[i] * 255f);
                pixels[i * 2 + 1] = (byte)(shownExplored[i] * 255f);
            }
            texture.SetPixelData(pixels, 0);
            texture.Apply(false);

            Shader.SetGlobalTexture(FogTexId, texture);
            Shader.SetGlobalVector(FogParamsId, new Vector4(WorldMin, WorldMin, 1f / WorldSize, 1f / WorldSize));
            Shader.SetGlobalColor(FogColorId, unexploredColor);
            Shader.SetGlobalFloat(FogLightId, exploredLight);
        }

        void UpdateEntities(int team)
        {
            foreach (var e in Entity.All)
            {
                if (e.Team == team) continue;
                bool seen = e is Building b
                    ? b.SpottedByPlayer || (b.SpottedByPlayer = IsVisible(e.transform.position, e.Radius))
                    : IsVisible(e.transform.position);
                e.SetHiddenByFog(!seen && Active);
            }
        }

        /// <summary>Copies the camera colour through the fog shader before post-processing.</summary>
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        class FogPass : ScriptableRenderPass
        {
            readonly Material material;
            static readonly int DepthId = Shader.PropertyToID("_CameraDepthTexture");

            class PassData
            {
                public TextureHandle source;
                public TextureHandle depth;
                public Material material;
            }

            public FogPass(Material material)
            {
                this.material = material;
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                requiresIntermediateTexture = true;
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer || !resources.cameraDepthTexture.IsValid()) return;

                var source = resources.activeColorTexture;
                var desc = renderGraph.GetTextureDesc(source);
                desc.name = "FogOfWarColor";
                desc.clearBuffer = false;
                var destination = renderGraph.CreateTexture(desc);

                using (var builder = renderGraph.AddRasterRenderPass<PassData>("Fog of War", out var data))
                {
                    data.source = source;
                    data.depth = resources.cameraDepthTexture;
                    data.material = material;
                    builder.UseTexture(source);
                    builder.UseTexture(resources.cameraDepthTexture);
                    builder.SetRenderAttachment(destination, 0);
                    builder.SetRenderFunc(static (PassData d, RasterGraphContext ctx) =>
                    {
                        d.material.SetTexture(DepthId, d.depth);
                        Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1f, 1f, 0f, 0f), d.material, 0);
                    });
                }
                resources.cameraColor = destination;
            }
        }
    }
}
