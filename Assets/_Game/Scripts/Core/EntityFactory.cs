using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace OpenSC3
{
    /// <summary>
    /// Builds units, buildings and resource nodes from their data assets. Placeholder bodies are made
    /// from primitives until real models are assigned (UnitData.modelPrefab).
    /// </summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // ringOrder is only a draw-order counter
    public static class EntityFactory
    {
        public static Unit SpawnUnit(UnitData data, int team, Vector3 position, Quaternion rotation, GameConfig cfg)
        {
            position = GameUtil.SnapToNavMesh(position);
            var go = new GameObject($"{data.displayName} ({cfg.TeamName(team)})");
            go.SetActive(false); // components are configured before Awake runs
            go.transform.SetPositionAndRotation(position, rotation);

            var s = data.bodyScale;
            var visual = new GameObject("Visual").transform;
            visual.SetParent(go.transform, false);
            GameObject cargo = null;

            float height = s.y * 2f;
            float footprint = data.radius;
            if (data.modelPrefab)
            {
                var model = Object.Instantiate(data.modelPrefab, visual);
                model.transform.localScale *= data.modelScale;
                var b = LocalBounds(go.transform, model);
                height = Mathf.Max(0.5f, b.max.y);
                footprint = Mathf.Max(data.radius, Mathf.Min(b.extents.x, b.extents.z));
                if (data.canGather)
                {
                    // Carried crystal floats above the model so harvesting stays readable.
                    cargo = Part(PrimitiveType.Cube, visual, new Vector3(0f, height + 0.3f, -0.1f), Vector3.one * 0.3f, cfg.crystalMaterial);
                    cargo.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
                }
            }
            else
            {
                var teamMat = cfg.TeamMaterial(team);
                Part(PrimitiveType.Capsule, visual, new Vector3(0f, s.y, 0f), s, teamMat);
                var accent = cfg.accentMaterial;
                switch (data.visual)
                {
                    case UnitVisual.Worker:
                        Part(PrimitiveType.Cube, visual, new Vector3(0f, s.y * 1.15f, -s.z * 0.5f), new Vector3(0.4f, 0.4f, 0.22f), accent);
                        Part(PrimitiveType.Cube, visual, new Vector3(0f, s.y * 1.55f, s.z * 0.42f), new Vector3(0.36f, 0.1f, 0.12f), accent);
                        cargo = Part(PrimitiveType.Cube, visual, new Vector3(0f, s.y * 2f + 0.3f, 0f), Vector3.one * 0.28f, cfg.crystalMaterial);
                        cargo.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
                        break;
                    case UnitVisual.Melee:
                        Part(PrimitiveType.Cube, visual, new Vector3(0f, s.y * 1.55f, s.z * 0.45f), new Vector3(0.5f, 0.12f, 0.16f), accent);
                        Part(PrimitiveType.Cube, visual, new Vector3(s.x * 0.62f, s.y * 1.0f, s.z * 0.35f), new Vector3(0.1f, 0.1f, 0.85f), accent);
                        Part(PrimitiveType.Cube, visual, new Vector3(-s.x * 0.62f, s.y * 1.05f, 0.05f), new Vector3(0.12f, 0.55f, 0.45f), accent);
                        break;
                    case UnitVisual.Ranged:
                        Part(PrimitiveType.Cube, visual, new Vector3(0f, s.y * 1.6f, s.z * 0.42f), new Vector3(0.42f, 0.1f, 0.14f), accent);
                        Part(PrimitiveType.Cube, visual, new Vector3(s.x * 0.5f, s.y * 1.25f, s.z * 0.55f), new Vector3(0.14f, 0.14f, 1.0f), accent);
                        break;
                }
            }

            float ringSize = Mathf.Max(data.radius, footprint) * 2.5f;
            RingDecal(go.transform, ringSize * 0.92f, cfg, WithAlpha(cfg.TeamColor(team), 0.5f), "TeamRing", true);
            var ring = RingDecal(go.transform, ringSize, cfg, cfg.SelectionColor(team), "SelectionRing", false);

            var col = go.AddComponent<CapsuleCollider>();
            col.radius = Mathf.Max(data.radius, footprint * 0.85f);
            col.height = Mathf.Max(height, col.radius * 2f);
            col.center = new Vector3(0f, col.height * 0.5f, 0f);

            var agent = go.AddComponent<NavMeshAgent>();
            agent.radius = data.radius;
            agent.height = height;
            agent.speed = data.moveSpeed;
            agent.acceleration = 40f;
            agent.angularSpeed = 900f;
            agent.stoppingDistance = 0.1f;
            agent.autoBraking = true;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance;
            agent.avoidancePriority = data.canGather ? 60 : 50;

            var unit = go.AddComponent<Unit>();
            unit.Configure(data, team, visual, ring, cargo, height);
            go.SetActive(true);
            return unit;
        }

        public static Building CreateBuilding(BuildingData data, int team, Vector3 position, Quaternion rotation, GameConfig cfg)
        {
            var go = new GameObject($"{data.displayName} ({cfg.TeamName(team)})");
            go.SetActive(false);
            go.transform.SetPositionAndRotation(position, rotation);

            var size = data.size;
            var visual = new GameObject("Visual").transform;
            visual.SetParent(go.transform, false);
            var teamMat = cfg.TeamMaterial(team);
            var accent = cfg.accentMaterial;

            if (data.modelPrefab)
            {
                Object.Instantiate(data.modelPrefab, visual);
            }
            else
            {
                BuildingPlaceholder(data.visual, visual, size, teamMat, accent, cfg.crystalMaterial);
            }

            float ringSize = Mathf.Max(size.x, size.z) * 1.5f;
            RingDecal(go.transform, ringSize * 0.95f, cfg, WithAlpha(cfg.TeamColor(team), 0.55f), "TeamRing", true);
            var ring = RingDecal(go.transform, ringSize, cfg, cfg.SelectionColor(team), "SelectionRing", false);

            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, size.y * 0.5f, 0f);
            box.size = size;

            var obstacle = go.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = box.center;
            obstacle.size = size;
            obstacle.carving = true;
            obstacle.carveOnlyStationary = true;

            var building = go.AddComponent<Building>();
            building.Configure(data, team, visual, ring);
            go.SetActive(true);
            return building;
        }

        public static ResourceNode CreateCrystalNode(Vector3 position, int amount, GameConfig cfg, int seed)
        {
            var rng = new System.Random(seed);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            var go = new GameObject("Crystal Deposit");
            go.SetActive(false);
            go.transform.position = position;

            var visual = new GameObject("Visual").transform;
            visual.SetParent(go.transform, false);
            visual.localRotation = Quaternion.Euler(0f, R(0f, 360f), 0f);
            if (cfg.crystalNodePrefab)
            {
                var model = Object.Instantiate(cfg.crystalNodePrefab, visual);
                model.transform.localScale = Vector3.one * R(0.85f, 1.15f);
            }
            else for (int i = 0; i < 4; i++)
            {
                float ang = i * 90f + R(-20f, 20f);
                var offset = Quaternion.Euler(0f, ang, 0f) * Vector3.forward * (i == 0 ? 0f : R(0.45f, 0.7f));
                float h = i == 0 ? R(1.6f, 2.0f) : R(0.8f, 1.3f);
                var shard = Part(PrimitiveType.Cube, visual, offset + Vector3.up * h * 0.4f, new Vector3(0.45f, h, 0.45f), cfg.crystalMaterial);
                shard.transform.localRotation = Quaternion.Euler(R(-18f, 18f), R(0f, 90f), R(-18f, 18f));
            }

            var sphere = go.AddComponent<SphereCollider>();
            sphere.center = new Vector3(0f, 0.8f, 0f);
            sphere.radius = 1.1f;

            var obstacle = go.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Capsule;
            obstacle.center = new Vector3(0f, 1f, 0f);
            obstacle.radius = 0.9f;
            obstacle.height = 2f;
            obstacle.carving = true;
            obstacle.carveOnlyStationary = true;

            var node = go.AddComponent<ResourceNode>();
            node.Configure(amount, 1.0f, visual);
            go.SetActive(true);
            return node;
        }

        /// <summary>Primitive stand-ins, one shape per building role, until real models exist.</summary>
        static void BuildingPlaceholder(BuildingVisual kind, Transform visual, Vector3 size, Material team, Material accent, Material glow)
        {
            float hx = size.x * 0.5f, hz = size.z * 0.5f, h = size.y;
            switch (kind)
            {
                case BuildingVisual.Depot:
                    // Squat storage block with a glowing core and stacked containers.
                    Part(PrimitiveType.Cube, visual, new Vector3(0f, h * 0.3f, 0f), new Vector3(size.x, h * 0.6f, size.z), accent);
                    Part(PrimitiveType.Cube, visual, new Vector3(0f, h * 0.68f, 0f), new Vector3(size.x * 0.85f, h * 0.16f, size.z * 0.85f), team);
                    Part(PrimitiveType.Cylinder, visual, new Vector3(0f, h * 0.85f, 0f), new Vector3(size.x * 0.4f, h * 0.15f, size.z * 0.4f), glow);
                    Part(PrimitiveType.Cube, visual, new Vector3(hx * 0.55f, h * 0.15f, hz + 0.25f), new Vector3(size.x * 0.35f, h * 0.3f, 0.5f), team);
                    Part(PrimitiveType.Cube, visual, new Vector3(-hx * 0.55f, h * 0.15f, hz + 0.25f), new Vector3(size.x * 0.35f, h * 0.3f, 0.5f), team);
                    break;

                case BuildingVisual.Barracks:
                    // Long hall with a pitched roof, big front door and two banners.
                    Part(PrimitiveType.Cube, visual, new Vector3(0f, h * 0.35f, 0f), new Vector3(size.x, h * 0.7f, size.z), accent);
                    var roof = Part(PrimitiveType.Cube, visual, new Vector3(0f, h * 0.78f, 0f), new Vector3(size.x * 0.72f, size.x * 0.72f, size.z * 1.02f), team);
                    roof.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    roof.transform.localScale = new Vector3(size.x * 0.5f, size.x * 0.5f, size.z * 1.02f);
                    Part(PrimitiveType.Cube, visual, new Vector3(0f, h * 0.25f, hz + 0.05f), new Vector3(size.x * 0.4f, h * 0.5f, 0.2f), team);
                    Part(PrimitiveType.Cube, visual, new Vector3(hx * 0.75f, h * 0.65f, hz + 0.12f), new Vector3(0.5f, h * 0.7f, 0.08f), team);
                    Part(PrimitiveType.Cube, visual, new Vector3(-hx * 0.75f, h * 0.65f, hz + 0.12f), new Vector3(0.5f, h * 0.7f, 0.08f), team);
                    break;

                case BuildingVisual.Foundry:
                    // Heavy works: main block, raised gantry and two smoke stacks.
                    Part(PrimitiveType.Cube, visual, new Vector3(0f, h * 0.3f, 0f), new Vector3(size.x, h * 0.6f, size.z), accent);
                    Part(PrimitiveType.Cube, visual, new Vector3(-hx * 0.3f, h * 0.7f, 0f), new Vector3(size.x * 0.4f, h * 0.25f, size.z * 0.9f), team);
                    Part(PrimitiveType.Cylinder, visual, new Vector3(hx * 0.5f, h * 0.75f, -hz * 0.4f), new Vector3(0.9f, h * 0.45f, 0.9f), accent);
                    Part(PrimitiveType.Cylinder, visual, new Vector3(hx * 0.5f, h * 0.75f, hz * 0.3f), new Vector3(0.9f, h * 0.45f, 0.9f), accent);
                    Part(PrimitiveType.Cube, visual, new Vector3(0f, h * 0.3f, hz + 0.05f), new Vector3(size.x * 0.55f, h * 0.55f, 0.2f), team);
                    Part(PrimitiveType.Cube, visual, new Vector3(hx * 0.5f, h * 1.22f, -hz * 0.4f), new Vector3(1f, 0.15f, 1f), glow);
                    break;

                default:
                    Part(PrimitiveType.Cube, visual, new Vector3(0f, h * 0.35f, 0f), new Vector3(size.x, h * 0.7f, size.z), accent);
                    Part(PrimitiveType.Cube, visual, new Vector3(0f, h * 0.72f, 0f), new Vector3(size.x * 0.8f, h * 0.25f, size.z * 0.8f), team);
                    Part(PrimitiveType.Cylinder, visual, new Vector3(0f, h * 0.95f, 0f), new Vector3(size.x * 0.35f, h * 0.12f, size.z * 0.35f), glow);
                    float px = hx - 0.35f, pz = hz - 0.35f;
                    foreach (var c in new[] { new Vector2(px, pz), new Vector2(-px, pz), new Vector2(px, -pz), new Vector2(-px, -pz) })
                        Part(PrimitiveType.Cube, visual, new Vector3(c.x, h * 0.5f, c.y), new Vector3(0.7f, h, 0.7f), team);
                    Part(PrimitiveType.Cube, visual, new Vector3(0f, h * 0.22f, hz), new Vector3(size.x * 0.3f, h * 0.44f, 0.2f), team);
                    break;
            }
        }

        static GameObject Part(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            var p = GameObject.CreatePrimitive(type);
            GameUtil.RemoveCollider(p);
            p.transform.SetParent(parent, false);
            p.transform.localPosition = localPos;
            p.transform.localScale = scale;
            if (mat) p.GetComponent<Renderer>().sharedMaterial = mat;
            return p;
        }

        static GameObject Ring(Transform parent, float diameter, Material mat)
        {
            var ring = Part(PrimitiveType.Cylinder, parent, new Vector3(0f, 0.03f, 0f), new Vector3(diameter, 0.01f, diameter), mat);
            ring.name = "SelectionRing";
            var r = ring.GetComponent<Renderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            ring.SetActive(false);
            return ring;
        }

        static int ringOrder;

        /// <summary>A flat transparent ring on the ground, tinted per instance.</summary>
        static GameObject RingDecal(Transform parent, float diameter, GameConfig cfg, Color color, string name, bool active)
        {
            if (!cfg.ringMaterial)
            {
                var fallback = Ring(parent, diameter, cfg.SelectionMaterial(color.r > color.g ? 1 : 0));
                fallback.name = name;
                fallback.SetActive(active);
                return fallback;
            }
            var quad = Part(PrimitiveType.Quad, parent, new Vector3(0f, 0.04f + (ringOrder++ % 8) * 0.002f, 0f), new Vector3(diameter, diameter, 1f), cfg.ringMaterial);
            quad.name = name;
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var r = quad.GetComponent<Renderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            quad.AddComponent<RingTint>().Color = color;
            quad.SetActive(active);
            return quad;
        }

        static Color WithAlpha(Color c, float a) { c.a = a; return c; }

        /// <summary>Bounds of a model's renderers in the space of <paramref name="root"/>.</summary>
        static Bounds LocalBounds(Transform root, GameObject model)
        {
            var renderers = model.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(Vector3.up * 0.5f, Vector3.one);
            bool first = true;
            var b = new Bounds();
            foreach (var r in renderers)
            {
                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf ? mf.sharedMesh : r is SkinnedMeshRenderer smr ? smr.sharedMesh : null;
                if (!mesh) continue;
                var mb = mesh.bounds;
                var toRoot = root.worldToLocalMatrix * r.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = toRoot.MultiplyPoint3x4(corner);
                    if (first) { b = new Bounds(p, Vector3.zero); first = false; }
                    else b.Encapsulate(p);
                }
            }
            return first ? new Bounds(Vector3.up * 0.5f, Vector3.one) : b;
        }
    }
}
