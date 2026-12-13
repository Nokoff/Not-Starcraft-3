using UnityEngine;
using UnityEngine.AI;

namespace OpenSC3
{
    public enum UnitOrder { Idle, Move, AttackMove, Attack, Gather }

    /// <summary>A mobile unit: moves on the NavMesh, fights, and (for workers) gathers crystal.</summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class Unit : Entity
    {
        const float RepathInterval = 0.25f;
        const float ScanInterval = 0.25f;
        const float InteractReach = 0.9f;

        enum GatherPhase { ToNode, Harvesting, Returning }

        [SerializeField] UnitData data;
        [SerializeField] GameObject cargoVisual;

        NavMeshAgent agent;
        UnitOrder order;
        Vector3 orderPoint;
        Entity target;
        bool targetFromScan;
        float cooldown, scanTimer, repathTimer, lungeTimer;
        Vector3 lastDestination = new(float.MaxValue, 0f, 0f);
        Vector3 visualRest;

        ResourceNode node;
        Vector3 nodePosition;
        Building dropOff;
        int carried;
        GatherPhase phase;
        float harvestTimer;

        public UnitData Data => data;
        public UnitOrder Order => order;
        public Entity Target => target;
        public int Carried => carried;
        public bool IsWorker => data.canGather;
        public bool CanAttack => data.attackDamage > 0f;
        public bool IsHarvesting => order == UnitOrder.Gather && phase == GatherPhase.Harvesting;

        public override string DisplayName => data.displayName;
        public override float MaxHealth => data.maxHealth;
        public override int Armor => data.armor;
        public override float SightRange => data.sightRange;
        public override float BarHeight => data.bodyScale.y * 2f + 0.5f;

        public void Configure(UnitData unitData, int team, Transform visual, GameObject ring, GameObject cargo)
        {
            data = unitData;
            cargoVisual = cargo;
            SetupEntity(team, ring, visual);
        }

        protected override void Awake()
        {
            base.Awake();
            Radius = data.radius;
            agent = GetComponent<NavMeshAgent>();
            if (VisualRoot) visualRest = VisualRoot.localPosition;
            if (cargoVisual) cargoVisual.SetActive(false);
        }

        // ---------- Commands ----------

        public void CommandStop()
        {
            order = UnitOrder.Idle;
            target = null;
            Halt();
        }

        public void CommandMove(Vector3 point)
        {
            order = UnitOrder.Move;
            target = null;
            orderPoint = point;
            MoveTo(point, true);
        }

        public void CommandAttackMove(Vector3 point)
        {
            if (!CanAttack) { CommandMove(point); return; }
            order = UnitOrder.AttackMove;
            target = null;
            orderPoint = point;
            MoveTo(point, true);
        }

        public void CommandAttack(Entity enemy)
        {
            if (!enemy || enemy == this || !CanAttack) return;
            order = UnitOrder.Attack;
            target = enemy;
            targetFromScan = false;
            repathTimer = 0f;
        }

        public void CommandGather(ResourceNode resource)
        {
            if (!resource) return;
            if (!IsWorker) { CommandMove(resource.transform.position); return; }
            order = UnitOrder.Gather;
            target = null;
            node = resource;
            nodePosition = resource.transform.position;
            phase = carried > 0 ? GatherPhase.Returning : GatherPhase.ToNode;
            dropOff = null;
            repathTimer = 0f;
        }

        public void CommandReturnCargo(Building building)
        {
            if (!IsWorker || carried <= 0) { CommandMove(building.ClosestPoint(transform.position)); return; }
            order = UnitOrder.Gather;
            target = null;
            if (!node) nodePosition = transform.position;
            dropOff = building;
            phase = GatherPhase.Returning;
            repathTimer = 0f;
        }

        // ---------- Update ----------

        void Update()
        {
            if (!IsAlive) return;
            float dt = Time.deltaTime;
            cooldown -= dt;
            scanTimer -= dt;
            repathTimer -= dt;

            switch (order)
            {
                case UnitOrder.Idle:
                    if (HasValidTarget()) Engage();
                    else
                    {
                        if (target != null) { target = null; Halt(); }
                        TryScan();
                    }
                    break;

                case UnitOrder.Move:
                    if (Reached(orderPoint)) order = UnitOrder.Idle;
                    break;

                case UnitOrder.AttackMove:
                    if (HasValidTarget()) Engage();
                    else
                    {
                        if (target != null) { target = null; MoveTo(orderPoint, true); }
                        if (!TryScan() && Reached(orderPoint)) order = UnitOrder.Idle;
                    }
                    break;

                case UnitOrder.Attack:
                    if (HasValidTarget()) Engage();
                    else CommandStop();
                    break;

                case UnitOrder.Gather:
                    UpdateGather(dt);
                    break;
            }

            if (cargoVisual) cargoVisual.SetActive(carried > 0);
            AnimateLunge(dt);
        }

        bool HasValidTarget() => target && target.IsAlive;

        bool TryScan()
        {
            if (!data.autoAcquireTargets || !CanAttack || scanTimer > 0f) return false;
            scanTimer = ScanInterval;
            var enemy = FindNearestEnemy(SightRange);
            if (!enemy) return false;
            target = enemy;
            targetFromScan = true;
            repathTimer = 0f;
            return true;
        }

        Entity FindNearestEnemy(float range)
        {
            Entity best = null;
            float bestScore = float.MaxValue;
            foreach (var e in All)
            {
                if (e.Team == Team || !e.IsAlive) continue;
                float d = e.EdgeDistance(transform.position);
                if (d > range) continue;
                // Prefer units that can fight back over buildings.
                float score = d + (e is Building ? 6f : 0f);
                if (score < bestScore) { bestScore = score; best = e; }
            }
            return best;
        }

        void Engage()
        {
            float gap = target.EdgeDistance(transform.position) - Radius;
            if (targetFromScan && gap > SightRange * 1.5f)
            {
                target = null;
                if (order == UnitOrder.Idle) Halt();
                return;
            }

            if (gap > data.attackRange)
            {
                MoveTo(target.ClosestPoint(transform.position), false);
                return;
            }

            Halt();
            Face(target.transform.position);
            if (cooldown <= 0f)
            {
                Strike(target);
                cooldown = data.attackCooldown;
            }
        }

        void Strike(Entity victim)
        {
            if (data.IsRanged)
            {
                var cfg = GameManager.Instance ? GameManager.Instance.Config : null;
                var from = transform.position + Vector3.up * (data.bodyScale.y * 1.3f) + transform.forward * 0.4f;
                var to = victim.transform.position + Vector3.up * 0.8f;
                if (cfg) Effects.Tracer(from, to, cfg.tracerMaterial, Team == 0 ? new Color(1f, 0.95f, 0.6f) : new Color(1f, 0.55f, 0.4f));
            }
            else lungeTimer = 0.18f;

            victim.TakeDamage(data.attackDamage, this);
        }

        protected override void OnDamaged(Entity attacker)
        {
            RespondTo(attacker);
        }

        /// <summary>Idle fighters engage an attacker that hit them or a nearby ally.</summary>
        public void RespondTo(Entity attacker)
        {
            if (attacker && attacker.IsAlive && attacker.Team != Team && order == UnitOrder.Idle && !HasValidTarget()
                && CanAttack && data.autoAcquireTargets)
            {
                target = attacker;
                targetFromScan = true;
                repathTimer = 0f;
            }
        }

        void UpdateGather(float dt)
        {
            switch (phase)
            {
                case GatherPhase.ToNode:
                    if (!node || node.Depleted)
                    {
                        node = ResourceNode.FindNearest(nodePosition, 25f);
                        if (!node) { CommandStop(); return; }
                        nodePosition = node.transform.position;
                    }
                    if (node.EdgeDistance(transform.position) - Radius <= InteractReach)
                    {
                        Halt();
                        phase = GatherPhase.Harvesting;
                        harvestTimer = data.gatherTime;
                    }
                    else MoveTo(node.ClosestPoint(transform.position), false);
                    break;

                case GatherPhase.Harvesting:
                    if (!node) { phase = GatherPhase.ToNode; return; }
                    Face(node.transform.position);
                    harvestTimer -= dt;
                    if (harvestTimer <= 0f)
                    {
                        carried += node.Harvest(data.carryAmount);
                        dropOff = null;
                        phase = GatherPhase.Returning;
                    }
                    break;

                case GatherPhase.Returning:
                    if (carried <= 0) { phase = GatherPhase.ToNode; return; }
                    if (!dropOff || !dropOff.IsAlive) dropOff = Building.FindNearestDropOff(Team, transform.position);
                    if (!dropOff) { CommandStop(); return; }
                    if (dropOff.EdgeDistance(transform.position) - Radius <= InteractReach)
                    {
                        GameManager.Instance.AddCrystals(Team, carried);
                        carried = 0;
                        phase = GatherPhase.ToNode;
                        repathTimer = 0f;
                    }
                    else MoveTo(dropOff.ClosestPoint(transform.position), false);
                    break;
            }
        }

        // ---------- Movement helpers ----------

        void MoveTo(Vector3 point, bool force)
        {
            if (!agent || !agent.isOnNavMesh) return;
            if (!force && repathTimer > 0f && (point - lastDestination).sqrMagnitude < 0.25f) return;
            point = GameUtil.SnapToNavMesh(point, 4f);
            agent.isStopped = false;
            agent.SetDestination(point);
            lastDestination = point;
            repathTimer = RepathInterval;
        }

        void Halt()
        {
            if (!agent || !agent.isOnNavMesh) return;
            if (agent.hasPath || agent.pathPending) agent.ResetPath();
            agent.velocity = Vector3.zero;
            lastDestination = new Vector3(float.MaxValue, 0f, 0f);
        }

        bool Reached(Vector3 point)
        {
            if (!agent.isOnNavMesh) return true;
            if (agent.pathPending) return false;
            if (GameUtil.FlatDistance(transform.position, point) < 0.6f) return true;
            if (!agent.hasPath || agent.remainingDistance <= 0.4f) return true;
            // Crowded around the destination: good enough once nearly stopped.
            return agent.remainingDistance < 2f && agent.velocity.sqrMagnitude < 0.05f;
        }

        void Face(Vector3 point)
        {
            var dir = GameUtil.Flat(point - transform.position);
            if (dir.sqrMagnitude < 0.001f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 720f * Time.deltaTime);
        }

        void AnimateLunge(float dt)
        {
            if (!VisualRoot) return;
            if (lungeTimer > 0f)
            {
                lungeTimer -= dt;
                float k = Mathf.Sin(Mathf.Clamp01(1f - lungeTimer / 0.18f) * Mathf.PI);
                VisualRoot.localPosition = visualRest + Vector3.forward * (0.35f * k);
            }
            else if (IsHarvesting)
            {
                VisualRoot.localPosition = visualRest + Vector3.up * (Mathf.Abs(Mathf.Sin(Time.time * 9f)) * 0.08f);
            }
            else VisualRoot.localPosition = visualRest;
        }

        protected override void OnDied()
        {
            if (agent && agent.isOnNavMesh) agent.isStopped = true;
            if (agent) agent.enabled = false;
        }
    }
}
