using UnityEngine;
using UnityEngine.AI;

namespace OpenSC3
{
    public enum UnitOrder { Idle, Move, AttackMove, Attack, Gather, Build }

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
        [SerializeField] float visualHeight = 1.2f;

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
        Building buildSite;
        ResourceNode resumeNode;
        float walkPhase;
        float idleSeed;
        Vector3 visualScale = Vector3.one;
        /// <summary>Set when the model is rigged: it then plays idle, walk, work and attack clips.</summary>
        Animator animator;
        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int WalkSpeedId = Animator.StringToHash("WalkSpeed");
        static readonly int WorkId = Animator.StringToHash("Work");
        static readonly int AttackId = Animator.StringToHash("Attack");

        public UnitData Data => data;
        public UnitOrder Order => order;
        public Entity Target => target;
        public int Carried => carried;
        public bool IsWorker => data.canGather;
        public bool CanAttack => data.attackDamage > 0f;
        public bool IsHarvesting => order == UnitOrder.Gather && phase == GatherPhase.Harvesting;
        /// <summary>The deposit this worker is mining, if it is on a gather order.</summary>
        public ResourceNode GatherNode => order == UnitOrder.Gather ? node : null;

        public override string DisplayName => data.displayName;
        public override float MaxHealth => data.maxHealth;
        public override int Armor => data.armor;
        public override float SightRange => data.sightRange;
        public override float BarHeight => visualHeight + 0.45f;
        public override Vector3 Center => transform.position + Vector3.up * (visualHeight * 0.55f);

        public void Configure(UnitData unitData, int team, Transform visual, GameObject ring, GameObject cargo, float height)
        {
            data = unitData;
            cargoVisual = cargo;
            visualHeight = height;
            SetupEntity(team, ring, visual);
        }

        protected override void Awake()
        {
            base.Awake();
            Radius = data.radius;
            agent = GetComponent<NavMeshAgent>();
            if (VisualRoot) { visualRest = VisualRoot.localPosition; visualScale = VisualRoot.localScale; }
            animator = GetComponentInChildren<Animator>();
            if (animator && !animator.runtimeAnimatorController) animator = null;
            if (animator) animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            idleSeed = Random.value * 10f;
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
            order = UnitOrder.Idle; // so this worker doesn't count against its own pick
            resource = ResourceNode.Assign(this, resource);
            order = UnitOrder.Gather;
            target = null;
            node = resource;
            nodePosition = resource.transform.position;
            phase = carried > 0 ? GatherPhase.Returning : GatherPhase.ToNode;
            dropOff = null;
            repathTimer = 0f;
        }

        /// <summary>Walk to an unfinished building and work on it; go back to mining afterwards.</summary>
        public void CommandBuild(Building site)
        {
            if (!site || site.IsConstructed || site.Team != Team || !data.canGather) return;
            resumeNode = order == UnitOrder.Gather ? node : null;
            order = UnitOrder.Build;
            buildSite = site;
            target = null;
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

                case UnitOrder.Build:
                    UpdateBuild(dt);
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
            if (animator) animator.SetTrigger(AttackId);
            var impact = victim.ClosestPoint(transform.position) + Vector3.up * Mathf.Min(victim.BarHeight * 0.45f, 2.5f);
            if (data.IsRanged)
            {
                var cfg = GameManager.Instance ? GameManager.Instance.Config : null;
                var from = transform.position + Vector3.up * (visualHeight * 0.65f) + transform.forward * (Radius + 0.2f);
                var color = Team == 0 ? new Color(1f, 0.95f, 0.6f) : new Color(1f, 0.6f, 0.45f);
                recoilTimer = IsHeavy ? 0.3f : 0.15f;
                Effects.Flash(from, color, 0.5f + Radius * 0.3f, 0.06f);
                SoundFX.PlayAt(Sfx.Shot, transform.position, 0.5f + Radius * 0.2f);
                switch (data.attackStyle)
                {
                    case AttackStyle.Shell:
                        Projectile.Launch(this, victim, from, impact, data.attackDamage, data.splashRadius, color);
                        Effects.Burst(from, new Color(0.55f, 0.53f, 0.5f), 8, 1.5f, 0.7f, 0.6f);
                        return; // damage lands with the shell
                    case AttackStyle.Beam:
                        var beam = Team == 0 ? new Color(0.55f, 0.85f, 1f) : new Color(1f, 0.45f, 0.75f);
                        if (cfg) Effects.Tracer(from, impact, cfg.tracerMaterial, beam, 0.35f, 0.45f);
                        if (cfg) Effects.Tracer(from, impact, cfg.tracerMaterial, Color.white, 0.2f, 0.14f);
                        Effects.Flash(impact, beam, 1.4f, 0.2f);
                        Effects.Burst(impact, beam, 12, 3f, 0.4f, 0.4f);
                        break;
                    default:
                        if (cfg) Effects.Tracer(from, impact, cfg.tracerMaterial, color);
                        break;
                }
            }
            else
            {
                lungeTimer = 0.18f;
                SoundFX.PlayAt(Sfx.Melee, transform.position, 0.6f);
            }

            Effects.Hit(impact, data.IsRanged);
            victim.TakeDamage(data.attackDamage, this);
        }

        protected override void OnDamaged(Entity attacker)
        {
            flinchTimer = 0.15f;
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

        public Building BuildSite => order == UnitOrder.Build ? buildSite : null;
        bool IsBuilding => order == UnitOrder.Build && buildSite && buildSite.EdgeDistance(transform.position) - Radius <= InteractReach;

        void UpdateBuild(float dt)
        {
            if (!buildSite || !buildSite.IsAlive || buildSite.IsConstructed)
            {
                FinishBuilding();
                return;
            }
            if (buildSite.EdgeDistance(transform.position) - Radius > InteractReach)
            {
                MoveTo(buildSite.ClosestPoint(transform.position), false);
                return;
            }
            Halt();
            Face(buildSite.transform.position);
            if (buildSite.AddConstructionWork(dt, transform.position)) FinishBuilding();
        }

        void FinishBuilding()
        {
            buildSite = null;
            var next = resumeNode ? resumeNode : ResourceNode.FindNearest(transform.position, 18f);
            resumeNode = null;
            if (next) CommandGather(next);
            else CommandStop();
        }

        void UpdateGather(float dt)
        {
            switch (phase)
            {
                case GatherPhase.ToNode:
                    if (!node || node.Depleted)
                    {
                        node = null;
                        node = ResourceNode.Assign(this, ResourceNode.FindNearest(nodePosition, 25f));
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
                        var nodePos = node.transform.position;
                        carried += node.Harvest(data.carryAmount);
                        Effects.Burst(nodePos + Vector3.up * 0.8f, new Color(0.45f, 0.95f, 1f), 4, 2.5f, 0.1f, 0.35f);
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
                        GameManager.Instance.DepositCrystals(Team, carried, transform.position);
                        carried = 0;
                        var next = ResourceNode.Vary(this, node);
                        if (next != node) { node = next; nodePosition = next.transform.position; }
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

        // Motion for unrigged models: footfalls, lean into turns, recoil, flinch and a spawn pop.
        float recoilTimer, flinchTimer, spawnTimer = 0.35f, bank, lastYaw;
        bool footDown;
        protected override bool Topples => true;

        bool IsHeavy => Radius >= 1f;

        // ---------- Mining drill ----------

        Transform drill, drillBit;
        float drillOut, sparkTimer, drillSoundTimer;

        /// <summary>A drill that extends from the worker's front while it mines, spins, throws sparks and grinds.</summary>
        void UpdateDrill(float dt)
        {
            if (!IsWorker) return;
            bool on = IsHarvesting;
            drillOut = Mathf.MoveTowards(drillOut, on ? 1f : 0f, dt * 5f);
            if (!drill && drillOut <= 0f) return;
            if (!drill) BuildDrill();
            drill.gameObject.SetActive(drillOut > 0.01f && !HiddenByFog);
            if (drillOut <= 0.01f) return;

            float h = Mathf.Max(0.5f, visualHeight);
            drill.localPosition = new Vector3(0f, h * 0.38f, Radius + 0.05f + 0.4f * drillOut);
            drill.localScale = Vector3.one * (drillOut * 1.7f);
            drillBit.localRotation *= Quaternion.Euler(0f, 1500f * dt, 0f);

            if (!on || !node || HiddenByFog) return;
            var tip = drill.position + transform.forward * 0.5f;
            sparkTimer -= dt;
            if (sparkTimer <= 0f)
            {
                sparkTimer = Random.Range(0.05f, 0.12f);
                Effects.Burst(tip, Random.value < 0.5f ? new Color(0.55f, 0.95f, 1f) : new Color(1f, 0.95f, 0.75f), 3, 4f, 0.07f, 0.28f, 0.3f);
                if (Random.value < 0.2f) Effects.Smoke(tip, new Color(0.6f, 0.75f, 0.8f, 0.35f), 1, 0.45f, 0.8f);
            }
            drillSoundTimer -= dt;
            if (drillSoundTimer <= 0f)
            {
                drillSoundTimer = 0.38f;
                SoundFX.PlayAt(Sfx.Drill, transform.position, 0.16f);
            }
        }

        void BuildDrill()
        {
            var cfg = GameManager.Instance ? GameManager.Instance.Config : null;
            drill = new GameObject("Drill").transform;
            drill.SetParent(transform, false);
            // Shaft along local +Z, with a spinning bit that narrows to a point.
            var housing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            GameUtil.RemoveCollider(housing);
            housing.transform.SetParent(drill, false);
            housing.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            housing.transform.localScale = new Vector3(0.16f, 0.12f, 0.16f);
            if (cfg && cfg.accentMaterial) housing.GetComponent<Renderer>().sharedMaterial = cfg.accentMaterial;

            drillBit = new GameObject("Bit").transform;
            drillBit.SetParent(drill, false);
            drillBit.localPosition = new Vector3(0f, 0f, 0.14f);
            drillBit.localRotation = Quaternion.Euler(90f, 0f, 0f);
            for (int i = 0; i < 3; i++)
            {
                var seg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                GameUtil.RemoveCollider(seg);
                seg.transform.SetParent(drillBit, false);
                float w = 0.12f - i * 0.035f;
                seg.transform.localPosition = new Vector3(0f, 0.04f + i * 0.07f, 0f);
                seg.transform.localScale = new Vector3(w, 0.04f, w);
                seg.transform.localRotation = Quaternion.Euler(0f, i * 30f, 0f);
                var r = seg.GetComponent<Renderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (cfg) r.sharedMaterial = i == 2 && cfg.crystalMaterial ? cfg.crystalMaterial : cfg.tracerMaterial;
            }
        }

        void AnimateLunge(float dt)
        {
            if (!VisualRoot) return;
            float speed = agent && agent.enabled ? agent.velocity.magnitude : 0f;
            float moving = Mathf.Clamp01(speed / Mathf.Max(0.1f, data.moveSpeed));
            if (animator)
            {
                animator.SetFloat(SpeedId, moving);
                // The walk clip covers about 1.6 m per second at this size; speed it up to match the unit.
                animator.SetFloat(WalkSpeedId, Mathf.Clamp(speed / Mathf.Max(0.5f, visualHeight * 1.3f), 0.6f, 2.6f));
                animator.SetBool(WorkId, IsHarvesting || IsBuilding);
            }
            // Big walkers take slower, heavier strides.
            float cadence = IsHeavy ? 3.2f : 6f;
            walkPhase += dt * speed * (cadence / Mathf.Max(0.6f, Radius * 2.2f));
            float stride = Mathf.Clamp(visualHeight * 0.035f, 0.03f, 0.14f);

            float step = Mathf.Abs(Mathf.Sin(walkPhase));
            // Heavy units drop hard onto each foot instead of bouncing.
            float lift = IsHeavy ? Mathf.Pow(step, 0.6f) : step;
            // Rigged models animate their own gait; keep only the whole-body reactions for them.
            float proc = animator ? 0f : 1f;
            var offset = Vector3.up * (lift * stride * moving * proc);
            float lean = moving * (IsHeavy ? 3f : 6f) * (animator ? 0.4f : 1f);
            float sway = Mathf.Sin(walkPhase) * (IsHeavy ? 4f : 2.5f) * moving * proc;
            float yaw = Mathf.Sin(walkPhase) * (IsHeavy ? 3f : 0f) * moving * proc;

            // Footfalls: dust under heavy walkers.
            bool down = step < 0.15f && moving > 0.3f;
            if (down && !footDown && IsHeavy && !HiddenByFog)
                Effects.Smoke(transform.position + transform.right * (Mathf.Sin(walkPhase * 0.5f) > 0 ? Radius * 0.5f : -Radius * 0.5f),
                    new Color(0.55f, 0.5f, 0.42f, 0.5f), 2, 0.7f, 0.8f);
            footDown = down;

            // Bank into turns.
            float yawNow = transform.eulerAngles.y;
            float turnRate = dt > 0f ? Mathf.DeltaAngle(lastYaw, yawNow) / dt : 0f;
            lastYaw = yawNow;
            bank = Mathf.Lerp(bank, Mathf.Clamp(-turnRate * 0.04f, -8f, 8f) * moving, 1f - Mathf.Exp(-8f * dt));
            sway += bank;

            if (animator) { lungeTimer = 0f; }
            else if (lungeTimer > 0f)
            {
                lungeTimer -= dt;
                float k = Mathf.Sin(Mathf.Clamp01(1f - lungeTimer / 0.18f) * Mathf.PI);
                offset += Vector3.forward * (0.35f * k);
                lean += 10f * k;
            }
            else if (IsHarvesting)
            {
                // Drilling: braced forward, shaking with the bit.
                float t = Time.time + idleSeed;
                offset += new Vector3(Mathf.Sin(t * 57f), Mathf.Sin(t * 43f), 0f) * 0.012f + Vector3.forward * 0.06f;
                lean += 14f + Mathf.Sin(t * 61f) * 1.2f;
                sway += Mathf.Sin(t * 47f) * 1.5f;
            }
            else if (IsBuilding)
            {
                offset += Vector3.up * (Mathf.Abs(Mathf.Sin(Time.time * 9f)) * 0.08f);
                lean += Mathf.Abs(Mathf.Sin(Time.time * 9f)) * 8f;
            }
            else if (moving < 0.05f)
            {
                // Idle: a slow breathing bob and a look around, offset per unit so a group doesn't move in lockstep.
                offset += Vector3.up * (Mathf.Sin(Time.time * 1.6f + idleSeed) * stride * 0.25f);
                yaw += Mathf.Sin(Time.time * 0.35f + idleSeed * 3f) * (IsHeavy ? 4f : 7f);
            }

            if (recoilTimer > 0f)
            {
                recoilTimer -= dt;
                float k = Mathf.Clamp01(recoilTimer / (IsHeavy ? 0.3f : 0.15f));
                k *= k;
                offset += Vector3.back * ((IsHeavy ? 0.3f : 0.12f) * k);
                lean -= (IsHeavy ? 7f : 5f) * k;
            }
            if (flinchTimer > 0f)
            {
                flinchTimer -= dt;
                float k = Mathf.Clamp01(flinchTimer / 0.15f);
                lean -= 6f * k;
                sway += Mathf.Sin(Time.time * 60f) * 3f * k;
            }

            float scale = 1f;
            if (spawnTimer > 0f)
            {
                spawnTimer -= dt;
                float k = 1f - Mathf.Clamp01(spawnTimer / 0.35f);
                // Ease out with a small overshoot.
                scale = 1f + Mathf.Sin(k * Mathf.PI) * 0.12f - (1f - k) * (1f - k) * 0.5f;
            }

            UpdateDrill(dt);
            VisualRoot.localPosition = visualRest + offset;
            VisualRoot.localRotation = Quaternion.Euler(lean, yaw, sway);
            VisualRoot.localScale = visualScale * scale;
        }

        protected override void OnDied()
        {
            if (animator) animator.speed = 0f; // hold the last pose while toppling
            if (agent && agent.isOnNavMesh) agent.isStopped = true;
            if (agent) agent.enabled = false;
        }
    }
}
