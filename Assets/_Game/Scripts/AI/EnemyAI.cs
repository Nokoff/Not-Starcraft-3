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

        void Start()
        {
            var cfg = GameManager.Instance.Config;
            waveSize = cfg.enemyFirstWaveSize;
            nextAttackTime = cfg.enemyFirstAttackTime;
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
                var toward = enemyMain ? GameUtil.Flat(enemyMain.transform.position - main.transform.position).normalized : main.transform.forward;
                main.SetRally(main.transform.position + toward * (main.Radius + 6f));
                rallySet = true;
            }

            // Economy: idle workers go back to mining.
            foreach (var w in workers)
            {
                if (w.Order != UnitOrder.Idle) continue;
                var node = ResourceNode.FindNearest(main.transform.position, 30f) ?? ResourceNode.FindNearest(w.transform.position, 200f);
                if (node) w.CommandGather(node);
            }

            // Expand supply before it blocks production.
            if (main.CanUpgradeSupply && gm.SupplyCap(team) - gm.SupplyUsed(team) < 8 && gm.SupplyCap(team) < cfg.maxSupply)
                main.TryUpgradeSupply();

            // Production.
            if (main.Queue.Count < 2 && main.Data.trainable != null)
            {
                UnitData workerType = null;
                var armyTypes = new List<UnitData>();
                foreach (var t in main.Data.trainable)
                {
                    if (!t) continue;
                    if (t.canGather) workerType ??= t;
                    else armyTypes.Add(t);
                }

                int queuedWorkers = 0;
                foreach (var q in main.Queue) if (q.canGather) queuedWorkers++;

                if (workerType && workers.Count + queuedWorkers < cfg.enemyTargetWorkers)
                    main.TryQueue(workerType);
                else if (armyTypes.Count > 0)
                {
                    // Tech up over time: cheap units early, the big walkers later on.
                    float budget = 110f + gm.MatchTime * 0.9f;
                    var allowed = armyTypes.FindAll(t => t.cost <= budget);
                    if (allowed.Count == 0) allowed.Add(armyTypes[0]);
                    if (main.TryQueue(allowed[armyPick % allowed.Count]) == TrainResult.Ok) armyPick += 1 + Random.Range(0, 2);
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
            nextAttackTime = gm.MatchTime + cfg.enemyTimeBetweenWaves;
        }
    }
}
