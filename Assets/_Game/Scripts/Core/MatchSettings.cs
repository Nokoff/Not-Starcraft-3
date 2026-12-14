namespace OpenSC3
{
    public enum Difficulty { Easy, Normal, Hard }

    /// <summary>Choices made on the start screen. They survive a restart (scene reload) within a session.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // deliberately kept across scene reloads
    public static class MatchSettings
    {
        public static Difficulty Difficulty = Difficulty.Normal;
        /// <summary>Set once the player has pressed Play, so restarts go straight into a match.</summary>
        public static bool StartScreenDone;

        /// <summary>Multiplier on the enemy's attack timings: lower is sooner.</summary>
        public static float EnemyTiming => Difficulty switch { Difficulty.Easy => 1.4f, Difficulty.Hard => 0.8f, _ => 1f };
        public static int EnemyWaveBonus => Difficulty switch { Difficulty.Easy => -1, Difficulty.Hard => 2, _ => 0 };
        /// <summary>Extra share of mined crystal the enemy receives.</summary>
        public static float EnemyIncome => Difficulty switch { Difficulty.Easy => 0.85f, Difficulty.Hard => 1.3f, _ => 1f };
    }
}
