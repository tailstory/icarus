using System;
using System.Collections.Generic;
using UnityEngine;

namespace ColonySim
{
    public enum ColonistState { Idle, Walking, Working, Warming, Dead }

    /// <summary>
    /// One colonist's body and brain. A small state machine:
    ///   Idle    → look for the nearest job, or wander a little
    ///   Walking → follow a path; what happens on arrival depends on the current "leg"
    ///   Working → dig or build for a few seconds
    ///   Warming → stand on a warm tile until warmth recovers
    /// Survival overrides work: if a colonist gets too cold, they drop their job and go
    /// to the nearest warm tile.
    /// </summary>
    public sealed class Colonist
    {
        enum Leg { None, ToJob, ToStockpileForBuild, ToStockpileToDeliver, ToWarmth, Wander }

        public readonly string Name;
        public readonly Color Color;

        /// <summary>Position in world units (tile centres are at x+0.5, y+0.5).</summary>
        public Vector2 Pos;
        /// <summary>Position at the start of the last tick; the view blends between the two for smooth motion.</summary>
        public Vector2 PrevPos;
        public float Warmth = 100f;
        public int Carrying;

        public ColonistState State { get; private set; } = ColonistState.Idle;
        public Job Job { get; private set; }
        public string Activity { get; private set; } = "Idle";
        public bool IsDead => State == ColonistState.Dead;
        public int Tile => world.Grid.TileAt(Pos);

        readonly ColonyWorld world;
        readonly ColonyGrid grid;
        readonly SimConfig cfg;
        readonly List<int> path = new List<int>();
        readonly List<int> scratchPath = new List<int>();
        readonly Func<int, bool> isStockpile;
        readonly Func<int, bool> isWarm;

        int pathStep;
        Func<int, bool> goal;
        Leg leg;
        float timer;
        float seekCooldown;
        int reserved;

        public Colonist(ColonyWorld world, string name, Color color, Vector2 pos)
        {
            this.world = world;
            grid = world.Grid;
            cfg = world.Config;
            Name = name;
            Color = color;
            Pos = PrevPos = pos;
            timer = (float)world.Rng.NextDouble();
            // Cached so the pathfinder's goal tests don't allocate every search.
            isStockpile = t => grid.Stockpile[t];
            isWarm = t => grid.Temp[t] >= cfg.warmTemp;
        }

        public void Tick(float dt)
        {
            PrevPos = Pos;
            if (IsDead) return;

            UpdateWarmth(dt);
            if (IsDead) return;

            if (Job != null && Job.Cancelled)
                AbandonJob();

            // Survival first.
            bool headingToWarmth = State == ColonistState.Walking && leg == Leg.ToWarmth;
            if (State != ColonistState.Warming && !headingToWarmth
                && Warmth < cfg.seekWarmthBelow && grid.Temp[Tile] < cfg.comfortTemp)
            {
                seekCooldown -= dt;
                if (seekCooldown <= 0f)
                {
                    seekCooldown = 2f;
                    TrySeekWarmth();
                }
            }

            switch (State)
            {
                case ColonistState.Idle:
                    timer -= dt;
                    if (timer <= 0f && !TryTakeJob())
                    {
                        Wander();
                        timer = 0.5f + (float)world.Rng.NextDouble();
                    }
                    break;

                case ColonistState.Walking:
                    Walk(dt);
                    break;

                case ColonistState.Working:
                    Work(dt);
                    break;

                case ColonistState.Warming:
                    Activity = "Warming up";
                    Job here = world.Jobs.At(Tile);
                    if (Warmth >= 95f || (here != null && here.IsBuild))
                        SetIdle(0.1f); // recovered, or standing where someone wants to build
                    else if (grid.Temp[Tile] < cfg.comfortTemp && !TrySeekWarmth())
                        SetIdle(1f);   // this spot went cold and there is nowhere better
                    break;
            }
        }

        // ------------------------------------------------------------------ warmth

        void UpdateWarmth(float dt)
        {
            float t = grid.Temp[Tile];
            if (t < cfg.comfortTemp)
                Warmth -= (cfg.comfortTemp - t) * cfg.coldDamagePerDegree * dt;
            else if (t >= cfg.warmTemp)
                Warmth += cfg.warmthRecoveryPerSecond * dt;
            else
                Warmth += 1f * dt;

            Warmth = Mathf.Clamp(Warmth, 0f, 100f);
            if (Warmth <= 0f) Die();
        }

        bool TrySeekWarmth()
        {
            if (grid.Temp[Tile] >= cfg.warmTemp)
            {
                AbandonJob();
                State = ColonistState.Warming;
                return true;
            }
            // Search into a scratch list first so a failed search doesn't wreck the current walk.
            if (!world.Paths.FindPath(Tile, isWarm, scratchPath, 6000))
            {
                Activity = "Freezing! Nowhere warm";
                return false;
            }
            AbandonJob();
            path.AddRange(scratchPath);
            BeginWalk(Leg.ToWarmth, isWarm);
            Activity = "Seeking warmth";
            return true;
        }

        void Die()
        {
            AbandonJob();
            State = ColonistState.Dead;
            Warmth = 0f;
            Activity = "Frozen";
            world.AddLog($"{Name} froze to death.");
        }

        // ------------------------------------------------------------------ jobs

        bool TryTakeJob()
        {
            Job found = null;
            var jobs = world.Jobs;

            // One BFS finds the nearest doable job AND the path to it.
            bool ok = world.Paths.FindPath(Tile, t =>
            {
                Job j = jobs.At(t);
                if (j != null && j.Type == JobType.Haul && j.Worker == null) { found = j; return true; }

                // Dig and build are done from a neighbouring tile.
                for (int d = 0; d < 4; d++)
                {
                    int n = grid.Neighbor(t, d);
                    if (n < 0) continue;
                    j = jobs.At(n);
                    if (j == null || j.Worker != null || j.Type == JobType.Haul) continue;
                    if (j.IsBuild && world.AvailableRock < world.CostOf(j.Type)) continue;
                    found = j;
                    return true;
                }
                return false;
            }, path);

            if (!ok) return false;

            Job = found;
            found.Worker = this;

            if (found.IsBuild)
            {
                // Builders first fetch rock from the stockpile. Reserve it now so two
                // colonists don't both count on the same rock.
                reserved = world.CostOf(found.Type);
                world.Reserve(reserved);
                if (!StartWalk(Leg.ToStockpileForBuild, isStockpile))
                {
                    AbandonJob();
                    return false;
                }
                Activity = "Fetching rock";
            }
            else
            {
                BeginWalk(Leg.ToJob, JobGoal(found));
                Activity = found.Type == JobType.Dig ? "Going to dig" : "Going to haul";
            }
            return true;
        }

        Func<int, bool> JobGoal(Job job)
        {
            int target = job.Tile;
            if (job.Type == JobType.Haul) return t => t == target;
            return t => grid.AreAdjacent(t, target);
        }

        void Work(float dt)
        {
            if (Job == null) { SetIdle(0.1f); return; }

            if (!grid.AreAdjacent(Tile, Job.Tile))
            {
                if (!StartWalk(Leg.ToJob, JobGoal(Job))) AbandonJob();
                return;
            }

            timer -= dt;
            if (timer > 0f) return;

            Job job = Job;
            if (job.Type == JobType.Dig)
            {
                Job = null;
                world.Jobs.Remove(job);
                world.CompleteDig(job.Tile);
                SetIdle(0.1f);
            }
            else
            {
                if (world.IsOccupied(job.Tile, this))
                {
                    Activity = "Waiting for tile to clear";
                    return;
                }
                Job = null;
                world.Jobs.Remove(job);
                world.CompleteBuild(job.Tile, job.Type);
                Carrying = 0;
                SetIdle(0.1f);
            }
        }

        /// <summary>Drops whatever the colonist was doing. Carried rock is put down where they stand.</summary>
        void AbandonJob()
        {
            if (reserved > 0)
            {
                world.Unreserve(reserved);
                reserved = 0;
            }
            if (Job != null)
            {
                if (Job.Worker == this) Job.Worker = null;
                Job = null;
            }
            if (Carrying > 0)
            {
                world.DropRock(Tile, Carrying);
                Carrying = 0;
            }
            SetIdle(0.5f);
        }

        void SetIdle(float delay)
        {
            path.Clear();
            leg = Leg.None;
            State = ColonistState.Idle;
            Activity = "Idle";
            timer = delay;
        }

        // ------------------------------------------------------------------ movement

        bool StartWalk(Leg newLeg, Func<int, bool> newGoal, int maxNodes = int.MaxValue)
        {
            if (!world.Paths.FindPath(Tile, newGoal, path, maxNodes)) return false;
            BeginWalk(newLeg, newGoal);
            return true;
        }

        /// <summary>Starts following the path already in <see cref="path"/>.</summary>
        void BeginWalk(Leg newLeg, Func<int, bool> newGoal)
        {
            leg = newLeg;
            goal = newGoal;
            pathStep = 0;
            State = ColonistState.Walking;
        }

        void Walk(float dt)
        {
            float move = cfg.moveSpeed * dt;
            while (move > 0f && pathStep < path.Count)
            {
                int next = path[pathStep];
                if (!grid.IsWalkable(next))
                {
                    // Something was built in the way: plan again.
                    Leg currentLeg = leg;
                    if (!StartWalk(currentLeg, goal)) AbandonJob();
                    return;
                }

                Vector2 target = grid.Center(next);
                Vector2 delta = target - Pos;
                float dist = delta.magnitude;
                if (dist <= move)
                {
                    Pos = target;
                    move -= dist;
                    pathStep++;
                }
                else
                {
                    Pos += delta / dist * move;
                    move = 0f;
                }
            }

            if (pathStep >= path.Count) Arrive();
        }

        void Arrive()
        {
            Leg arrived = leg;
            path.Clear();
            leg = Leg.None;

            switch (arrived)
            {
                case Leg.ToJob:
                    if (Job == null) { SetIdle(0.1f); return; }
                    if (Job.Type == JobType.Haul)
                    {
                        PickUpHaul();
                    }
                    else
                    {
                        State = ColonistState.Working;
                        timer = Job.Type == JobType.Dig ? cfg.digSeconds : cfg.buildSeconds;
                        Activity = Job.Type == JobType.Dig ? "Digging"
                                 : Job.Type == JobType.BuildWall ? "Building wall" : "Building heater";
                    }
                    break;

                case Leg.ToStockpileForBuild:
                    if (Job == null) { SetIdle(0.1f); return; }
                    world.TakeReserved(reserved);
                    Carrying = reserved;
                    reserved = 0;
                    if (!StartWalk(Leg.ToJob, JobGoal(Job))) { AbandonJob(); return; }
                    Activity = "Carrying rock to build";
                    break;

                case Leg.ToStockpileToDeliver:
                    world.StoreRock(Carrying);
                    Carrying = 0;
                    SetIdle(0.1f);
                    break;

                case Leg.ToWarmth:
                    State = ColonistState.Warming;
                    Activity = "Warming up";
                    break;

                default:
                    SetIdle(0.5f + (float)world.Rng.NextDouble());
                    break;
            }
        }

        void PickUpHaul()
        {
            Job job = Job;
            Job = null;
            Carrying = world.PickUpDebris(job.Tile, cfg.carryCapacity);
            if (grid.Debris[job.Tile] == 0) world.Jobs.Remove(job);
            else job.Worker = null; // leftovers can be taken by someone else

            if (Carrying == 0) { SetIdle(0.1f); return; }

            if (!StartWalk(Leg.ToStockpileToDeliver, isStockpile))
            {
                world.DropRock(Tile, Carrying);
                Carrying = 0;
                SetIdle(3f); // stockpile unreachable; don't immediately retry
                return;
            }
            Activity = "Hauling rock";
        }

        void Wander()
        {
            Activity = "Idle";
            int x = grid.X(Tile) + world.Rng.Next(-3, 4);
            int y = grid.Y(Tile) + world.Rng.Next(-3, 4);
            if (!grid.InBounds(x, y)) return;
            int target = grid.Index(x, y);
            if (target == Tile || !grid.IsWalkable(target)) return;
            StartWalk(Leg.Wander, t => t == target, 200);
        }
    }
}
