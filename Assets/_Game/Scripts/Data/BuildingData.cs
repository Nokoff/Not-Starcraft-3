using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSC3
{
    /// <summary>Which placeholder shape to build when there is no model.</summary>
    public enum BuildingVisual { Hall, Depot, Barracks, Foundry }

    [CreateAssetMenu(menuName = "OpenSC3/Building Data", fileName = "Building_New")]
    public class BuildingData : ScriptableObject
    {
        public string displayName = "Building";
        [TextArea] public string description;

        [Header("Construction")]
        [Tooltip("Crystal a worker pays to lay the foundation.")]
        public int cost = 100;
        [Tooltip("Seconds of work for one worker. More workers build faster.")]
        public float buildTime = 30f;
        [Tooltip("Key a selected worker uses to start placing this building.")]
        public Key buildHotkey = Key.None;
        [Tooltip("A finished building of this type must exist before this one can be built.")]
        public BuildingData requires;

        [Header("Vitals")]
        public float maxHealth = 1500f;
        public int armor = 1;
        public float sightRange = 10f;
        public Vector3 size = new(6f, 3f, 6f);

        [Header("Economy")]
        public int supplyProvided = 10;
        [Tooltip("Workers can return gathered resources here.")]
        public bool isDropOff;

        [Header("Supply expansion (researched at this building)")]
        public int supplyUpgradeAmount = 10;
        public int supplyUpgradeCost = 100;
        public float supplyUpgradeTime = 20f;
        public int maxSupplyUpgrades = 6;

        [Header("Production")]
        public UnitData[] trainable;
        public int maxQueue = 5;

        [Header("Visuals")]
        [Tooltip("Optional model, pivot at ground centre, sized to the footprint. When empty, a placeholder is built from primitives.")]
        public GameObject modelPrefab;
        public BuildingVisual visual;
    }
}
