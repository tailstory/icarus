using System;
using System.Collections.Generic;

namespace ColonySim
{
    /// <summary>
    /// Breadth-first search over walkable tiles. Every step costs the same, so BFS finds
    /// shortest paths, and because it spreads outward ring by ring, the first tile that
    /// passes the goal test is also the nearest one. One search answers "where is the
    /// nearest job / stockpile / warm tile?" and "how do I get there?".
    ///
    /// The buffers are allocated once and reused. A "visit stamp" replaces clearing the
    /// visited array, so a search only costs the tiles it actually touches.
    /// </summary>
    public sealed class Pathfinder
    {
        readonly ColonyGrid grid;
        readonly int[] parent;
        readonly int[] visited;
        readonly int[] queue;
        int stamp;

        public Pathfinder(ColonyGrid grid)
        {
            this.grid = grid;
            parent = new int[grid.Count];
            visited = new int[grid.Count];
            queue = new int[grid.Count];
        }

        /// <summary>
        /// Searches outward from <paramref name="start"/> (which may itself be blocked, e.g. a
        /// colonist a wall was just built on) until <paramref name="isGoal"/> is true.
        /// Fills <paramref name="path"/> with the tiles to step onto, excluding start.
        /// </summary>
        public bool FindPath(int start, Func<int, bool> isGoal, List<int> path, int maxNodes = int.MaxValue)
        {
            path.Clear();
            if (start < 0) return false;

            if (++stamp == int.MaxValue)
            {
                Array.Clear(visited, 0, visited.Length);
                stamp = 1;
            }

            int head = 0, tail = 0;
            queue[tail++] = start;
            visited[start] = stamp;
            parent[start] = -1;

            while (head < tail)
            {
                int cur = queue[head++];
                if (isGoal(cur))
                {
                    for (int t = cur; t != start; t = parent[t]) path.Add(t);
                    path.Reverse();
                    return true;
                }
                if (head >= maxNodes) break;

                for (int d = 0; d < 4; d++)
                {
                    int n = grid.Neighbor(cur, d);
                    if (n < 0 || visited[n] == stamp || !grid.IsWalkable(n)) continue;
                    visited[n] = stamp;
                    parent[n] = cur;
                    queue[tail++] = n;
                }
            }
            return false;
        }
    }
}
