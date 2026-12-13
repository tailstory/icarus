namespace ColonySim
{
    public enum JobType : byte { Dig, Haul, BuildWall, BuildHeater }

    /// <summary>
    /// A piece of work tied to one tile. The player creates Dig and Build jobs; digging
    /// creates Haul jobs. Colonists claim jobs by setting <see cref="Worker"/>.
    /// </summary>
    public sealed class Job
    {
        public readonly JobType Type;
        public readonly int Tile;
        public Colonist Worker;
        /// <summary>Set when the job is removed, so a colonist holding it knows to stop.</summary>
        public bool Cancelled;

        public Job(JobType type, int tile)
        {
            Type = type;
            Tile = tile;
        }

        public bool IsBuild => Type == JobType.BuildWall || Type == JobType.BuildHeater;
    }

    /// <summary>
    /// At most one job per tile, stored in an array indexed by tile: "is there a job
    /// here?" is a single array read, which is what the pathfinder's goal test asks.
    /// </summary>
    public sealed class JobBoard
    {
        readonly Job[] byTile;

        public int Count { get; private set; }
        /// <summary>Bumped on every change so the renderer knows to redraw.</summary>
        public int Version { get; private set; }

        public JobBoard(int tileCount)
        {
            byTile = new Job[tileCount];
        }

        public Job At(int tile) => byTile[tile];

        public Job Add(JobType type, int tile)
        {
            if (byTile[tile] != null) return null;
            var job = new Job(type, tile);
            byTile[tile] = job;
            Count++;
            Version++;
            return job;
        }

        public void Remove(Job job)
        {
            if (job == null || byTile[job.Tile] != job) return;
            byTile[job.Tile] = null;
            job.Cancelled = true;
            Count--;
            Version++;
        }
    }
}
