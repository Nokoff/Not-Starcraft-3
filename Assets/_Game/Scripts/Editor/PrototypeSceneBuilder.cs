using System.Collections.Generic;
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
                        var b = Block(map.transform, "Rock", rock, pos, size);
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
