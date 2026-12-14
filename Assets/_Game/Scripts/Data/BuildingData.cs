using UnityEngine;

namespace OpenSC3
{
    [CreateAssetMenu(menuName = "OpenSC3/Building Data", fileName = "Building_New")]
    public class BuildingData : ScriptableObject
    {
        public string displayName = "Building";
        [TextArea] public string description;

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
    }
}
