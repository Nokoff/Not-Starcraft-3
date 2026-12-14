using System;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace OpenSC3
{
    /// <summary>Match state: per-team resources and supply, starting units, and win/lose.</summary>
    [DefaultExecutionOrder(-100)]
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Instance is set in Awake and cleared in OnDestroy
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [SerializeField] GameConfig config;
        [SerializeField] NavMeshSurface navSurface;
        [SerializeField] RTSCameraController cameraRig;
        [SerializeField] int playerTeam;

        int[] crystals;

        public GameConfig Config => config;
        public int PlayerTeam => playerTeam;
        public bool IsGameOver { get; private set; }
        public int Winner { get; private set; } = -1;
        public float MatchTime { get; private set; }

        public event Action<int> GameEnded;
        /// <summary>(team, amount, where) each time a worker drops off crystal.</summary>
        public event Action<int, int, Vector3> CrystalsDeposited;
        /// <summary>Raised when the player's things come under attack (at most every few seconds).</summary>
        public event Action<Vector3> PlayerAttacked;

        const float AlertCooldown = 12f;
        float lastAlertTime = -100f;
        public Vector3? LastAlertPosition { get; private set; }

        void Awake()
        {
            Instance = this;
            crystals = new int[Mathf.Max(2, config.TeamCount)];
            for (int i = 0; i < crystals.Length; i++) crystals[i] = config.startingCrystals;
            if (navSurface) navSurface.BuildNavMesh();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Start()
        {
            SpawnStartingUnits();
            var main = MainBuilding(playerTeam);
            if (cameraRig && main) cameraRig.FocusOn(main.transform.position - main.transform.forward * 3f);
        }

        void Update()
        {
            if (!IsGameOver) MatchTime += Time.deltaTime;
            var kb = Keyboard.current;
            if (IsGameOver && kb != null && kb.rKey.wasPressedThisFrame)
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void SpawnStartingUnits()
        {
            if (config.startingUnits == null) return;
            var done = new HashSet<int>();
            foreach (var e in new List<Entity>(Entity.All))
            {
                if (e is not Building b || !b.Data.isDropOff || !done.Add(b.Team)) continue;
                int index = 0;
                foreach (var start in config.startingUnits)
                {
                    if (!start.unit) continue;
                    for (int i = 0; i < start.count; i++, index++)
                    {
                        // Fan out in a line in front of the building.
                        float side = (index % 6 - 2.5f) * 1.2f;
                        float row = b.Radius + 1.5f + (index / 6) * 1.3f;
                        var pos = b.transform.position + b.transform.forward * row + b.transform.right * side;
                        var unit = EntityFactory.SpawnUnit(start.unit, b.Team, pos, b.transform.rotation, config);
                        if (unit.IsWorker)
                        {
                            var node = ResourceNode.FindNearest(b.transform.position, 25f);
                            if (node) unit.CommandGather(node);
                        }
                    }
                }
            }
        }

        // ---------- Economy ----------

        public int Crystals(int team) => team >= 0 && team < crystals.Length ? crystals[team] : 0;

        public void AddCrystals(int team, int amount)
        {
            if (team >= 0 && team < crystals.Length) crystals[team] += amount;
        }

        public void DepositCrystals(int team, int amount, Vector3 where)
        {
            AddCrystals(team, amount);
            CrystalsDeposited?.Invoke(team, amount, where);
        }

        public void ReportDamage(Entity victim)
        {
            if (IsGameOver || victim.Team != playerTeam) return;
            if (Time.time - lastAlertTime < AlertCooldown)
            {
                // Keep pointing at the latest fight while it lasts.
                if (Time.time - lastAlertTime < 3f) LastAlertPosition = victim.transform.position;
                return;
            }
            lastAlertTime = Time.time;
            LastAlertPosition = victim.transform.position;
            PlayerAttacked?.Invoke(victim.transform.position);
        }

        public bool TrySpend(int team, int amount)
        {
            if (Crystals(team) < amount) return false;
            crystals[team] -= amount;
            return true;
        }

        public int SupplyUsed(int team)
        {
            int used = 0;
            foreach (var e in Entity.All)
            {
                if (e.Team != team) continue;
                if (e is Unit u) used += u.Data.supply;
                else if (e is Building b) used += b.QueuedSupply();
            }
            return used;
        }

        public int SupplyCap(int team)
        {
            int cap = 0;
            foreach (var e in Entity.All)
                if (e.Team == team && e is Building b) cap += b.SupplyProvided;
            return Mathf.Min(cap, config.maxSupply);
        }

        public Building MainBuilding(int team)
        {
            foreach (var e in Entity.All)
                if (e is Building b && b.Team == team && b.IsAlive && b.IsConstructed && b.Data.isDropOff) return b;
            foreach (var e in Entity.All)
                if (e is Building b && b.Team == team && b.IsAlive && b.IsConstructed) return b;
            foreach (var e in Entity.All)
                if (e is Building b && b.Team == team && b.IsAlive) return b;
            return null;
        }

        // ---------- Win / lose ----------

        public void NotifyBuildingDestroyed(Building destroyed)
        {
            if (IsGameOver) return;
            foreach (var e in Entity.All)
                if (e is Building b && b != destroyed && b.Team == destroyed.Team && b.IsAlive) return;

            IsGameOver = true;
            Winner = destroyed.Team == playerTeam ? OtherTeam(playerTeam) : playerTeam;
            SoundFX.Play(Winner == playerTeam ? Sfx.Ready : Sfx.Alert);
            GameEnded?.Invoke(Winner);
        }

        static int OtherTeam(int team) => team == 0 ? 1 : 0;
    }
}
