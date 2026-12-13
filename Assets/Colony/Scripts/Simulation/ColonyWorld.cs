using System.Collections.Generic;
using UnityEngine;

namespace ColonySim
{
    public enum Tool { Dig, BuildWall, BuildHeater, Cancel }

    /// <summary>
    /// The whole game state and rules, in plain C# with no MonoBehaviour. It knows
    /// nothing about drawing or input, which keeps it testable and lets you swap the
    /// presentation (sprites, tilemaps, UI) without touching the rules.
    /// </summary>
    public sealed class ColonyWorld
    {
        public readonly SimConfig Config;
        public readonly ColonyGrid Grid;
        public readonly JobBoard Jobs;
        public readonly Pathfinder Paths;
        public readonly System.Random Rng;
        public readonly List<Colonist> Colonists = new List<Colonist>();
        public readonly List<string> Log = new List<string>();

        readonly TemperatureSim temperature;
        int gridVersion;

        public int StoredRock { get; private set; }
        /// <summary>Rock promised to builders who are on their way to the stockpile.</summary>
        public int ReservedRock { get; private set; }
        public int AvailableRock => StoredRock - ReservedRock;

        public float Elapsed { get; private set; }
        public float OutsideTemp { get; private set; }
        public bool GameOver { get; private set; }
        public bool Won { get; private set; }

        /// <summary>Changes whenever anything drawn on the grid changes.</summary>
        public int Version => gridVersion + Jobs.Version;

        public ColonyWorld(SimConfig config)
        {
            Config = config;
            Grid = new ColonyGrid(Mathf.Max(16, config.width), Mathf.Max(16, config.height));
            Jobs = new JobBoard(Grid.Count);
            Paths = new Pathfinder(Grid);
            Rng = new System.Random(config.seed);
            temperature = new TemperatureSim(Grid);
            OutsideTemp = config.startTemp;

            GenerateMap();
            SpawnColonists();
            AddLog("The colony wakes. The cold is coming.");
        }

        // ------------------------------------------------------------------ setup

        void GenerateMap()
        {
            int w = Grid.Width, h = Grid.Height;
            int cx = w / 2, cy = h / 2;
            float ox = Rng.Next(0, 10000), oy = Rng.Next(0, 10000);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = Grid.Index(x, y);
                    Grid.Temp[i] = Config.startTemp;

                    float dist = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    bool border = x == 0 || y == 0 || x == w - 1 || y == h - 1;
                    if (border || dist < Config.clearingRadius)
                    {
                        Grid.Type[i] = TileType.Floor;
                        continue;
                    }
                    // Perlin noise gives smooth blobs of rock instead of random speckle.
                    float n = Mathf.PerlinNoise((x + ox) * 0.11f, (y + oy) * 0.11f);
                    Grid.Type[i] = n < Config.rockDensity ? TileType.Rock : TileType.Floor;
                }
            }

            // A 2x2 stockpile in the middle of the clearing.
            for (int dy = -1; dy <= 0; dy++)
                for (int dx = -1; dx <= 0; dx++)
                    Grid.Stockpile[Grid.Index(cx + dx, cy + dy)] = true;
        }

        void SpawnColonists()
        {
            string[] names = { "Ada", "Bram", "Cleo", "Dov", "Esme", "Finn", "Gus", "Hana" };
            Color[] colors =
            {
                new Color(0.35f, 0.95f, 0.45f), new Color(1f, 0.85f, 0.25f), new Color(0.95f, 0.45f, 0.95f),
                new Color(0.4f, 0.9f, 1f), new Color(1f, 0.55f, 0.35f),
            };
            int cx = Grid.Width / 2, cy = Grid.Height / 2;

            for (int n = 0; n < Config.colonistCount; n++)
            {
                float angle = n * Mathf.PI * 2f / Mathf.Max(1, Config.colonistCount);
                int x = cx + Mathf.RoundToInt(Mathf.Cos(angle) * 3f);
                int y = cy + Mathf.RoundToInt(Mathf.Sin(angle) * 3f);
                int tile = Grid.Index(x, y);
                Colonists.Add(new Colonist(this, names[n % names.Length], colors[n % colors.Length], Grid.Center(tile)));
            }
        }

        // ------------------------------------------------------------------ simulation

        /// <summary>Advances the world by one fixed step of <paramref name="dt"/> simulated seconds.</summary>
        public void Tick(float dt)
        {
            if (GameOver) return;

            Elapsed += dt;
            // The cold timer: the outside air cools steadily until it bottoms out.
            OutsideTemp = Mathf.Lerp(Config.startTemp, Config.coldestTemp, Elapsed / Config.coolingSeconds);

            // The heat equation goes unstable with big steps, so split large ticks into small ones.
            int substeps = Mathf.Max(1, Mathf.CeilToInt(dt / 0.2f));
            for (int s = 0; s < substeps; s++)
                temperature.Step(dt / substeps, OutsideTemp, Config);

            int alive = 0;
            foreach (var c in Colonists)
            {
                c.Tick(dt);
                if (!c.IsDead) alive++;
            }

            if (alive == 0)
            {
                GameOver = true;
                AddLog("Everyone has frozen. The colony is lost.");
            }
            else if (Elapsed >= Config.surviveSeconds)
            {
                GameOver = true;
                Won = true;
                AddLog($"The cold breaks. {alive} colonist(s) survived!");
            }
        }

        // ------------------------------------------------------------------ player orders

        /// <summary>Applies a tool to one tile. Invalid targets are silently skipped, so drag-selecting is forgiving.</summary>
        public void ApplyTool(Tool tool, int tile)
        {
            if (tile < 0) return;
            Job existing = Jobs.At(tile);

            switch (tool)
            {
                case Tool.Dig:
                    if (Grid.Type[tile] == TileType.Rock && existing == null) Jobs.Add(JobType.Dig, tile);
                    break;

                case Tool.BuildWall:
                case Tool.BuildHeater:
                    if (Grid.Type[tile] == TileType.Floor && existing == null && !Grid.Stockpile[tile]
                        && Grid.Debris[tile] == 0 && !Grid.IsBorder(tile))
                        Jobs.Add(tool == Tool.BuildWall ? JobType.BuildWall : JobType.BuildHeater, tile);
                    break;

                case Tool.Cancel:
                    if (existing != null && existing.Type != JobType.Haul) Jobs.Remove(existing);
                    break;
            }
        }

        // ------------------------------------------------------------------ rules colonists call

        public int CostOf(JobType type) => type == JobType.BuildHeater ? Config.heaterCost : Config.wallCost;

        public void Reserve(int amount) => ReservedRock += amount;
        public void Unreserve(int amount) => ReservedRock -= amount;

        /// <summary>A builder at the stockpile picks up the rock it reserved earlier.</summary>
        public void TakeReserved(int amount)
        {
            ReservedRock -= amount;
            StoredRock -= amount;
            gridVersion++;
        }

        public void StoreRock(int amount)
        {
            StoredRock += amount;
            gridVersion++;
        }

        /// <summary>Puts rock down where a colonist stands. On a stockpile it is stored; elsewhere it becomes a haul job.</summary>
        public void DropRock(int tile, int amount)
        {
            if (amount <= 0) return;
            Job job = tile >= 0 ? Jobs.At(tile) : null;
            if (tile < 0 || Grid.Stockpile[tile] || !Grid.IsWalkable(tile) || (job != null && job.Type != JobType.Haul))
            {
                // Simplification: rock that cannot sensibly lie here goes back into stock.
                StoreRock(amount);
                return;
            }
            Grid.Debris[tile] = (byte)Mathf.Min(255, Grid.Debris[tile] + amount);
            if (job == null) Jobs.Add(JobType.Haul, tile);
            gridVersion++;
        }

        public int PickUpDebris(int tile, int max)
        {
            int n = Mathf.Min(Grid.Debris[tile], max);
            Grid.Debris[tile] -= (byte)n;
            gridVersion++;
            return n;
        }

        public void CompleteDig(int tile)
        {
            Grid.Type[tile] = TileType.Floor;
            gridVersion++;
            DropRock(tile, Config.rockPerDig);
        }

        public void CompleteBuild(int tile, JobType type)
        {
            Grid.Type[tile] = type == JobType.BuildHeater ? TileType.Heater : TileType.Wall;
            gridVersion++;
        }

        public bool IsOccupied(int tile, Colonist except)
        {
            foreach (var c in Colonists)
                if (c != except && !c.IsDead && c.Tile == tile) return true;
            return false;
        }

        public void AddLog(string message)
        {
            int s = Mathf.FloorToInt(Elapsed);
            Log.Add($"[{s / 60}:{s % 60:00}] {message}");
            if (Log.Count > 6) Log.RemoveAt(0);
        }
    }
}
