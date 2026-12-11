namespace ProjectB.Meta
{
    public struct RunResult
    {
        public int waveReached;
        public int enemiesKilled;
        public int coinsEarned;
        public float playTime;
        public int bossShardsEarned;
        /// <summary>22.1e: the run was won (the map's boss killed).</summary>
        public bool victory;
        
        // Можно добавить больше статистики позже
        public int abilitiesCollected;
        public int maxAbilityLevel;
        public bool noDamageClear; // для ачивки "без урона"
    }
}
