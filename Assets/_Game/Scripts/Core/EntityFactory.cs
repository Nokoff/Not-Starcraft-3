using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace OpenSC3
{
    /// <summary>
    /// Builds units, buildings and resource nodes from their data assets. Placeholder bodies are made
    /// from primitives until real models are assigned (UnitData.modelPrefab).
    /// </summary>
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

            if (data.modelPrefab)
            {
                Object.Instantiate(data.modelPrefab, visual);
                // Generated models have no team colour, so a disc under the feet shows the owner.
                var disc = Part(PrimitiveType.Cylinder, go.transform, new Vector3(0f, 0.015f, 0f),
                    new Vector3(data.radius * 2.2f, 0.005f, data.radius * 2.2f), cfg.TeamMaterial(team));
                disc.name = "TeamDisc";
                disc.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                if (data.canGather)
                {
                    // Carried crystal floats above the model so harvesting stays readable.
                    cargo = Part(PrimitiveType.Cube, visual, new Vector3(0f, s.y * 2f + 0.3f, -0.15f), Vector3.one * 0.28f, cfg.crystalMaterial);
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

            var ring = Ring(go.transform, data.radius * 2.6f, cfg.SelectionMaterial(team));

            var col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, s.y, 0f);
            col.radius = Mathf.Max(data.radius, s.x * 0.5f);
            col.height = s.y * 2f;

            var agent = go.AddComponent<NavMeshAgent>();
            agent.radius = data.radius;
            agent.height = s.y * 2f;
            agent.speed = data.moveSpeed;
            agent.acceleration = 40f;
            agent.angularSpeed = 900f;
            agent.stoppingDistance = 0.1f;
            agent.autoBraking = true;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.MedQualityObstacleAvoidance;
            agent.avoidancePriority = data.canGather ? 60 : 50;

            var unit = go.AddComponent<Unit>();
            unit.Configure(data, team, visual, ring, cargo);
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
                // Generated models have no team colour, so a plate under the building shows the owner.
                var plate = Part(PrimitiveType.Cube, go.transform, new Vector3(0f, 0.02f, 0f),
                    new Vector3(size.x * 1.08f, 0.04f, size.z * 1.08f), teamMat);
                plate.name = "TeamPlate";
                plate.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
            else
            {
                Part(PrimitiveType.Cube, visual, new Vector3(0f, size.y * 0.35f, 0f), new Vector3(size.x, size.y * 0.7f, size.z), accent);
                Part(PrimitiveType.Cube, visual, new Vector3(0f, size.y * 0.72f, 0f), new Vector3(size.x * 0.8f, size.y * 0.25f, size.z * 0.8f), teamMat);
                Part(PrimitiveType.Cylinder, visual, new Vector3(0f, size.y * 0.95f, 0f), new Vector3(size.x * 0.35f, size.y * 0.12f, size.z * 0.35f), cfg.crystalMaterial);
                float px = size.x * 0.5f - 0.35f, pz = size.z * 0.5f - 0.35f;
                foreach (var c in new[] { new Vector2(px, pz), new Vector2(-px, pz), new Vector2(px, -pz), new Vector2(-px, -pz) })
                    Part(PrimitiveType.Cube, visual, new Vector3(c.x, size.y * 0.5f, c.y), new Vector3(0.7f, size.y, 0.7f), teamMat);
                // Doorway marks the front, where units come out.
                Part(PrimitiveType.Cube, visual, new Vector3(0f, size.y * 0.22f, size.z * 0.5f), new Vector3(size.x * 0.3f, size.y * 0.44f, 0.2f), teamMat);
            }

            var ring = Ring(go.transform, Mathf.Max(size.x, size.z) * 1.45f, cfg.SelectionMaterial(team));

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
    }
}
