using System;
using UnityEngine;

namespace OpenSC3
{
    [Serializable]
    public struct StartingUnit
    {
        public UnitData unit;
        public int count;
    }

    /// <summary>Match-wide settings: team colours, shared materials, economy and enemy AI tuning.</summary>
    [CreateAssetMenu(menuName = "OpenSC3/Game Config", fileName = "GameConfig")]
    public class GameConfig : ScriptableObject
    {
        [Header("Teams (index = team id)")]
        public string[] teamNames = { "Player", "Enemy" };
        public Material[] teamMaterials;
        public Material[] selectionMaterials;

        [Header("Shared materials")]
        public Material accentMaterial;
        public Material crystalMaterial;
        [Tooltip("Optional crystal deposit model. When empty, deposits are built from primitives.")]
        public GameObject crystalNodePrefab;
        public Material tracerMaterial;
        [Tooltip("Soft dot, used by the shared particle system for sparks and debris.")]
        public Material particleMaterial;
        [Tooltip("Transparent ring decal drawn under units: team ring and selection ring.")]
        public Material ringMaterial;
        [Tooltip("Transparent material for the building placement preview.")]
        public Material ghostMaterial;
        public Material fogMaterial;
        public Color[] teamColors = { new(0.24f, 0.5f, 0.88f), new(0.85f, 0.28f, 0.23f) };
        public Color friendlySelectionColor = new(0.36f, 0.92f, 0.42f);
        public Color hostileSelectionColor = new(1f, 0.35f, 0.29f);

        [Header("Economy")]
        public int startingCrystals = 100;
        public int maxSupply = 100;
        public StartingUnit[] startingUnits;

        [Header("Enemy AI")]
        public float enemyThinkInterval = 1f;
        public int enemyTargetWorkers = 8;
        public float enemyFirstAttackTime = 240f;
        public int enemyFirstWaveSize = 4;
        public int enemyWaveGrowth = 2;
        public float enemyTimeBetweenWaves = 45f;

        public int TeamCount => teamNames.Length;
        public string TeamName(int team) => team >= 0 && team < teamNames.Length ? teamNames[team] : $"Team {team}";
        public Material TeamMaterial(int team) => Pick(teamMaterials, team);
        public Material SelectionMaterial(int team) => Pick(selectionMaterials, team);
        public Color TeamColor(int team) =>
            teamColors == null || teamColors.Length == 0 ? Color.white : teamColors[Mathf.Clamp(team, 0, teamColors.Length - 1)];
        public Color SelectionColor(int team) => team == 0 ? friendlySelectionColor : hostileSelectionColor;

        static Material Pick(Material[] list, int i) =>
            list == null || list.Length == 0 ? null : list[Mathf.Clamp(i, 0, list.Length - 1)];
    }
}
