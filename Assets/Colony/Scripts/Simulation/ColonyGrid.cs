using UnityEngine;

namespace ColonySim
{
    /// <summary>What occupies a tile. A byte each, so a 1000x1000 map is only 1 MB of tile data.</summary>
    public enum TileType : byte { Floor = 0, Rock = 1, Wall = 2, Heater = 3 }

    /// <summary>
    /// The map. Every per-tile property lives in its own flat array, indexed by
    /// <c>tile = y * Width + x</c>. There is no GameObject per tile: GameObjects cost
    /// hundreds of bytes and per-frame overhead each, flat arrays cost a few bytes and
    /// loop over very fast. That is what lets this scale from 2,500 tiles to millions.
    /// </summary>
    public sealed class ColonyGrid
    {
        public readonly int Width, Height, Count;

        public readonly TileType[] Type;
        /// <summary>Loose rock lying on a floor tile, waiting to be hauled to the stockpile.</summary>
        public readonly byte[] Debris;
        /// <summary>Tiles that form the stockpile, where hauled rock is stored.</summary>
        public readonly bool[] Stockpile;
        /// <summary>Temperature in °C. Swapped with a scratch buffer every temperature step.</summary>
        public float[] Temp { get; private set; }

        public ColonyGrid(int width, int height)
        {
            Width = width;
            Height = height;
            Count = width * height;
            Type = new TileType[Count];
            Debris = new byte[Count];
            Stockpile = new bool[Count];
            Temp = new float[Count];
        }

        public int Index(int x, int y) => y * Width + x;
        public int X(int tile) => tile % Width;
        public int Y(int tile) => tile / Width;
        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;
        public bool IsBorder(int tile)
        {
            int x = X(tile), y = Y(tile);
            return x == 0 || y == 0 || x == Width - 1 || y == Height - 1;
        }

        /// <summary>Only bare floor can be walked on; rock, walls and heaters block.</summary>
        public bool IsWalkable(int tile) => Type[tile] == TileType.Floor;

        /// <summary>World-space centre of a tile. One tile = one Unity unit.</summary>
        public Vector2 Center(int tile) => new Vector2(X(tile) + 0.5f, Y(tile) + 0.5f);

        public int TileAt(Vector2 worldPos)
        {
            int x = Mathf.FloorToInt(worldPos.x), y = Mathf.FloorToInt(worldPos.y);
            return InBounds(x, y) ? Index(x, y) : -1;
        }

        /// <summary>4-way neighbour or -1 if off the map. dir: 0 right, 1 left, 2 up, 3 down.</summary>
        public int Neighbor(int tile, int dir)
        {
            int x = X(tile), y = Y(tile);
            switch (dir)
            {
                case 0: return x + 1 < Width ? tile + 1 : -1;
                case 1: return x > 0 ? tile - 1 : -1;
                case 2: return y + 1 < Height ? tile + Width : -1;
                default: return y > 0 ? tile - Width : -1;
            }
        }

        public bool AreAdjacent(int a, int b)
        {
            return Mathf.Abs(X(a) - X(b)) + Mathf.Abs(Y(a) - Y(b)) == 1;
        }

        /// <summary>Installs a new temperature array and hands back the old one for reuse.</summary>
        internal float[] SwapTemperature(float[] next)
        {
            float[] old = Temp;
            Temp = next;
            return old;
        }
    }
}
