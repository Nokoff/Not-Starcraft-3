using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;

namespace OpenSC3.EditorTools
{
    /// <summary>
    /// The 1v1 map "Shardfall Basin": a terrain with raised main bases, ramps down to natural expansions,
    /// contested third bases, two mesas splitting the centre and cliffs around the edge.
    /// Point-symmetric: the enemy's half is the player's rotated 180 degrees about the centre.
    /// </summary>
    public static partial class PrototypeSceneBuilder
    {
        const float MapSize = 144f;          // matches FogOfWar.WorldSize
        const float MapMin = -72f;
        const int HeightRes = 257;
        const float MaxHeight = 12f;
        const float HighGround = 3.5f;

        /// <summary>Everything the scene builder needs to place bases, for one side (mirror for the other).</summary>
        public struct Layout
        {
            public Vector3 mainHall, naturalHall, thirdHall;
            public Vector3 mainFieldDir, naturalFieldDir, thirdFieldDir;
        }

        static readonly Layout Side = new()
        {
            mainHall = new Vector3(-44f, 0f, -44f),
            mainFieldDir = new Vector3(-1f, 0f, -1f).normalized,
            naturalHall = new Vector3(-12f, 0f, -47f),
            naturalFieldDir = new Vector3(0.15f, 0f, -1f).normalized,
            thirdHall = new Vector3(-49f, 0f, -6f),
            thirdFieldDir = new Vector3(-1f, 0f, 0.25f).normalized,
        };

        // Main plateau and its ramp (player side; the enemy's is mirrored).
        static readonly Vector2 PlateauCenter = new(-43f, -43f);
        const float PlateauRadius = 19f;
        static readonly Vector2 RampTop = new(-28f, -39f), RampBottom = new(-15f, -35f);
        const float RampWidth = 7f;
        // Mesas: raised blocks with no ramp, which split the centre into lanes and block sight.
        static readonly Vector2[] Mesas = { new(-11f, 13f), new(-30f, 22f) };
        const float MesaRadius = 7f;

        /// <summary>Height in metres at a map position.</summary>
        static float MapHeight(float x, float z)
        {
            var p = new Vector2(x, z);
            // Gentle rolling lowland.
            float h = 0.18f * Mathf.Sin(x * 0.09f + 1.3f) * Mathf.Sin(z * 0.07f + 0.4f) + 0.12f * Mathf.Sin((x + z) * 0.05f);

            // Each side is computed in the player's frame: the enemy's half is the same shape rotated 180 degrees.
            foreach (var q in new[] { p, -p })
            {
                float angle = Mathf.Atan2(q.y - PlateauCenter.y, q.x - PlateauCenter.x);
                float wobble = 1.6f * Mathf.Sin(angle * 5f + 0.7f) + 0.8f * Mathf.Sin(angle * 9f);
                float d = Vector2.Distance(q, PlateauCenter) - (PlateauRadius + wobble);
                float plateau = HighGround * (1f - Smooth(-0.9f, 0.9f, d));

                // Ramp: a strip from the plateau edge down to the lowland that replaces the cliff.
                var axis = RampBottom - RampTop;
                float len = axis.magnitude;
                axis /= len;
                float along = Vector2.Dot(q - RampTop, axis) / len;
                float side = Mathf.Abs(Vector2.Dot(q - RampTop, new Vector2(-axis.y, axis.x)));
                float inRamp = (1f - Smooth(RampWidth * 0.5f - 0.6f, RampWidth * 0.5f + 0.6f, side))
                             * Smooth(-0.3f, 0f, along) * (1f - Smooth(1f, 1.3f, along));
                float rampH = HighGround * Smooth(1f, 0f, along);
                plateau = Mathf.Lerp(plateau, rampH, inRamp);
                h = Mathf.Max(h, plateau);

                foreach (var m in Mesas)
                {
                    float ma = Mathf.Atan2(q.y - m.y, q.x - m.x);
                    float md = Vector2.Distance(q, m) - MesaRadius - 1.2f * Mathf.Sin(ma * 3f);
                    h = Mathf.Max(h, 4.5f * (1f - Smooth(-0.8f, 0.8f, md)));
                }
            }

            // Cliffs around the edge of the map.
            float edge = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) + 1.5f * Mathf.Sin(x * 0.21f + z * 0.17f);
            h = Mathf.Max(h, 9f * Smooth(61f, 64.5f, edge));
            return h;
        }

        static Terrain BuildTerrain(Transform map, out TerrainData data)
        {
            EnsureFolder(Root + "/Art");
            EnsureFolder(Root + "/Art/Environment");
            string dataPath = Root + "/Art/Environment/ShardfallBasin.asset";
            AssetDatabase.DeleteAsset(dataPath);
            data = new TerrainData { heightmapResolution = HeightRes, alphamapResolution = 256 };
            data.size = new Vector3(MapSize, MaxHeight, MapSize);

            var heights = new float[HeightRes, HeightRes];
            for (int zi = 0; zi < HeightRes; zi++)
                for (int xi = 0; xi < HeightRes; xi++)
                {
                    float x = MapMin + xi / (HeightRes - 1f) * MapSize;
                    float z = MapMin + zi / (HeightRes - 1f) * MapSize;
                    heights[zi, xi] = MapHeight(x, z) / MaxHeight;
                }
            data.SetHeights(0, 0, heights);
            AssetDatabase.CreateAsset(data, dataPath);

            // Photo-scanned CC0 sets from Poly Haven (see Art/Environment/Terrain/CREDITS.txt).
            // Falls back to the generated textures if a set is missing.
            var grass = TerrainLayerAsset("Grass", "sparse_grass", GeneratedTexture("GroundNoise", 512, GroundPixel, TextureWrapMode.Repeat, true), 7f, new Color(0.82f, 1.02f, 0.68f));
            var dirt = TerrainLayerAsset("Dirt", "brown_mud_dry", GeneratedTexture("DirtNoise", 512, DirtPixel, TextureWrapMode.Repeat, true), 6f, Color.white);
            var cliff = TerrainLayerAsset("Cliff", "rock_face_03", GeneratedTexture("CliffNoise", 512, CliffPixel, TextureWrapMode.Repeat, true), 7f, new Color(0.9f, 0.88f, 0.85f));
            var plateau = TerrainLayerAsset("Highland", "rocky_terrain_02", GeneratedTexture("HighlandNoise", 512, HighlandPixel, TextureWrapMode.Repeat, true), 11f, Color.white);
            data.terrainLayers = new[] { grass, dirt, cliff, plateau };
            PaintSplat(data);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();

            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Terrain";
            go.transform.SetParent(map, false);
            go.transform.position = new Vector3(MapMin, 0f, MapMin);
            var terrain = go.GetComponent<Terrain>();
            terrain.materialTemplate = TerrainMaterial();
            EnableTerrainNormals(terrain.materialTemplate);
            terrain.heightmapPixelError = 3f;
            terrain.basemapDistance = 400f;
            terrain.drawInstanced = true;
            return terrain;
        }

        static void PaintSplat(TerrainData data)
        {
            int res = data.alphamapResolution;
            var maps = new float[res, res, 4];
            var fields = new List<Vector2>();
            foreach (var s in new[] { 1f, -1f })
                foreach (var (hall, dir, r) in new[] { (Side.mainHall, Side.mainFieldDir, 10.5f), (Side.naturalHall, Side.naturalFieldDir, 8f), (Side.thirdHall, Side.thirdFieldDir, 6f) })
                {
                    fields.Add(new Vector2(hall.x, hall.z) * s);
                    fields.Add(new Vector2(hall.x + dir.x * r, hall.z + dir.z * r) * s);
                }

            for (int zi = 0; zi < res; zi++)
                for (int xi = 0; xi < res; xi++)
                {
                    float u = (xi + 0.5f) / res, v = (zi + 0.5f) / res;
                    float x = MapMin + u * MapSize, z = MapMin + v * MapSize;
                    float h = MapHeight(x, z);
                    float steep = data.GetSteepness(u, v);

                    float wCliff = Smooth(24f, 38f, steep);
                    // Worn dirt around bases and crystal, plus a patchy noise.
                    float nearBase = 0f;
                    foreach (var f in fields) nearBase = Mathf.Max(nearBase, 1f - Smooth(5f, 11f, Vector2.Distance(new Vector2(x, z), f)));
                    // Irregular worn patches: several incommensurate waves, so the pattern doesn't visibly repeat.
                    float pn = Mathf.Sin(x * 0.131f + Mathf.Sin(z * 0.071f) * 2.3f) * Mathf.Sin(z * 0.117f + 1.7f + Mathf.Sin(x * 0.053f) * 1.9f)
                             + 0.6f * Mathf.Sin((x * 0.6f - z) * 0.083f + 0.4f) * Mathf.Sin((x + z * 0.7f) * 0.097f + 2.1f);
                    float patch = Smooth(0.45f, 1.1f, pn);
                    float wDirt = Mathf.Max(nearBase * 0.8f, patch * 0.55f);
                    float wHigh = Smooth(2.2f, 3.2f, h) * (1f - Smooth(5f, 7f, h));
                    float wGrass = 1f;

                    wDirt *= 1f - wCliff;
                    wHigh *= 1f - wCliff;
                    wGrass = Mathf.Max(0f, 1f - wCliff - wDirt - wHigh);
                    float sum = wGrass + wDirt + wCliff + wHigh;
                    maps[zi, xi, 0] = wGrass / sum;
                    maps[zi, xi, 1] = wDirt / sum;
                    maps[zi, xi, 2] = wCliff / sum;
                    maps[zi, xi, 3] = wHigh / sum;
                }
            data.SetAlphamaps(0, 0, maps);
        }

        const string TerrainTexDir = Root + "/Art/Environment/Terrain";

        static Texture2D TerrainTexture(string file, bool normal)
        {
            string path = $"{TerrainTexDir}/{file}.jpg";
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!ti) return null;
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != type || ti.maxTextureSize != 2048 || ti.anisoLevel != 4)
            {
                ti.textureType = type;
                ti.sRGBTexture = !normal;
                ti.maxTextureSize = 2048;
                ti.anisoLevel = 4;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static TerrainLayer TerrainLayerAsset(string name, string scanned, Texture2D fallback, float tile, Color tint)
        {
            var diffuse = TerrainTexture(scanned + "_diff", false);
            var normal = diffuse ? TerrainTexture(scanned + "_nor_gl", true) : null;
            var tex = diffuse ? diffuse : fallback;
            string path = $"{MatDir}/Terrain_{name}.terrainlayer";
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
            if (!layer)
            {
                layer = new TerrainLayer();
                AssetDatabase.CreateAsset(layer, path);
            }
            layer.diffuseTexture = tex;
            layer.normalMapTexture = normal;
            layer.normalScale = 1f;
            layer.diffuseRemapMin = Vector4.zero;
            layer.diffuseRemapMax = tint;
            layer.tileSize = new Vector2(tile, tile);
            layer.smoothness = 0.05f;
            layer.metallic = 0f;
            EditorUtility.SetDirty(layer);
            return layer;
        }

        static Material TerrainMaterial()
        {
            string path = $"{MatDir}/Terrain.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat) return mat;
            mat = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit")) { name = "Terrain" };
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static void EnableTerrainNormals(Material mat)
        {
            mat.EnableKeyword("_NORMALMAP");
            EditorUtility.SetDirty(mat);
        }

        // ---------- Seamless generated textures ----------

        static readonly Dictionary<int, (Vector2 f, float phase, float amp)[]> waveSets = new();

        /// <summary>Tileable 0..1 noise from integer-frequency waves (seamless at the texture edge).</summary>
        static float Waves(float u, float v, int seed, int bands, int perBand)
        {
            if (!waveSets.TryGetValue(seed, out var waves))
            {
                var rng = new System.Random(seed);
                waves = new (Vector2, float, float)[bands * perBand];
                for (int i = 0; i < waves.Length; i++)
                {
                    int band = 1 + i / perBand;
                    var f = new Vector2(rng.Next(-3 * band, 3 * band + 1), rng.Next(-3 * band, 3 * band + 1));
                    if (f == Vector2.zero) f = new Vector2(band, 0);
                    waves[i] = (f, (float)rng.NextDouble() * Mathf.PI * 2f, 1f / band);
                }
                waveSets[seed] = waves;
            }
            float n = 0f, total = 0f;
            foreach (var (f, phase, amp) in waves)
            {
                n += Mathf.Sin(2f * Mathf.PI * (f.x * u + f.y * v) + phase) * amp;
                total += amp;
            }
            return Mathf.Clamp01(0.5f + 0.5f * n / (total * 0.45f));
        }

        static Color DirtPixel(float u, float v)
        {
            float n = Waves(u, v, 11, 5, 6);
            float grit = Waves(u, v, 12, 2, 4) * 0.5f + 0.5f * Mathf.Sin(u * 2f * Mathf.PI * 131f) * Mathf.Sin(v * 2f * Mathf.PI * 127f);
            var c = Color.Lerp(Hex("#5A4B38"), Hex("#7C6A4E"), n);
            c *= 0.92f + grit * 0.12f;
            c.a = 1f;
            return c;
        }

        static Color CliffPixel(float u, float v)
        {
            // Layered rock: horizontal strata bent by noise, with cracks.
            float warp = Waves(u, v, 21, 3, 5);
            float strata = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * (v * 9f + warp * 1.5f));
            float crack = Smooth(0.08f, 0f, Mathf.Abs(Waves(u, v, 22, 4, 5) - 0.5f));
            var c = Color.Lerp(Hex("#57514A"), Hex("#80786C"), strata * 0.7f + warp * 0.3f);
            c = Color.Lerp(c, Hex("#2E2A27"), crack * 0.7f);
            c.a = 1f;
            return c;
        }

        static Color HighlandPixel(float u, float v)
        {
            float n = Waves(u, v, 31, 4, 7);
            var c = Color.Lerp(Hex("#6B7148"), Hex("#8A8558"), Smooth(0.4f, 0.8f, n));
            c *= 0.95f + 0.05f * Mathf.Sin(u * 2f * Mathf.PI * 101f) * Mathf.Sin(v * 2f * Mathf.PI * 97f);
            c.a = 1f;
            return c;
        }

        /// <summary>Rock clusters that narrow the paths into chokes, mirrored for both sides.</summary>
        static readonly Vector2[] RockSpots =
        {
            new(-2f, -36f), new(6f, -44f),       // natural choke
            new(-24f, -18f), new(-34f, -22f),    // path from natural to third
            new(-56f, 14f), new(-40f, 8f),       // third base edges
            new(4f, 2f), new(-18f, 34f), new(20f, -24f), new(-50f, 40f), new(30f, -54f),
        };

        static void PlaceRocks(Transform map, Material mat, Mesh[] meshes)
        {
            var rng = new System.Random(1337);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            foreach (var spot in RockSpots)
                foreach (var s in new[] { 1f, -1f })
                {
                    var p = new Vector3(spot.x * s, 0f, spot.y * s);
                    int pieces = rng.Next(2, 4);
                    for (int k = 0; k < pieces; k++)
                    {
                        var size = new Vector3(R(2f, 4.2f), R(1.4f, 3f), R(2f, 4.2f));
                        var pos = p + new Vector3(R(-2f, 2f), 0f, R(-2f, 2f));
                        pos.y = MapHeight(pos.x, pos.z);
                        var b = Rock(map, mat, pos, size, meshes[rng.Next(meshes.Length)]);
                        b.transform.rotation = Quaternion.Euler(R(-6f, 6f), R(0f, 90f), R(-6f, 6f));
                    }
                }
        }

        static Vector3 Ground(Vector3 p) => new(p.x, MapHeight(p.x, p.z), p.z);
    }
}
