using UnityEngine;

namespace ColonySim
{
    /// <summary>
    /// Every tuning number in one place. Because the class is [System.Serializable] and
    /// ColonyGame holds a public field of it, Unity shows all of these in the Inspector
    /// when you select the "Colony Game" object, and you can change them without code.
    /// Changes take effect on the next new game (press Play again, or R after game over).
    /// </summary>
    [System.Serializable]
    public class SimConfig
    {
        [Header("Map")]
        [Tooltip("Tiles wide. Try 200 or 400: the grid is built to scale.")]
        public int width = 64;
        public int height = 40;
        [Tooltip("Same seed = same map.")]
        public int seed = 1234;
        [Range(0.2f, 0.8f)] public float rockDensity = 0.55f;
        [Tooltip("Radius of the open area colonists start in.")]
        public float clearingRadius = 6f;

        [Header("Time")]
        [Tooltip("Simulated seconds per simulation step. The sim runs at a fixed rate, independent of frame rate.")]
        public float tickSeconds = 0.05f;
        [Tooltip("Survive this many seconds to win.")]
        public float surviveSeconds = 600f;

        [Header("The cold")]
        public float startTemp = 18f;
        public float coldestTemp = -40f;
        [Tooltip("Seconds for the outside air to fall from Start Temp to Coldest Temp.")]
        public float coolingSeconds = 420f;

        [Header("Heat physics")]
        [Tooltip("°C per second a heater adds to its own tile.")]
        public float heaterPower = 60f;
        public float heaterMaxTemp = 80f;
        [Tooltip("How fast open floor loses heat to the outside air (per second, per °C of difference).")]
        public float floorHeatLoss = 0.02f;
        [Tooltip("Rock loses heat slowly, so the inside of a mountain stays warm for a while.")]
        public float rockHeatLoss = 0.01f;

        [Header("Colonists")]
        public int colonistCount = 3;
        [Tooltip("Tiles per second.")]
        public float moveSpeed = 3f;
        public float digSeconds = 1.5f;
        public float buildSeconds = 2f;
        public int carryCapacity = 5;
        [Tooltip("Below this °C colonists lose warmth.")]
        public float comfortTemp = 10f;
        [Tooltip("Colonists look for tiles at least this warm to recover.")]
        public float warmTemp = 15f;
        [Tooltip("Warmth lost per second for each °C below Comfort Temp. Warmth 0 = death.")]
        public float coldDamagePerDegree = 0.04f;
        public float warmthRecoveryPerSecond = 6f;
        [Tooltip("When warmth falls below this, colonists drop their work and go to a warm tile.")]
        public float seekWarmthBelow = 45f;

        [Header("Economy")]
        public int rockPerDig = 2;
        public int wallCost = 1;
        public int heaterCost = 4;
    }
}
