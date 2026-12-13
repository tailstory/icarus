using UnityEngine;
using UnityEngine.InputSystem;

namespace ColonySim
{
    /// <summary>
    /// The heart of the game. It owns the simulation (ColonyWorld), runs it at a fixed
    /// tick rate, spawns the visuals and reads mouse/keyboard. The HUD is ColonyHud.
    ///
    /// Public fields show up in the Inspector. Select "Colony Game" in the Hierarchy
    /// window to tweak every number in <see cref="config"/>.
    /// </summary>
    public class ColonyGame : MonoBehaviour
    {
        public SimConfig config = new SimConfig();

        [Tooltip("Unlit sprite material. The scene builder assigns it; with none, one is made at runtime.")]
        public Material spriteMaterial;

        ColonyWorld world;
        GridRenderer gridRenderer;
        Transform worldRoot;
        Transform[] colonistViews;
        SpriteRenderer[] colonistBodies;
        GameObject[] carryIcons;
        SpriteRenderer selectionBox;
        Sprite squareSprite;
        Texture2D squareTexture;
        Camera cam;

        float accumulator;
        int speed = 1;
        bool paused;
        Tool tool = Tool.Dig;
        int hoverTile = -1;
        int dragStart = -1;
        bool dragIsCancel;
        ColonyHud hud;

        // Read by the HUD.
        public ColonyWorld World => world;
        public Camera Camera => cam;
        public Tool CurrentTool => tool;
        public bool Paused => paused;
        public int Speed => speed;
        public int HoverTile => hoverTile;
        public bool ShowHelp { get; private set; } = true;
        public Transform ColonistView(int index) => colonistViews[index];
        public void SetTool(Tool newTool) => tool = newTool;
        public void Restart() => NewGame();

        // Awake runs once when the object is created, before any Start.
        void Awake()
        {
            squareTexture = new Texture2D(1, 1) { filterMode = FilterMode.Point };
            squareTexture.SetPixel(0, 0, Color.white);
            squareTexture.Apply();
            squareSprite = Sprite.Create(squareTexture, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);

            if (spriteMaterial == null)
            {
                // URP's 2D renderer lights "Lit" sprites with 2D lights; we have none, so use Unlit.
                var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (shader != null) spriteMaterial = new Material(shader);
            }
        }

        // Start runs once, just before the first Update.
        void Start()
        {
            cam = Camera.main;
            if (cam == null)
            {
                Debug.LogError("ColonyGame: no camera tagged MainCamera in the scene. Run Colony > Build Colony Scene.");
                enabled = false;
                return;
            }
            NewGame();
        }

        void NewGame()
        {
            if (worldRoot != null) Destroy(worldRoot.gameObject);
            worldRoot = new GameObject("World (spawned at runtime)").transform;
            accumulator = 0f;
            paused = false;
            dragStart = -1;

            world = new ColonyWorld(config);

            gridRenderer = new GameObject("Grid").AddComponent<GridRenderer>();
            gridRenderer.transform.SetParent(worldRoot, false);
            gridRenderer.Init(world, spriteMaterial);

            int n = world.Colonists.Count;
            colonistViews = new Transform[n];
            colonistBodies = new SpriteRenderer[n];
            carryIcons = new GameObject[n];
            for (int i = 0; i < n; i++)
            {
                var c = world.Colonists[i];
                var body = MakeSquare(c.Name, worldRoot, c.Color, 0.7f, 10);
                var carry = MakeSquare("Carried rock", body.transform, new Color(0.6f, 0.45f, 0.3f), 0.45f, 11);
                carry.transform.localPosition = new Vector3(0f, 0.45f, 0f);
                colonistViews[i] = body.transform;
                colonistBodies[i] = body;
                carryIcons[i] = carry.gameObject;
            }

            selectionBox = MakeSquare("Selection", worldRoot, Color.white, 1f, 20);

            var camController = cam.GetComponent<ColonyCamera>();
            if (camController == null) camController = cam.gameObject.AddComponent<ColonyCamera>();
            camController.Focus(new Vector2(world.Grid.Width, world.Grid.Height));

            // The HUD (UI Toolkit) sits on this same GameObject.
            if (hud == null) hud = GetComponent<ColonyHud>();
            if (hud == null) hud = gameObject.AddComponent<ColonyHud>();
            hud.Bind(this);
        }

        SpriteRenderer MakeSquare(string objectName, Transform parent, Color color, float size, int order)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(parent, false);
            // Scale relative to the parent, so a child keeps its size regardless of the parent's.
            float parentScale = parent.lossyScale.x;
            go.transform.localScale = Vector3.one * (size / Mathf.Max(0.0001f, parentScale));
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = squareSprite;
            sr.color = color;
            sr.sortingOrder = order; // higher draws on top
            if (spriteMaterial != null) sr.sharedMaterial = spriteMaterial;
            return sr;
        }

        // Update runs once per rendered frame.
        void Update()
        {
            if (world == null) return;
            HandleInput();

            // Fixed-step simulation: however fast or slow the frame rate, the world always
            // advances in identical steps of tickSeconds. That keeps the physics stable and
            // makes "speed x4" simply "run 4x as many steps".
            float tick = Mathf.Max(0.01f, config.tickSeconds);
            if (!paused && !world.GameOver)
            {
                accumulator += Time.deltaTime * speed;
                int steps = 0;
                while (accumulator >= tick && steps < 40)
                {
                    world.Tick(tick);
                    accumulator -= tick;
                    steps++;
                }
                if (steps == 40) accumulator = 0f; // computer can't keep up; drop the backlog
            }

            UpdateColonistViews(Mathf.Clamp01(accumulator / tick));
        }

        void UpdateColonistViews(float blend)
        {
            for (int i = 0; i < colonistViews.Length; i++)
            {
                var c = world.Colonists[i];
                // Blend between the last two sim positions so movement looks smooth at any frame rate.
                Vector2 p = Vector2.Lerp(c.PrevPos, c.Pos, blend);
                colonistViews[i].position = new Vector3(p.x, p.y, 0f);
                colonistBodies[i].color = c.IsDead
                    ? new Color(0.25f, 0.25f, 0.3f)
                    : Color.Lerp(new Color(0.55f, 0.75f, 1f), c.Color, c.Warmth / 100f);
                carryIcons[i].SetActive(c.Carrying > 0);
            }
        }

        // ------------------------------------------------------------------ input

        void HandleInput()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) tool = Tool.Dig;
                if (kb.digit2Key.wasPressedThisFrame) tool = Tool.BuildWall;
                if (kb.digit3Key.wasPressedThisFrame) tool = Tool.BuildHeater;
                if (kb.digit4Key.wasPressedThisFrame) tool = Tool.Cancel;
                if (kb.spaceKey.wasPressedThisFrame) paused = !paused;
                if (kb.fKey.wasPressedThisFrame) speed = speed >= 4 ? 1 : speed * 2;
                if (kb.tKey.wasPressedThisFrame) gridRenderer.ShowTemperature = !gridRenderer.ShowTemperature;
                if (kb.hKey.wasPressedThisFrame) ShowHelp = !ShowHelp;
                if (kb.rKey.wasPressedThisFrame && world.GameOver) { NewGame(); return; }
            }

            if (mouse == null) return;

            Vector2 screen = mouse.position.ReadValue();
            bool overHud = hud.IsPointerOverUI(screen);
            Vector2 worldPoint = cam.ScreenToWorldPoint(screen);
            hoverTile = overHud ? -1 : world.Grid.TileAt(worldPoint);

            if (hoverTile >= 0 && dragStart < 0)
            {
                if (mouse.leftButton.wasPressedThisFrame) { dragStart = hoverTile; dragIsCancel = false; }
                else if (mouse.rightButton.wasPressedThisFrame) { dragStart = hoverTile; dragIsCancel = true; }
            }

            int dragEnd = ClampedTile(worldPoint);
            if (dragStart >= 0)
            {
                bool released = dragIsCancel ? mouse.rightButton.wasReleasedThisFrame : mouse.leftButton.wasReleasedThisFrame;
                if (released)
                {
                    ApplyToRect(dragStart, dragEnd, dragIsCancel ? Tool.Cancel : tool);
                    dragStart = -1;
                }
            }

            UpdateSelectionBox(dragEnd);
        }

        int ClampedTile(Vector2 p)
        {
            var g = world.Grid;
            int x = Mathf.Clamp(Mathf.FloorToInt(p.x), 0, g.Width - 1);
            int y = Mathf.Clamp(Mathf.FloorToInt(p.y), 0, g.Height - 1);
            return g.Index(x, y);
        }

        void ApplyToRect(int a, int b, Tool t)
        {
            var g = world.Grid;
            int x0 = Mathf.Min(g.X(a), g.X(b)), x1 = Mathf.Max(g.X(a), g.X(b));
            int y0 = Mathf.Min(g.Y(a), g.Y(b)), y1 = Mathf.Max(g.Y(a), g.Y(b));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    world.ApplyTool(t, g.Index(x, y));
        }

        void UpdateSelectionBox(int dragEnd)
        {
            var g = world.Grid;
            int a = dragStart >= 0 ? dragStart : hoverTile;
            int b = dragStart >= 0 ? dragEnd : hoverTile;
            if (a < 0)
            {
                selectionBox.enabled = false;
                return;
            }
            int x0 = Mathf.Min(g.X(a), g.X(b)), x1 = Mathf.Max(g.X(a), g.X(b));
            int y0 = Mathf.Min(g.Y(a), g.Y(b)), y1 = Mathf.Max(g.Y(a), g.Y(b));
            selectionBox.enabled = true;
            selectionBox.transform.position = new Vector3((x0 + x1 + 1) * 0.5f, (y0 + y1 + 1) * 0.5f, 0f);
            selectionBox.transform.localScale = new Vector3(x1 - x0 + 1, y1 - y0 + 1, 1f);

            Color c = (dragStart >= 0 && dragIsCancel) ? Color.red : ToolColor(tool);
            c.a = 0.35f;
            selectionBox.color = c;
        }

        static Color ToolColor(Tool t)
        {
            switch (t)
            {
                case Tool.Dig: return new Color(1f, 0.6f, 0.2f);
                case Tool.BuildWall: return new Color(0.4f, 0.6f, 1f);
                case Tool.BuildHeater: return new Color(1f, 0.4f, 0.6f);
                default: return Color.red;
            }
        }

        void OnDestroy()
        {
            if (squareSprite != null) Destroy(squareSprite);
            if (squareTexture != null) Destroy(squareTexture);
        }
    }
}
