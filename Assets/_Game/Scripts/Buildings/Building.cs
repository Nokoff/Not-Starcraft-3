using System.Collections.Generic;
using UnityEngine;

namespace OpenSC3
{
    public enum TrainResult { Ok, NotTrainable, QueueFull, NotEnoughCrystal, NotEnoughSupply }

    /// <summary>A static structure: provides supply, accepts resources and trains units.</summary>
    public class Building : Entity
    {
        [SerializeField] BuildingData data;
        [SerializeField] bool constructed = true;

        const float StartHealthFraction = 0.1f;
        float buildProgress; // seconds of work done
        float buildPuffTimer;
        Vector3 visualScale = Vector3.one;

        readonly List<UnitData> queue = new();
        int supplyUpgrades;
        float upgradeProgress = -1f;
        float progress;
        Vector3 rallyPoint;
        bool hasRally;

        public BuildingData Data => data;
        public bool IsConstructed => constructed;
        /// <summary>Set once the player has seen this building; it then stays shown through the fog.</summary>
        public bool SpottedByPlayer { get; set; }
        public float BuildProgress01 => constructed ? 1f : Mathf.Clamp01(buildProgress / Mathf.Max(0.1f, data.buildTime));
        public IReadOnlyList<UnitData> Queue => queue;
        public float Progress01 => queue.Count > 0 ? Mathf.Clamp01(progress / queue[0].trainTime) : 0f;
        public bool HasRally => hasRally;
        public Vector3 RallyPoint => rallyPoint;

        public override string DisplayName => data.displayName;
        public override float MaxHealth => data.maxHealth;
        public override int Armor => data.armor;
        public override float SightRange => data.sightRange;
        public override float BarHeight => data.size.y + 0.8f;

        public void Configure(BuildingData buildingData, int team, Transform visual, GameObject ring)
        {
            data = buildingData;
            SetupEntity(team, ring, visual);
        }

        protected override void Awake()
        {
            base.Awake();
            Radius = Mathf.Max(data.size.x, data.size.z) * 0.5f;
            if (VisualRoot) visualScale = VisualRoot.localScale;
        }

        // ---------- Construction ----------

        /// <summary>Turn a freshly created building into a foundation that workers must finish.</summary>
        public void BeginConstruction()
        {
            constructed = false;
            buildProgress = 0f;
            SetHealth(MaxHealth * StartHealthFraction);
            UpdateConstructionVisual();
        }

        /// <summary>A worker adds <paramref name="seconds"/> of work. Returns true when this finishes it.</summary>
        public bool AddConstructionWork(float seconds, Vector3 workerPosition)
        {
            if (constructed || !IsAlive) return false;
            buildProgress += seconds;
            // Health rises with progress, keeping any damage taken.
            Heal(MaxHealth * (1f - StartHealthFraction) * seconds / Mathf.Max(0.1f, data.buildTime));

            buildPuffTimer -= seconds;
            if (buildPuffTimer <= 0f)
            {
                buildPuffTimer = 0.35f;
                var p = ClosestPoint(workerPosition) + Vector3.up * Random.Range(0.3f, data.size.y * BuildProgress01 + 0.3f);
                Effects.Burst(p, new Color(1f, 0.85f, 0.45f), 3, 2.5f, 0.08f, 0.3f);
                SoundFX.PlayAt(Sfx.Melee, p, 0.25f);
            }

            UpdateConstructionVisual();
            if (buildProgress < data.buildTime) return false;

            constructed = true;
            UpdateConstructionVisual();
            Effects.Burst(transform.position + Vector3.up * data.size.y * 0.5f, new Color(0.6f, 0.9f, 1f), 24, 4f, 0.2f, 0.7f);
            if (Team == GameManager.Instance.PlayerTeam) SoundFX.Play(Sfx.Ready, 0.8f);
            return true;
        }

        /// <summary>Cancel an unfinished building and refund most of its cost.</summary>
        public void CancelConstruction()
        {
            if (constructed || !IsAlive) return;
            GameManager.Instance.AddCrystals(Team, Mathf.RoundToInt(data.cost * 0.75f));
            Die();
        }

        void UpdateConstructionVisual()
        {
            if (!VisualRoot) return;
            // Rises out of the ground as it is built.
            float k = constructed ? 1f : Mathf.Lerp(0.15f, 1f, BuildProgress01);
            VisualRoot.localScale = new Vector3(visualScale.x, visualScale.y * k, visualScale.z);
        }

        public bool CanTrain(UnitData unit) => constructed && unit && data.trainable != null && System.Array.IndexOf(data.trainable, unit) >= 0;

        /// <summary>Supply this building gives, including finished expansions. Foundations give none.</summary>
        public int SupplyProvided => constructed ? data.supplyProvided + supplyUpgrades * data.supplyUpgradeAmount : 0;
        public bool IsUpgradingSupply => upgradeProgress >= 0f;
        public float UpgradeProgress01 => IsUpgradingSupply ? Mathf.Clamp01(upgradeProgress / data.supplyUpgradeTime) : 0f;
        public bool CanUpgradeSupply => constructed && data.maxSupplyUpgrades > 0 && supplyUpgrades < data.maxSupplyUpgrades && !IsUpgradingSupply;
        public int SupplyUpgradesDone => supplyUpgrades;

        public TrainResult TryUpgradeSupply()
        {
            if (!IsAlive || !CanUpgradeSupply) return TrainResult.QueueFull;
            if (!GameManager.Instance.TrySpend(Team, data.supplyUpgradeCost)) return TrainResult.NotEnoughCrystal;
            upgradeProgress = 0f;
            return TrainResult.Ok;
        }

        public int QueuedSupply()
        {
            int s = 0;
            foreach (var u in queue) s += u.supply;
            return s;
        }

        public TrainResult TryQueue(UnitData unit)
        {
            var gm = GameManager.Instance;
            if (!IsAlive || !CanTrain(unit)) return TrainResult.NotTrainable;
            if (queue.Count >= data.maxQueue) return TrainResult.QueueFull;
            if (gm.SupplyUsed(Team) + unit.supply > gm.SupplyCap(Team)) return TrainResult.NotEnoughSupply;
            if (!gm.TrySpend(Team, unit.cost)) return TrainResult.NotEnoughCrystal;
            queue.Add(unit);
            return TrainResult.Ok;
        }

        public void CancelLast()
        {
            if (queue.Count == 0) return;
            var unit = queue[^1];
            queue.RemoveAt(queue.Count - 1);
            if (queue.Count == 0) progress = 0f;
            GameManager.Instance.AddCrystals(Team, unit.cost);
        }

        public void SetRally(Vector3 point)
        {
            rallyPoint = point;
            hasRally = true;
        }

        float smokeTimer;

        /// <summary>Damaged buildings smoke, and burn when badly hurt.</summary>
        void DamageEffects()
        {
            float k = Health / MaxHealth;
            if (k > 0.6f || HiddenByFog) return;
            smokeTimer -= Time.deltaTime;
            if (smokeTimer > 0f) return;
            smokeTimer = Mathf.Lerp(0.05f, 0.25f, k / 0.6f);
            var half = data.size * 0.4f;
            var p = transform.position + new Vector3(Random.Range(-half.x, half.x), data.size.y * Random.Range(0.6f, 1f), Random.Range(-half.z, half.z));
            Effects.Smoke(p, new Color(0.16f, 0.15f, 0.14f, 0.9f), 2, 2.4f, 2.8f);
            if (k < 0.3f) Effects.Smoke(p, new Color(1f, 0.55f, 0.2f, 1f), 2, 1.1f, 0.6f);
        }

        void Update()
        {
            if (IsAlive && constructed) DamageEffects();
            if (!IsAlive || !constructed) return;
            if (GameManager.Instance && GameManager.Instance.IsGameOver) return;
            if (IsUpgradingSupply)
            {
                upgradeProgress += Time.deltaTime;
                if (upgradeProgress >= data.supplyUpgradeTime)
                {
                    upgradeProgress = -1f;
                    supplyUpgrades++;
                    if (Team == GameManager.Instance.PlayerTeam) SoundFX.Play(Sfx.Ready, 0.6f);
                }
            }
            if (queue.Count == 0) return;
            progress += Time.deltaTime;
            if (progress < queue[0].trainTime) return;

            var unit = queue[0];
            queue.RemoveAt(0);
            progress = 0f;
            Spawn(unit);
        }

        Unit Spawn(UnitData unitData)
        {
            var exitDir = hasRally ? GameUtil.Flat(rallyPoint - transform.position) : transform.forward;
            if (exitDir.sqrMagnitude < 0.01f) exitDir = transform.forward;
            exitDir.Normalize();
            var spawnPos = transform.position + exitDir * (Radius + unitData.radius + 0.6f);
            var unit = EntityFactory.SpawnUnit(unitData, Team, spawnPos, Quaternion.LookRotation(exitDir), GameManager.Instance.Config);
            GameManager.Instance.ReportTrained(Team);
            if (Team == GameManager.Instance.PlayerTeam) SoundFX.Play(Sfx.Ready, 0.6f);
            Effects.Burst(spawnPos + Vector3.up * 0.3f, new Color(0.6f, 0.9f, 1f), 10, 2f, 0.15f, 0.5f, 0.2f);
            if (hasRally)
            {
                var n = unit.IsWorker ? ResourceNode.FindNearest(rallyPoint, 2.5f) : null;
                if (n) unit.CommandGather(n);
                else unit.CommandMove(rallyPoint);
            }
            else unit.CommandMove(spawnPos + exitDir * 2f);
            return unit;
        }

        public override float EdgeDistance(Vector3 from) =>
            GameUtil.FlatDistance(ClosestPoint(from), from);

        public override Vector3 ClosestPoint(Vector3 from)
        {
            var local = transform.InverseTransformPoint(from);
            var half = data.size * 0.5f;
            local.x = Mathf.Clamp(local.x, -half.x, half.x);
            local.z = Mathf.Clamp(local.z, -half.z, half.z);
            local.y = 0f;
            return transform.TransformPoint(local);
        }

        protected override void OnDied()
        {
            // Refund anything still queued, so a lost building doesn't also eat the crystal.
            if (GameManager.Instance)
                foreach (var u in queue) GameManager.Instance.AddCrystals(Team, u.cost);
            queue.Clear();
            if (GameManager.Instance) GameManager.Instance.NotifyBuildingDestroyed(this);
        }

        /// <summary>True when the team owns a finished building of this type.</summary>
        public static bool HasCompleted(int team, BuildingData type)
        {
            if (!type) return true;
            foreach (var e in All)
                if (e is Building b && b.Team == team && b.IsAlive && b.constructed && b.data == type) return true;
            return false;
        }

        public static Building FindNearestDropOff(int team, Vector3 point)
        {
            Building best = null;
            float bestDist = float.MaxValue;
            foreach (var e in All)
            {
                if (e is not Building b || b.Team != team || !b.IsAlive || !b.data.isDropOff || !b.constructed) continue;
                float d = b.EdgeDistance(point);
                if (d < bestDist) { bestDist = d; best = b; }
            }
            return best;
        }
    }
}
