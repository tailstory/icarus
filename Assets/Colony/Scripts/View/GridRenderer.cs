using UnityEngine;

namespace ColonySim
{
    /// <summary>
    /// Draws the whole map as ONE texture where each pixel is one tile, shown on ONE
    /// sprite scaled so a pixel covers one world unit. A 64x40 map and a 1000x1000 map
    /// cost the same single draw call; only the pixel update grows with map size.
    ///
    /// MonoBehaviour = a script you attach to a GameObject. Unity calls its methods
    /// (Awake, Start, Update, LateUpdate, OnDestroy...) at the right moments for you.
    /// </summary>
    public class GridRenderer : MonoBehaviour
    {
        public bool ShowTemperature;

        ColonyWorld world;
        Texture2D texture;
        Sprite sprite;
        Color32[] pixels;
        int drawnVersion = -1;
        float refreshTimer;
        float sinceRedraw;

        static readonly Color32 FloorColor = new Color32(52, 48, 44, 255);
        static readonly Color32 FrostColor = new Color32(170, 205, 235, 255);
        static readonly Color32 WarmFloorColor = new Color32(120, 70, 40, 255);
        static readonly Color32 RockColor = new Color32(115, 95, 75, 255);
        static readonly Color32 DigMarkColor = new Color32(230, 140, 50, 255);
        static readonly Color32 WallColor = new Color32(195, 195, 205, 255);
        static readonly Color32 HeaterColor = new Color32(255, 70, 20, 255);
        static readonly Color32 DebrisColor = new Color32(150, 110, 70, 255);
        static readonly Color32 StockpileColor = new Color32(50, 90, 55, 255);
        static readonly Color32 StockpileFullColor = new Color32(90, 160, 90, 255);
        static readonly Color32 WallPlanColor = new Color32(70, 120, 210, 255);
        static readonly Color32 HeaterPlanColor = new Color32(220, 110, 150, 255);

        public void Init(ColonyWorld world, Material material)
        {
            this.world = world;
            var grid = world.Grid;

            texture = new Texture2D(grid.Width, grid.Height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point, // crisp squares, no blurring between tiles
                wrapMode = TextureWrapMode.Clamp,
                name = "ColonyGrid",
            };
            pixels = new Color32[grid.Count];

            // pivot (0,0) + 1 pixel per unit: tile (x,y) covers world (x..x+1, y..y+1).
            sprite = Sprite.Create(texture, new Rect(0, 0, grid.Width, grid.Height), Vector2.zero, 1f, 0, SpriteMeshType.FullRect);

            var sr = gameObject.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = 0;
            if (material != null) sr.sharedMaterial = material;

            Redraw();
        }

        void LateUpdate()
        {
            if (world == null) return;
            // Redraw when tiles/jobs change, and a few times a second anyway because temperatures drift.
            // (Capped at 20 redraws a second; a huge map would instead redraw only changed chunks.)
            refreshTimer -= Time.unscaledDeltaTime;
            sinceRedraw += Time.unscaledDeltaTime;
            if ((world.Version != drawnVersion && sinceRedraw >= 0.05f) || refreshTimer <= 0f) Redraw();
        }

        void Redraw()
        {
            drawnVersion = world.Version;
            refreshTimer = 0.25f;
            sinceRedraw = 0f;
            int n = world.Grid.Count;
            for (int i = 0; i < n; i++) pixels[i] = ColorOf(i);
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }

        Color32 ColorOf(int i)
        {
            var g = world.Grid;
            float temp = g.Temp[i];
            TileType type = g.Type[i];

            if (ShowTemperature)
            {
                Color32 c = TemperatureColor(temp);
                return type == TileType.Floor ? c : Color32.Lerp(c, new Color32(0, 0, 0, 255), 0.45f);
            }

            Job job = world.Jobs.At(i);
            switch (type)
            {
                case TileType.Rock: return job != null && job.Type == JobType.Dig ? DigMarkColor : RockColor;
                case TileType.Wall: return WallColor;
                case TileType.Heater: return HeaterColor;
            }

            if (g.Stockpile[i]) return world.StoredRock > 0 ? StockpileFullColor : StockpileColor;
            if (job != null && job.Type == JobType.BuildWall) return WallPlanColor;
            if (job != null && job.Type == JobType.BuildHeater) return HeaterPlanColor;
            if (g.Debris[i] > 0) return DebrisColor;

            // Bare floor shows frost when freezing and a warm glow near heat.
            float frost = Mathf.InverseLerp(5f, -30f, temp);
            float warm = Mathf.InverseLerp(18f, 45f, temp);
            Color32 floor = Color32.Lerp(FloorColor, FrostColor, frost * 0.75f);
            return Color32.Lerp(floor, WarmFloorColor, warm);
        }

        /// <summary>Blue below the comfort temperature, red above it.</summary>
        Color32 TemperatureColor(float t)
        {
            float comfort = world.Config.comfortTemp;
            if (t < comfort)
                return Color32.Lerp(new Color32(230, 230, 230, 255), new Color32(20, 60, 255, 255), Mathf.InverseLerp(comfort, -40f, t));
            return Color32.Lerp(new Color32(230, 230, 230, 255), new Color32(255, 40, 20, 255), Mathf.InverseLerp(comfort, 50f, t));
        }

        void OnDestroy()
        {
            // Textures and sprites made in code are not cleaned up automatically.
            if (sprite != null) Destroy(sprite);
            if (texture != null) Destroy(texture);
        }
    }
}
