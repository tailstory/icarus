namespace ColonySim
{
    /// <summary>
    /// Heat flow on the grid. Each step every tile:
    ///   • exchanges heat with its 4 neighbours (conduction; walls and rock conduct poorly),
    ///   • leaks heat toward the outside air temperature (open floor leaks fast: no roof),
    ///   • gains heat if it is a heater.
    /// The map's outer ring is pinned to the outside temperature, like wind blowing in.
    ///
    /// It is one tight loop over flat arrays, double-buffered so every tile reads the
    /// same "before" state. That costs well under a millisecond for tens of thousands of
    /// tiles; for far bigger maps this loop is what you would move to Unity's Job System + Burst.
    /// </summary>
    public sealed class TemperatureSim
    {
        // Indexed by (int)TileType: Floor, Rock, Wall, Heater.
        static readonly float[] Conductivity = { 1.0f, 0.05f, 0.02f, 1.0f };
        readonly float[] leak = new float[4];

        readonly ColonyGrid grid;
        float[] next;

        public TemperatureSim(ColonyGrid grid)
        {
            this.grid = grid;
            next = new float[grid.Count];
        }

        /// <param name="dt">Simulated seconds. Stable while dt * 4 * maxConductivity &lt; 1.</param>
        public void Step(float dt, float ambient, SimConfig cfg)
        {
            leak[(int)TileType.Floor] = cfg.floorHeatLoss;
            leak[(int)TileType.Rock] = cfg.rockHeatLoss;
            leak[(int)TileType.Wall] = 0f;
            leak[(int)TileType.Heater] = 0f;

            int w = grid.Width, h = grid.Height;
            float[] t = grid.Temp;
            TileType[] type = grid.Type;

            // Border: pinned to the outside air.
            for (int x = 0; x < w; x++)
            {
                next[x] = ambient;
                next[(h - 1) * w + x] = ambient;
            }
            for (int y = 0; y < h; y++)
            {
                next[y * w] = ambient;
                next[y * w + w - 1] = ambient;
            }

            // Interior: every tile has 4 in-bounds neighbours, so no bounds checks needed.
            for (int y = 1; y < h - 1; y++)
            {
                int row = y * w;
                for (int x = 1; x < w - 1; x++)
                {
                    int i = row + x;
                    int ti = (int)type[i];
                    float ci = Conductivity[ti];
                    float ti0 = t[i];

                    // Heat passes between two tiles at the rate of the worse conductor.
                    float flow =
                        Min(ci, Conductivity[(int)type[i + 1]]) * (t[i + 1] - ti0) +
                        Min(ci, Conductivity[(int)type[i - 1]]) * (t[i - 1] - ti0) +
                        Min(ci, Conductivity[(int)type[i + w]]) * (t[i + w] - ti0) +
                        Min(ci, Conductivity[(int)type[i - w]]) * (t[i - w] - ti0);

                    float v = ti0 + dt * (flow + leak[ti] * (ambient - ti0));

                    if (ti == (int)TileType.Heater)
                    {
                        v += dt * cfg.heaterPower;
                        if (v > cfg.heaterMaxTemp) v = cfg.heaterMaxTemp;
                    }
                    next[i] = v;
                }
            }

            next = grid.SwapTemperature(next);
        }

        static float Min(float a, float b) => a < b ? a : b;
    }
}
