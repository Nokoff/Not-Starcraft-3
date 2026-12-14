using System.Collections.Generic;
using UnityEngine;

namespace OpenSC3
{
    /// <summary>
    /// A simple computer opponent: keeps its workers mining, trains an army and sends it in
    /// growing waves at the player's base. Defends its base when attacked.
    /// </summary>
    public class EnemyAI : MonoBehaviour
    {
        [SerializeField] int team = 1;
        [SerializeField] int opponentTeam;

        float thinkTimer;
        float nextAttackTime;
        int waveSize;
        int armyPick;
        bool rallySet;
        readonly HashSet<Building> rallied = new();

        void Start()
        {
            var cfg = GameManager.Instance.Config;
            waveSize = Mathf.Max(2, cfg.enemyFirstWaveSize + MatchSettings.EnemyWaveBonus);
            nextAttackTime = cfg.enemyFirstAttackTime * MatchSettings.EnemyTiming;
        }

        void Update()
        {
            var gm = GameManager.Instance;
            if (!gm || gm.IsGameOver) return;
            thinkTimer -= Time.deltaTime;
            if (thinkTimer > 0f) return;
            thinkTimer = gm.Config.enemyThinkInterval;
            Think(gm);
        }

        void Think(GameManager gm)
        {
            var cfg = gm.Config;
            var main = gm.MainBuilding(team);
            if (!main) return;

            var workers = new List<Unit>();
            var army = new List<Unit>();
            foreach (var e in Entity.All)
                if (e is Unit u && u.Team == team && u.IsAlive) (u.IsWorker ? workers : army).Add(u);

            var enemyMain = gm.MainBuilding(opponentTeam);
            if (!rallySet)
            {
                rallied.Add(main);
                var dir = enemyMain ? GameUtil.Flat(enemyMain.transform.position - main.transform.position).normalized : main.transform.forward;
                main.SetRally(main.transform.position + dir * (main.Radius + 6f));
                rallySet = true;
            }

            // Economy: idle workers go back to mining.
            foreach (var w in workers)
            {
                if (w.Order != UnitOrder.Idle) continue;
                var drop = Building.FindNearestDropOff(team, w.transform.position);
                var node = ResourceNode.FindNearest(drop ? drop.transform.position : main.transform.position, 30f);
                if (!node) node = ResourceNode.FindNearest(w.transform.position, 200f);
                if (node) w.CommandGather(node);
            }

            // Construction: depots ahead of the cap, then a Barracks, a Foundry and a second Barracks.
            var buildings = new List<Building>();
            foreach (var e in Entity.All)
                if (e is Building b && b.Team == team && b.IsAlive) buildings.Add(b);
            var toward = enemyMain ? GameUtil.Flat(enemyMain.transform.position - main.transform.position).normalized : main.transform.forward;
            KeepFoundationsStaffed(buildings, workers);
            PlanConstruction(gm, main, buildings, workers, toward);

            // Production from every finished building.
            foreach (var b in buildings)
            {
                if (!b.IsConstructed || b.Data.trainable == null || b.Data.trainable.Length == 0 || b.Queue.Count >= 2) continue;
                if (rallied.Add(b) && b != main)
                    b.SetRally(main.transform.position + toward * (main.Radius + 6f));

                UnitData workerType = null;
                var armyTypes = new List<UnitData>();
                foreach (var t in b.Data.trainable)
                {
                    if (!t) continue;
                    if (t.canGather) workerType ??= t;
                    else armyTypes.Add(t);
                }

                int queuedWorkers = 0;
                foreach (var q in b.Queue) if (q.canGather) queuedWorkers++;

                if (workerType && workers.Count + queuedWorkers < cfg.enemyTargetWorkers)
                    b.TryQueue(workerType);
                else if (armyTypes.Count > 0)
                {
                    // Tech up over time: cheap units early, the big walkers later on.
                    float budget = 110f + gm.MatchTime * 0.9f;
                    var allowed = armyTypes.FindAll(t => t.cost <= budget);
                    if (allowed.Count == 0) allowed.Add(armyTypes[0]);
                    if (b.TryQueue(allowed[armyPick % allowed.Count]) == TrainResult.Ok) armyPick += 1 + Random.Range(0, 2);
                }
            }

            // Defence: answer anything hostile near home.
            Entity intruder = null;
            foreach (var e in Entity.All)
                if (e.Team == opponentTeam && e is Unit && e.IsAlive && e.EdgeDistance(main.transform.position) < 20f) { intruder = e; break; }
            if (intruder)
            {
                foreach (var u in army)
                    if (u.Order == UnitOrder.Idle || u.Order == UnitOrder.Move) u.CommandAttackMove(intruder.transform.position);
                return;
            }

            // Offence: send a wave once it is big enough.
            if (gm.MatchTime < nextAttackTime || !enemyMain) return;
            var ready = army.FindAll(u => u.Order == UnitOrder.Idle || u.Order == UnitOrder.Move);
            if (ready.Count < waveSize) return;
            foreach (var u in ready) u.CommandAttackMove(enemyMain.transform.position);
            waveSize += cfg.enemyWaveGrowth;
            nextAttackTime = gm.MatchTime + cfg.enemyTimeBetweenWaves * MatchSettings.EnemyTiming;
        }

        BuildingData FindBuildable(List<Unit> workers, BuildingVisual visual)
        {
            foreach (var w in workers)
                if (w.Data.buildable != null)
                    foreach (var t in w.Data.buildable)
                        if (t && t.visual == visual) return t;
            return null;
        }

        static int Count(List<Building> buildings, BuildingData type, bool includeUnfinished)
        {
            int n = 0;
            foreach (var b in buildings)
                if (b.Data == type && (includeUnfinished || b.IsConstructed)) n++;
            return n;
        }

        static bool AnyUnfinished(List<Building> buildings, BuildingData type)
        {
            foreach (var b in buildings)
                if (b.Data == type && !b.IsConstructed) return true;
            return false;
        }

        void PlanConstruction(GameManager gm, Building main, List<Building> buildings, List<Unit> workers, Vector3 toward)
        {
            if (workers.Count < 3) return;
            var depot = FindBuildable(workers, BuildingVisual.Depot);
            var barracks = FindBuildable(workers, BuildingVisual.Barracks);
            var foundry = FindBuildable(workers, BuildingVisual.Foundry);
            float t = gm.MatchTime;

            int queued = 0;
            foreach (var b in buildings) queued += b.QueuedSupply();
            int headroom = gm.SupplyCap(team) - gm.SupplyUsed(team) - queued;
            int pendingDepots = 0;
            foreach (var b in buildings) if (b.Data == depot && !b.IsConstructed) pendingDepots++;
            int want = gm.SupplyCap(team) >= gm.Config.maxSupply ? 0 : headroom < 4 ? 2 : headroom < 8 ? 1 : 0;
            if (depot && pendingDepots < want) { TryBuild(gm, depot, main, workers, toward); return; }

            if (barracks && t > 40f && Count(buildings, barracks, true) == 0) { TryBuild(gm, barracks, main, workers, toward); return; }
            if (foundry && t > 170f && Count(buildings, foundry, true) == 0 && Building.HasCompleted(team, barracks))
            { TryBuild(gm, foundry, main, workers, toward); return; }
            if (barracks && t > 260f && Count(buildings, barracks, true) == 1 && gm.Crystals(team) > 300 && !AnyUnfinished(buildings, barracks))
            { TryBuild(gm, barracks, main, workers, toward); return; }

            // Expand to the closest free base once the army is going, then again later.
            var hall = FindBuildable(workers, BuildingVisual.Hall);
            int halls = Count(buildings, hall, true);
            if (hall && !AnyUnfinished(buildings, hall) && ((t > 300f && halls < 2) || (t > 600f && halls < 3)))
                TryExpand(hall, main, workers);
        }

        void TryExpand(BuildingData hall, Building main, List<Unit> workers)
        {
            if (Construction.CanAfford(hall, team) != PlaceResult.Ok) return;
            ExpansionSite pick = null;
            float best = float.MaxValue;
            foreach (var s in ExpansionSite.All)
            {
                if (s.Taken) continue;
                float d = GameUtil.FlatDistance(s.transform.position, main.transform.position);
                if (d < best) { best = d; pick = s; }
            }
            if (!pick) return;
            var site = Construction.Snap(pick.transform.position);
            if (Construction.CheckSite(hall, site, Quaternion.identity, team) != PlaceResult.Ok
                && !Construction.FindSite(hall, team, pick.transform.position, main.transform.position, out site)) return;
            Unit builder = null;
            best = float.MaxValue;
            foreach (var w in workers)
            {
                if (w.Order == UnitOrder.Build) continue;
                float d = GameUtil.FlatDistance(w.transform.position, site) + (w.Carried > 0 ? 15f : 0f);
                if (d < best) { best = d; builder = w; }
            }
            if (builder) Construction.PlaceFoundation(hall, team, site, Quaternion.identity, builder, out _);
        }

        void TryBuild(GameManager gm, BuildingData type, Building main, List<Unit> workers, Vector3 toward)
        {
            if (Construction.CanAfford(type, team) != PlaceResult.Ok) return;
            if (!Construction.FindSite(type, team, main.transform.position, main.transform.position + toward * 10f, out var site)) return;
            Unit builder = null;
            float best = float.MaxValue;
            foreach (var w in workers)
            {
                if (w.Order == UnitOrder.Build) continue;
                float d = GameUtil.FlatDistance(w.transform.position, site) + (w.Carried > 0 ? 15f : 0f);
                if (d < best) { best = d; builder = w; }
            }
            if (builder) Construction.PlaceFoundation(type, team, site, Quaternion.identity, builder, out _);
        }

        /// <summary>Send a new worker to any foundation whose builder died or wandered off.</summary>
        void KeepFoundationsStaffed(List<Building> buildings, List<Unit> workers)
        {
            foreach (var b in buildings)
            {
                if (b.IsConstructed) continue;
                bool staffed = false;
                foreach (var w in workers) if (w.BuildSite == b) { staffed = true; break; }
                if (staffed) continue;
                Unit pick = null;
                float best = float.MaxValue;
                foreach (var w in workers)
                {
                    if (w.Order == UnitOrder.Build) continue;
                    float d = GameUtil.FlatDistance(w.transform.position, b.transform.position);
                    if (d < best) { best = d; pick = w; }
                }
                if (pick) pick.CommandBuild(b);
            }
        }
    }
}
