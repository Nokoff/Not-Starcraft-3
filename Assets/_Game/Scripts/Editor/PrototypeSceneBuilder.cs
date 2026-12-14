using System.Collections.Generic;
using System.Linq;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace OpenSC3.EditorTools
{
    /// <summary>
    /// Builds the prototype skirmish map from code: data assets, materials and the scene.
    /// Existing data assets and materials are reused, so tuning done in the Inspector is kept.
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // editor-only cache of generated noise waves
    public static class PrototypeSceneBuilder
    {
        const string Root = "Assets/_Game";
        const string DataDir = Root + "/Data";
        const string MatDir = Root + "/Materials";
        public const string ScenePath = "Assets/Scenes/Prototype.unity";

        [MenuItem("OpenSC3/Build Prototype Scene")]
        public static void Build()
        {
            EnsureFolder(Root);
            EnsureFolder(DataDir);
            EnsureFolder(MatDir);

            // ---------- Materials (placeholder palette) ----------
            var ground = Lit("Ground", Hex("#55603F"), 0.1f);
            var rock = Lit("Rock", Hex("#6E665E"), 0.15f);
            var cliff = Lit("Cliff", Hex("#4E4844"), 0.1f);
            var accent = Lit("Accent", Hex("#2C2F36"), 0.45f);
            var crystal = Lit("Crystal", Hex("#3FD8F0"), 0.85f, Hex("#1BA9C4") * 1.6f);
            var team0 = Lit("Team_Player", Hex("#3C7FE0"), 0.4f);
            var team1 = Lit("Team_Enemy", Hex("#D8483A"), 0.4f);
            var sel0 = Unlit("Selection_Friendly", Hex("#5BEA6A"));
            var sel1 = Unlit("Selection_Hostile", Hex("#FF5A4A"));
            var tracer = Unlit("Tracer", Color.white);
            var ringTex = GeneratedTexture("Ring", 256, RingPixel, TextureWrapMode.Clamp);
            var dotTex = GeneratedTexture("SoftDot", 64, DotPixel, TextureWrapMode.Clamp);
            var groundTex = GeneratedTexture("GroundNoise", 512, GroundPixel, TextureWrapMode.Repeat, true);
            var ring = TransparentUnlit("Ring", ringTex, "Universal Render Pipeline/Unlit");
            var particles = TransparentUnlit("Particles", dotTex, "Universal Render Pipeline/Particles/Unlit");
            ground.SetTexture("_BaseMap", groundTex);
            ground.SetTextureScale("_BaseMap", new Vector2(7f, 7f));
            ground.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(ground);

            // ---------- Data ----------
            var worker = LoadOrCreate<UnitData>(DataDir + "/Unit_Worker.asset", d =>
            {
                d.displayName = "Worker"; d.description = "Gathers crystal. Fights only when told to.";
                d.hotkey = Key.Q; d.cost = 50; d.supply = 1; d.trainTime = 10f;
                d.maxHealth = 40f; d.armor = 0; d.sightRange = 7f;
                d.moveSpeed = 4.2f; d.radius = 0.38f;
                d.attackDamage = 4f; d.attackRange = 0.4f; d.attackCooldown = 1.3f; d.autoAcquireTargets = false;
                d.canGather = true; d.carryAmount = 5; d.gatherTime = 1.8f;
                d.visual = UnitVisual.Worker; d.bodyScale = new Vector3(0.62f, 0.45f, 0.62f);
            });
            var trooper = LoadOrCreate<UnitData>(DataDir + "/Unit_Trooper.asset", d =>
            {
                d.displayName = "Trooper"; d.description = "Sturdy close-range fighter.";
                d.hotkey = Key.W; d.cost = 75; d.supply = 2; d.trainTime = 14f;
                d.maxHealth = 110f; d.armor = 1; d.sightRange = 8f;
                d.moveSpeed = 3.8f; d.radius = 0.45f;
                d.attackDamage = 10f; d.attackRange = 0.4f; d.attackCooldown = 1.0f; d.autoAcquireTargets = true;
                d.visual = UnitVisual.Melee; d.bodyScale = new Vector3(0.82f, 0.6f, 0.82f);
            });
            var ranger = LoadOrCreate<UnitData>(DataDir + "/Unit_Ranger.asset", d =>
            {
                d.displayName = "Ranger"; d.description = "Fragile, hits from range.";
                d.hotkey = Key.E; d.cost = 100; d.supply = 2; d.trainTime = 16f;
                d.maxHealth = 65f; d.armor = 0; d.sightRange = 9f;
                d.moveSpeed = 3.9f; d.radius = 0.4f;
                d.attackDamage = 9f; d.attackRange = 6f; d.attackCooldown = 1.15f; d.autoAcquireTargets = true;
                d.visual = UnitVisual.Ranged; d.bodyScale = new Vector3(0.66f, 0.68f, 0.66f);
            });
            var hall = LoadOrCreate<BuildingData>(DataDir + "/Building_CommandHall.asset", d =>
            {
                d.displayName = "Command Hall"; d.description = "Main base. Trains every unit and accepts crystal.";
                d.maxHealth = 2000f; d.armor = 2; d.sightRange = 11f; d.size = new Vector3(6f, 3.2f, 6f);
                d.supplyProvided = 30; d.isDropOff = true; d.maxQueue = 5;
                d.trainable = new[] { worker, trooper, ranger };
            });
            // ---------- Construction ----------
            var atlas = AssetDatabase.LoadAssetAtPath<UnitData>(DataDir + "/Unit_AtlasWalker.asset");
            var wyrm = AssetDatabase.LoadAssetAtPath<UnitData>(DataDir + "/Unit_SiegeWyrm.asset");
            var strider = AssetDatabase.LoadAssetAtPath<UnitData>(DataDir + "/Unit_SanctumStrider.asset");
            var depot = LoadOrCreate<BuildingData>(DataDir + "/Building_SupplyDepot.asset", d =>
            {
                d.displayName = "Supply Depot"; d.description = "Raises the supply cap by 10.";
                d.visual = BuildingVisual.Depot;
                d.maxHealth = 400f; d.armor = 1; d.sightRange = 6f; d.size = new Vector3(4f, 2f, 4f);
                d.supplyProvided = 10; d.cost = 100; d.buildTime = 20f; d.buildHotkey = Key.D;
            });
            var barracks = LoadOrCreate<BuildingData>(DataDir + "/Building_Barracks.asset", d =>
            {
                d.displayName = "Barracks"; d.description = "Trains Troopers and Rangers.";
                d.visual = BuildingVisual.Barracks;
                d.maxHealth = 1000f; d.armor = 1; d.sightRange = 8f; d.size = new Vector3(6f, 3.4f, 5f);
                d.cost = 150; d.buildTime = 30f; d.buildHotkey = Key.B; d.maxQueue = 5;
            });
            var foundry = LoadOrCreate<BuildingData>(DataDir + "/Building_Foundry.asset", d =>
            {
                d.displayName = "Foundry"; d.description = "Builds heavy units. Requires a Barracks.";
                d.visual = BuildingVisual.Foundry;
                d.maxHealth = 1300f; d.armor = 2; d.sightRange = 8f; d.size = new Vector3(7f, 4f, 7f);
                d.cost = 200; d.buildTime = 40f; d.buildHotkey = Key.F; d.maxQueue = 5;
            });
            // Wiring is re-applied on every build so the tech tree stays consistent.
            barracks.requires = null;
            depot.supplyProvided = 10;
            barracks.supplyProvided = 0; foundry.supplyProvided = 0;
            depot.maxSupplyUpgrades = barracks.maxSupplyUpgrades = foundry.maxSupplyUpgrades = 0;
            depot.isDropOff = barracks.isDropOff = foundry.isDropOff = false;
            barracks.trainable = new[] { trooper, ranger };
            foundry.requires = barracks;
            foundry.trainable = new[] { atlas, wyrm, strider }.Where(u => u).ToArray();
            hall.trainable = new[] { worker };
            hall.supplyProvided = 20; hall.maxSupplyUpgrades = 0; hall.visual = BuildingVisual.Hall;
            worker.buildable = new[] { depot, barracks, foundry };
            worker.hotkey = Key.Q; trooper.hotkey = Key.Q; ranger.hotkey = Key.W;
            if (atlas) { atlas.hotkey = Key.Q; atlas.attackStyle = AttackStyle.Shell; atlas.splashRadius = 1.2f; }
            if (wyrm) { wyrm.hotkey = Key.W; wyrm.attackStyle = AttackStyle.Shell; wyrm.splashRadius = 2.2f; }
            if (strider) { strider.hotkey = Key.E; strider.attackStyle = AttackStyle.Beam; }
            foreach (var o in new Object[] { depot, barracks, foundry, hall, worker, trooper, ranger, atlas, wyrm, strider })
                if (o) EditorUtility.SetDirty(o);

            var ghost = TransparentUnlit("Ghost", null, "Universal Render Pipeline/Unlit");

            var config = LoadOrCreate<GameConfig>(DataDir + "/GameConfig.asset", c =>
            {
                c.startingCrystals = 100;
                c.maxSupply = 100;
                c.startingUnits = new[] { new StartingUnit { unit = worker, count = 5 } };
            });
            config.teamMaterials = new[] { team0, team1 };
            config.selectionMaterials = new[] { sel0, sel1 };
            config.accentMaterial = accent;
            config.crystalMaterial = crystal;
            config.tracerMaterial = tracer;
            config.ringMaterial = ring;
            config.ghostMaterial = ghost;
            config.fogMaterial = FogMaterial();
            config.particleMaterial = particles;
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();

            // ---------- Scene ----------
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Opening a new scene can unload the in-memory copies above, so reload them.
            config = AssetDatabase.LoadAssetAtPath<GameConfig>(DataDir + "/GameConfig.asset");
            hall = AssetDatabase.LoadAssetAtPath<BuildingData>(DataDir + "/Building_CommandHall.asset");

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex("#9FB3C8");
            RenderSettings.ambientEquatorColor = Hex("#7D7A6E");
            RenderSettings.ambientGroundColor = Hex("#3A342C");
            RenderSettings.skybox = null;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Hex("#8FA3B5");
            RenderSettings.fogStartDistance = 70f;
            RenderSettings.fogEndDistance = 160f;

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = Hex("#FFF1DC");
            sun.intensity = 1.6f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(52f, -38f, 0f);

            // Map geometry that the NavMesh is baked from.
            var map = new GameObject("Map");
            var surface = map.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.RenderMeshes;

            var plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
            plane.name = "Ground";
            plane.transform.SetParent(map.transform);
            plane.transform.localScale = new Vector3(14f, 1f, 14f);
            plane.GetComponent<Renderer>().sharedMaterial = ground;

            // Border walls so the playable area reads clearly.
            const float half = 70f;
            for (int i = 0; i < 4; i++)
            {
                var wall = Block(map.transform, "Cliff", cliff, Vector3.zero, new Vector3(half * 2f + 6f, 4f, 6f));
                float a = i * 90f;
                wall.transform.rotation = Quaternion.Euler(0f, a, 0f);
                wall.transform.position = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 2f, half + 3f);
            }

            var rockMeshes = new Mesh[4];
            for (int i = 0; i < rockMeshes.Length; i++) rockMeshes[i] = RockMesh(i);

            // Rock clusters break up the middle of the map (mirrored so both sides are equal).
            var rng = new System.Random(1337);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var rockSpots = new List<Vector3>
            {
                new(-6f, 0, 4f), new(8f, 0, -10f), new(-22f, 0, 10f), new(-14f, 0, 28f), new(-30f, 0, -6f),
                new(14f, 0, 18f), new(-40f, 0, 22f), new(2f, 0, -30f),
            };
            foreach (var spot in rockSpots)
            {
                foreach (var p in new[] { spot, -spot })
                {
                    int pieces = rng.Next(2, 4);
                    for (int k = 0; k < pieces; k++)
                    {
                        var size = new Vector3(R(2f, 4.5f), R(1.4f, 3.2f), R(2f, 4.5f));
                        var pos = p + new Vector3(R(-2f, 2f), size.y * 0.5f, R(-2f, 2f));
                        var b = Rock(map.transform, rock, pos, size, rockMeshes[rng.Next(rockMeshes.Length)]);
                        b.transform.rotation = Quaternion.Euler(R(-6f, 6f), R(0f, 90f), R(-6f, 6f));
                    }
                }
            }

            // Bases face each other across the diagonal.
            var playerPos = new Vector3(-44f, 0f, -44f);
            var enemyPos = new Vector3(44f, 0f, 44f);
            var playerHall = EntityFactory.CreateBuilding(hall, 0, playerPos, Quaternion.LookRotation(-playerPos), config);
            var enemyHall = EntityFactory.CreateBuilding(hall, 1, enemyPos, Quaternion.LookRotation(-enemyPos), config);

            var crystals = new GameObject("Crystal Fields").transform;
            int seed = 1;
            PlaceField(crystals, playerPos, playerPos.normalized, 10.5f, 8, 750, config, ref seed);
            PlaceField(crystals, enemyPos, enemyPos.normalized, 10.5f, 8, 750, config, ref seed);
            // Contested expansions in the middle.
            PlaceField(crystals, new Vector3(-30f, 0f, 30f), new Vector3(-1f, 0f, 1f).normalized, 5f, 5, 600, config, ref seed);
            PlaceField(crystals, new Vector3(30f, 0f, -30f), new Vector3(1f, 0f, -1f).normalized, 5f, 5, 600, config, ref seed);

            var entities = new GameObject("Bases").transform;
            playerHall.transform.SetParent(entities);
            enemyHall.transform.SetParent(entities);

            // Camera.
            var rig = new GameObject("Camera Rig");
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(rig.transform);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Hex("#8FA3B5");
            cam.fieldOfView = 40f;
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 400f;
            camGo.AddComponent<AudioListener>();
            var rtsCam = rig.AddComponent<RTSCameraController>();
            Set(rtsCam, "cam", cam);
            rig.transform.position = playerPos;

            // Game systems.
            var game = new GameObject("Game");
            var gm = game.AddComponent<GameManager>();
            Set(gm, "config", config);
            Set(gm, "navSurface", surface);
            Set(gm, "cameraRig", rtsCam);
            var ai = game.AddComponent<EnemyAI>();
            var selection = game.AddComponent<SelectionController>();
            Set(selection, "cam", cam);
            Set(selection, "cameraRig", rtsCam);
            var fog = game.AddComponent<FogOfWar>();
            Set(fog, "material", config.fogMaterial);
            var hud = game.AddComponent<HUD>();
            Set(hud, "selection", selection);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuild(ScenePath);
            Debug.Log($"OpenSC3: built {ScenePath}");
        }

        static void PlaceField(Transform parent, Vector3 basePos, Vector3 awayDir, float radius, int count, int amount, GameConfig cfg, ref int seed)
        {
            float spread = count > 5 ? 110f : 160f;
            for (int i = 0; i < count; i++)
            {
                float t = count == 1 ? 0f : i / (float)(count - 1) - 0.5f;
                var dir = Quaternion.Euler(0f, t * spread, 0f) * awayDir;
                float r = radius + (i % 2) * 1.6f;
                var node = EntityFactory.CreateCrystalNode(basePos + dir * r, amount, cfg, seed++);
                node.transform.SetParent(parent);
            }
        }

        static GameObject Block(Transform parent, string name, Material mat, Vector3 pos, Vector3 size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent);
            go.transform.position = pos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            var mod = go.AddComponent<NavMeshModifier>();
            mod.overrideArea = true;
            mod.area = 1; // Not Walkable
            return go;
        }

        static GameObject Rock(Transform parent, Material mat, Vector3 pos, Vector3 size, Mesh mesh)
        {
            var go = new GameObject("Rock", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent);
            // The mesh sits on y = 0, so place it on the ground and let it be a little taller than the box was.
            go.transform.position = new Vector3(pos.x, -0.15f, pos.z);
            go.transform.localScale = new Vector3(size.x, size.y * 1.15f, size.z);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            var mod = go.AddComponent<NavMeshModifier>();
            mod.overrideArea = true;
            mod.area = 1; // Not Walkable
            return go;
        }

        /// <summary>A faceted boulder: a subdivided octahedron pushed in and out by noise, flat-shaded.</summary>
        static Mesh RockMesh(int seed)
        {
            string dir = Root + "/Art/Environment/Rocks";
            EnsureFolder(Root + "/Art");
            EnsureFolder(Root + "/Art/Environment");
            EnsureFolder(dir);
            string path = $"{dir}/Rock_{seed}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing) return existing;

            var rng = new System.Random(100 + seed);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var waves = new (Vector3 dir, float freq, float phase, float amp)[7];
            for (int i = 0; i < waves.Length; i++)
                waves[i] = (new Vector3(R(-1, 1), R(-1, 1), R(-1, 1)).normalized, R(1.5f, 4.5f), R(0, 6.3f), R(0.05f, 0.14f));

            // Start from an octahedron and subdivide three times.
            var tris = new List<(Vector3 a, Vector3 b, Vector3 c)>();
            Vector3[] o = { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
            int[,] faces = { { 0, 4, 3 }, { 0, 3, 5 }, { 0, 5, 2 }, { 0, 2, 4 }, { 1, 3, 4 }, { 1, 5, 3 }, { 1, 2, 5 }, { 1, 4, 2 } };
            for (int f = 0; f < 8; f++) tris.Add((o[faces[f, 0]], o[faces[f, 1]], o[faces[f, 2]]));
            for (int level = 0; level < 3; level++)
            {
                var next = new List<(Vector3, Vector3, Vector3)>();
                foreach (var (a, b, c) in tris)
                {
                    Vector3 ab = (a + b).normalized, bc = (b + c).normalized, ca = (c + a).normalized;
                    next.Add((a, ab, ca)); next.Add((ab, b, bc)); next.Add((ca, bc, c)); next.Add((ab, bc, ca));
                }
                tris = next;
            }

            Vector3 Shape(Vector3 d)
            {
                float r = 1f;
                foreach (var w in waves) r += Mathf.Sin(Vector3.Dot(d, w.dir) * w.freq * Mathf.PI + w.phase) * w.amp;
                var p = d * (0.5f * r);
                // Flatten the underside and lift it so the rock sits on y = 0, wider at the base.
                p.y = Mathf.Max(p.y, -0.12f) + 0.12f;
                if (p.y < 0.3f) { p.x *= 1.08f; p.z *= 1.08f; }
                return p;
            }

            var verts = new List<Vector3>();
            var idx = new List<int>();
            foreach (var (a, b, c) in tris)
            {
                // Octahedron faces above are ordered so (a, b, c) faces outward in Unity.
                verts.Add(Shape(a)); verts.Add(Shape(b)); verts.Add(Shape(c));
                idx.Add(verts.Count - 3); idx.Add(verts.Count - 2); idx.Add(verts.Count - 1);
            }
            var mesh = new Mesh { name = $"Rock_{seed}" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(idx, 0);
            mesh.RecalculateNormals(); // unshared vertices give a faceted, flat-shaded look
            mesh.RecalculateBounds();
            var uv = new Vector2[verts.Count];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(verts[i].x + verts[i].y * 0.5f, verts[i].z + verts[i].y * 0.5f);
            mesh.uv = uv;
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        // ---------- Asset helpers ----------

        static T LoadOrCreate<T>(string path, System.Action<T> init) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing) return existing;
            var asset = ScriptableObject.CreateInstance<T>();
            init(asset);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        static Material Lit(string name, Color color, float smoothness, Color? emission = null)
        {
            var path = $"{MatDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat) return mat;
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        // ---------- Generated textures ----------

        // GLSL-style smoothstep: 0 below edge0, 1 above edge1 (works with edge0 > edge1 too).
        static float Smooth(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        static Color RingPixel(float u, float v)
        {
            float r = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
            float outer = Smooth(1f, 0.93f, r);
            float inner = Smooth(0.74f, 0.84f, r);
            float glow = Smooth(0.84f, 0.5f, r) * 0.18f;
            return new Color(1f, 1f, 1f, Mathf.Clamp01(outer * inner + glow * outer));
        }

        static Color DotPixel(float u, float v)
        {
            float r = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
            float a = Mathf.Clamp01(1f - r);
            return new Color(1f, 1f, 1f, a * a);
        }

        // Tileable dry-grass and dirt mottling, in the ground's olive palette.
        static (Vector2 freq, float phase, float amp)[] groundWaves;

        // Tileable dry-grass and dirt mottling, in the ground's olive palette. Built from waves with
        // whole-number frequencies, so the texture repeats without seams.
        static Color GroundPixel(float u, float v)
        {
            if (groundWaves == null)
            {
                var rng = new System.Random(42);
                groundWaves = new (Vector2, float, float)[28];
                for (int i = 0; i < groundWaves.Length; i++)
                {
                    int band = 1 + i / 7;
                    var f = new Vector2(rng.Next(-3 * band, 3 * band + 1), rng.Next(-3 * band, 3 * band + 1));
                    if (f == Vector2.zero) f = new Vector2(band, 0);
                    groundWaves[i] = (f, (float)rng.NextDouble() * Mathf.PI * 2f, 1f / band);
                }
            }
            float n = 0f, total = 0f;
            foreach (var (f, phase, amp) in groundWaves)
            {
                n += Mathf.Sin(2f * Mathf.PI * (f.x * u + f.y * v) + phase) * amp;
                total += amp;
            }
            n = 0.5f + 0.5f * n / (total * 0.45f);
            float speck = Mathf.Sin(u * 2f * Mathf.PI * 97f) * Mathf.Sin(v * 2f * Mathf.PI * 89f);

            var grass = Hex("#5E6B42");
            var dry = Hex("#7A7550");
            var dirt = Hex("#4E4636");
            var c = Color.Lerp(grass, dry, Smooth(0.55f, 0.85f, n));
            c = Color.Lerp(c, dirt, Smooth(0.35f, 0.1f, n) * 0.6f);
            c *= 1f + speck * 0.04f;
            c.a = 1f;
            return c;
        }

        static Texture2D GeneratedTexture(string name, int size, System.Func<float, float, Color> pixel, TextureWrapMode wrap, bool srgbColor = false)
        {
            var path = $"{MatDir}/{name}.png";
            if (!System.IO.File.Exists(path))
            {
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                var px = new Color[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                        px[y * size + x] = pixel((x + 0.5f) / size, (y + 0.5f) / size);
                tex.SetPixels(px);
                tex.Apply();
                System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(path);
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                ti.wrapMode = wrap;
                ti.sRGBTexture = srgbColor;
                ti.alphaIsTransparency = !srgbColor;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material TransparentUnlit(string name, Texture2D tex, string shader)
        {
            var path = $"{MatDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat)
            {
                mat.SetTexture("_BaseMap", tex);
                EditorUtility.SetDirty(mat);
                return mat;
            }
            mat = new Material(Shader.Find(shader)) { name = name };
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static Material Unlit(string name, Color color)
        {
            var path = $"{MatDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat) return mat;
            mat = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name };
            mat.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static Material FogMaterial()
        {
            var path = $"{MatDir}/FogOfWar.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat) return mat;
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/_Game/Shaders/FogOfWar.shader");
            mat = new Material(shader) { name = "FogOfWar" };
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null) { Debug.LogError($"OpenSC3: no field '{field}' on {target.GetType().Name}"); return; }
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = System.IO.Path.GetDirectoryName(path)!.Replace('\\', '/');
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }

        static void AddSceneToBuild(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == path);
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;
    }
}
