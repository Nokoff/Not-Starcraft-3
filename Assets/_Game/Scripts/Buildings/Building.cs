using System.Collections.Generic;
using UnityEngine;

namespace OpenSC3
{
    public enum TrainResult { Ok, NotTrainable, QueueFull, NotEnoughCrystal, NotEnoughSupply }

    /// <summary>A static structure: provides supply, accepts resources and trains units.</summary>
    public class Building : Entity
    {
        [SerializeField] BuildingData data;

        readonly List<UnitData> queue = new();
        int supplyUpgrades;
        float upgradeProgress = -1f;
        float progress;
        Vector3 rallyPoint;
        bool hasRally;

        public BuildingData Data => data;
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
        }

        public bool CanTrain(UnitData unit) => unit && data.trainable != null && System.Array.IndexOf(data.trainable, unit) >= 0;

        /// <summary>Supply this building gives, including finished expansions.</summary>
        public int SupplyProvided => data.supplyProvided + supplyUpgrades * data.supplyUpgradeAmount;
        public bool IsUpgradingSupply => upgradeProgress >= 0f;
        public float UpgradeProgress01 => IsUpgradingSupply ? Mathf.Clamp01(upgradeProgress / data.supplyUpgradeTime) : 0f;
        public bool CanUpgradeSupply => data.maxSupplyUpgrades > 0 && supplyUpgrades < data.maxSupplyUpgrades && !IsUpgradingSupply;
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

        void Update()
        {
            if (!IsAlive) return;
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
            queue.Clear();
            if (GameManager.Instance) GameManager.Instance.NotifyBuildingDestroyed(this);
        }

        public static Building FindNearestDropOff(int team, Vector3 point)
        {
            Building best = null;
            float bestDist = float.MaxValue;
            foreach (var e in All)
            {
                if (e is not Building b || b.Team != team || !b.IsAlive || !b.data.isDropOff) continue;
                float d = b.EdgeDistance(point);
                if (d < bestDist) { bestDist = d; best = b; }
            }
            return best;
        }
    }
}
