using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSC3
{
    public enum UnitVisual { Worker, Melee, Ranged }
    /// <summary>How a ranged attack looks and lands: instant bullets, arcing shells with splash, or a sustained beam.</summary>
    public enum AttackStyle { Bullet, Shell, Beam }

    /// <summary>Stats and look of one unit type. Factions are built by giving buildings different lists of these.</summary>
    [CreateAssetMenu(menuName = "OpenSC3/Unit Data", fileName = "Unit_New")]
    public class UnitData : ScriptableObject
    {
        public string displayName = "Unit";
        [TextArea] public string description;
        public Key hotkey = Key.Q;

        [Header("Cost")]
        public int cost = 50;
        public int supply = 1;
        public float trainTime = 10f;

        [Header("Vitals")]
        public float maxHealth = 50f;
        public int armor;
        public float sightRange = 8f;

        [Header("Movement")]
        public float moveSpeed = 3.5f;
        public float radius = 0.4f;

        [Header("Combat")]
        public float attackDamage = 5f;
        [Tooltip("Gap between the edges of attacker and target, in metres.")]
        public float attackRange = 0.4f;
        public float attackCooldown = 1f;
        [Tooltip("Engage enemies that come into sight on its own.")]
        public bool autoAcquireTargets = true;

        [Header("Gathering")]
        public bool canGather;
        public int carryAmount = 5;
        public float gatherTime = 2f;
        [Tooltip("Buildings this unit can construct.")]
        public BuildingData[] buildable;

        [Header("Visuals")]
        public UnitVisual visual;
        public AttackStyle attackStyle;
        [Tooltip("Shells only: enemies this close to the impact take half damage.")]
        public float splashRadius;
        public Vector3 bodyScale = new(0.7f, 0.55f, 0.7f);
        [Tooltip("Optional model. When empty, a placeholder is built from primitives.")]
        public GameObject modelPrefab;
        [Tooltip("Scales the model. Small infantry reads better slightly larger than life.")]
        public float modelScale = 1f;

        public bool IsRanged => attackRange > 1.5f;
    }
}
