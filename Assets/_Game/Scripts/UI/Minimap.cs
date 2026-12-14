using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace OpenSC3
{
    /// <summary>
    /// Bottom-left minimap: terrain, fog, crystal, units and buildings, the camera's view and attack pings.
    /// Left-click or drag moves the camera; right-click sends the selection there.
    /// </summary>
    public class Minimap : MonoBehaviour, IPointerDownHandler, IDragHandler
    {
        const int Res = FogOfWar.Res;
        const float WorldMin = FogOfWar.WorldMin, WorldSize = FogOfWar.WorldSize;

        static readonly Color32 Unexplored = new(8, 10, 14, 255);
        static readonly Color32 CrystalCol = new(90, 225, 255, 255);

        SelectionController selection;
        RTSCameraController cameraRig;
        RawImage image;
        Texture2D texture;
        Color32[] terrain, pixels;
        float refresh;
        readonly List<(Vector3 pos, float age)> pings = new();

        public static Minimap Create(RectTransform parent, SelectionController selection, Vector2 pos, float size)
        {
            var frame = new GameObject("Minimap", typeof(RectTransform), typeof(Image));
            var frt = (RectTransform)frame.transform;
            frt.SetParent(parent, false);
            frt.anchorMin = frt.anchorMax = frt.pivot = Vector2.zero;
            frt.anchoredPosition = pos;
            frt.sizeDelta = new Vector2(size + 12f, size + 12f);
            frame.GetComponent<Image>().color = new Color(0.06f, 0.07f, 0.09f, 0.9f);

            var go = new GameObject("Map", typeof(RectTransform), typeof(RawImage));
            var rt = (RectTransform)go.transform;
            rt.SetParent(frt, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(6f, 6f);
            rt.offsetMax = new Vector2(-6f, -6f);
            var map = go.AddComponent<Minimap>();
            map.selection = selection;
            map.image = go.GetComponent<RawImage>();
            return map;
        }

        void Start()
        {
            cameraRig = FindAnyObjectByType<RTSCameraController>();
            texture = new Texture2D(Res, Res, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            image.texture = texture;
            pixels = new Color32[Res * Res];
            BuildTerrain();
            if (GameManager.Instance) GameManager.Instance.PlayerAttacked += Ping;
        }

        void OnDestroy()
        {
            if (GameManager.Instance) GameManager.Instance.PlayerAttacked -= Ping;
            if (texture) Destroy(texture);
        }

        public void Ping(Vector3 where) => pings.Add((where, 0f));

        /// <summary>Walkable ground in olive, rocks and cliffs darker. Sampled once from the baked NavMesh.</summary>
        void BuildTerrain()
        {
            terrain = new Color32[Res * Res];
            var ground = new Color32(78, 90, 58, 255);
            var blocked = new Color32(48, 46, 44, 255);
            float cell = WorldSize / Res;
            for (int z = 0; z < Res; z++)
                for (int x = 0; x < Res; x++)
                {
                    var p = new Vector3(WorldMin + (x + 0.5f) * cell, 0f, WorldMin + (z + 0.5f) * cell);
                    p = GameUtil.OnGround(p);
                    bool walk = NavMesh.SamplePosition(p, out var hit, cell * 0.7f, NavMesh.AllAreas);
                    // High ground reads lighter, the way it does on the map itself.
                    float lift = Mathf.Clamp01(p.y / 4f) * 26f;
                    // A touch of noise so the ground doesn't read as a flat fill.
                    float n = Mathf.PerlinNoise(x * 0.11f, z * 0.11f) * 14f - 7f;
                    var c = walk ? ground : blocked;
                    if (walk) n += lift;
                    terrain[z * Res + x] = new Color32((byte)Mathf.Clamp(c.r + n, 0, 255), (byte)Mathf.Clamp(c.g + n, 0, 255), (byte)Mathf.Clamp(c.b + n, 0, 255), 255);
                }
        }

        void Update()
        {
            var gm = GameManager.Instance;
            if (!gm || texture == null) return;

            for (int i = pings.Count - 1; i >= 0; i--)
            {
                var (p, age) = pings[i];
                age += Time.unscaledDeltaTime;
                if (age > 3f) pings.RemoveAt(i);
                else pings[i] = (p, age);
            }

            // Right-click on the map commands the selection.
            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.wasPressedThisFrame && ScreenToWorld(mouse.position.ReadValue(), out var target))
                selection.CommandToPoint(target);

            refresh -= Time.unscaledDeltaTime;
            if (refresh > 0f) return;
            refresh = 0.1f;
            Redraw(gm);
        }

        void Redraw(GameManager gm)
        {
            var fog = FogOfWar.Instance;
            bool useFog = fog && fog.Active;
            for (int z = 0; z < Res; z++)
                for (int x = 0; x < Res; x++)
                {
                    int i = z * Res + x;
                    var t = terrain[i];
                    if (!useFog) { pixels[i] = t; continue; }
                    var s = fog.CellState(x, z);
                    float light = Mathf.Lerp(Mathf.Lerp(0.16f, 0.55f, s.y), 1f, s.x);
                    pixels[i] = Color32.Lerp(Unexplored, t, light);
                }

            foreach (var node in ResourceNode.All)
                if (node && (!useFog || fog.IsExplored(node.transform.position)))
                    Dot(node.transform.position, 1, CrystalCol);

            foreach (var e in Entity.All)
            {
                if (!e.IsAlive || e.HiddenByFog) continue;
                var c = (Color32)gm.Config.TeamColor(e.Team);
                if (selection && selection.IsSelected(e)) c = new Color32(235, 255, 235, 255);
                if (e is Building b) Box(b.transform.position, b.Data.size.x * 0.5f, b.Data.size.z * 0.5f, c);
                else Dot(e.transform.position, e.Radius > 1f ? 2 : 1, c);
            }

            foreach (var (p, age) in pings)
                if (Mathf.Repeat(age, 0.6f) < 0.4f) Ring(p, 3f + age * 4f, new Color32(255, 70, 50, 255));

            DrawCameraView();
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }

        static bool ToPixel(Vector3 p, out int x, out int z)
        {
            x = Mathf.FloorToInt((p.x - WorldMin) / WorldSize * Res);
            z = Mathf.FloorToInt((p.z - WorldMin) / WorldSize * Res);
            return x >= 0 && z >= 0 && x < Res && z < Res;
        }

        void Set(int x, int z, Color32 c)
        {
            if (x >= 0 && z >= 0 && x < Res && z < Res) pixels[z * Res + x] = c;
        }

        void Dot(Vector3 p, int r, Color32 c)
        {
            ToPixel(p, out int cx, out int cz);
            for (int z = cz - r + 1; z <= cz + r - 1 + (r > 1 ? 0 : 1); z++)
                for (int x = cx - r + 1; x <= cx + r - 1 + (r > 1 ? 0 : 1); x++)
                    Set(x, z, c);
        }

        void Box(Vector3 p, float hx, float hz, Color32 c)
        {
            float k = Res / WorldSize;
            ToPixel(p, out int cx, out int cz);
            int rx = Mathf.Max(1, Mathf.RoundToInt(hx * k)), rz = Mathf.Max(1, Mathf.RoundToInt(hz * k));
            for (int z = cz - rz; z <= cz + rz; z++)
                for (int x = cx - rx; x <= cx + rx; x++)
                    Set(x, z, c);
        }

        void Ring(Vector3 p, float radius, Color32 c)
        {
            for (int i = 0; i < 24; i++)
            {
                float a = i / 24f * Mathf.PI * 2f;
                ToPixel(p + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius, out int x, out int z);
                Set(x, z, c);
            }
        }

        void Line(Vector3 a, Vector3 b, Color32 c)
        {
            int steps = Mathf.CeilToInt(Vector3.Distance(a, b) / (WorldSize / Res)) + 1;
            for (int i = 0; i <= steps; i++)
            {
                ToPixel(Vector3.Lerp(a, b, i / (float)steps), out int x, out int z);
                Set(x, z, c);
            }
        }

        /// <summary>The camera's footprint on the ground, as a white outline.</summary>
        void DrawCameraView()
        {
            var cam = cameraRig ? cameraRig.Camera : Camera.main;
            if (!cam) return;
            var corners = new Vector3[4];
            var vp = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            for (int i = 0; i < 4; i++)
            {
                var ray = cam.ViewportPointToRay(vp[i]);
                corners[i] = GameUtil.GroundRaycast(ray, out var hit) ? hit : ray.GetPoint(200f);
                corners[i].y = 0f;
            }
            var white = new Color32(240, 240, 240, 255);
            for (int i = 0; i < 4; i++) Line(corners[i], corners[(i + 1) % 4], white);
        }

        bool ScreenToWorld(Vector2 screen, out Vector3 world)
        {
            world = default;
            var rt = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, screen, null, out var local)) return false;
            var r = rt.rect;
            if (!r.Contains(local)) return false;
            float u = (local.x - r.xMin) / r.width, v = (local.y - r.yMin) / r.height;
            world = GameUtil.OnGround(new Vector3(WorldMin + u * WorldSize, 0f, WorldMin + v * WorldSize));
            return true;
        }

        void MoveCamera(PointerEventData e)
        {
            if (!ScreenToWorld(e.position, out var world)) return;
            if (e.button == PointerEventData.InputButton.Left && selection && selection.AttackMode)
            {
                selection.CommandToPoint(world);
                return;
            }
            if (e.button != PointerEventData.InputButton.Left || !cameraRig) return;
            // FocusOn centres the rig's pivot; nudge back so the clicked point lands mid-screen.
            var cam = cameraRig.Camera;
            var offset = Vector3.zero;
            if (cam)
            {
                var ray = cam.ViewportPointToRay(new Vector2(0.5f, 0.5f));
                if (GameUtil.GroundRaycast(ray, out var mid))
                    offset = GameUtil.Flat(mid - cameraRig.transform.position);
            }
            cameraRig.FocusOn(world - offset);
        }

        public void OnPointerDown(PointerEventData e) => MoveCamera(e);
        public void OnDrag(PointerEventData e) { if (!selection || !selection.AttackMode) MoveCamera(e); }
    }
}
