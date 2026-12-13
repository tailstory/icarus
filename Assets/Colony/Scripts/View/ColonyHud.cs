using UnityEngine;
using UnityEngine.UIElements;

namespace ColonySim
{
    /// <summary>
    /// The on-screen HUD, built with UI Toolkit (Unity's current UI system).
    ///
    /// How UI Toolkit fits together:
    ///   • PanelRenderer (component) → puts a UI "panel" on screen. (It replaced the older
    ///                                 UIDocument component in Unity 6.7.)
    ///   • PanelSettings (asset)     → how that panel scales to the screen, and its theme.
    ///   • VisualElement             → the building block; every Label, Button and box is one.
    ///                                 They nest into a tree, like HTML.
    ///   • StyleSheet (.uss file)    → CSS-like styling, applied by class name.
    /// You can also design UI visually in Window > UI Toolkit > UI Builder and save it as
    /// a .uxml file. Here the tree is built in code so everything stays in C#.
    ///
    /// PanelRenderer lifecycle: you don't grab the root element directly. You register a
    /// "UI reload" callback, and Unity hands you the root whenever the UI is (re)created:
    /// at startup, and again after things like a live reload. Each time, we rebuild the
    /// HUD from scratch, so we never hold on to stale elements.
    /// </summary>
    [RequireComponent(typeof(PanelRenderer))]
    public class ColonyHud : MonoBehaviour
    {
        [Tooltip("Styles for the HUD. The scene builder assigns Assets/Colony/UI/ColonyHud.uss.")]
        public StyleSheet styleSheet;

        ColonyGame game;
        PanelRenderer panelRenderer;
        int uiVersion = -1;
        bool built;
        VisualElement root, namesLayer, helpBox, gameOverBox;
        Label timeLabel, airLabel, rockLabel, jobsLabel, tileLabel, logLabel, gameOverLabel;
        Label[] colonistLabels, nameTags;
        VisualElement[] warmthFills;
        Button[] toolButtons;
        float textTimer;

        static readonly Tool[] Tools = { Tool.Dig, Tool.BuildWall, Tool.BuildHeater, Tool.Cancel };

        void Awake()
        {
            panelRenderer = GetComponent<PanelRenderer>();
            if (panelRenderer.panelSettings == null)
            {
                // Safety net if the scene wasn't made by Colony > Build Colony Scene.
                var settings = ScriptableObject.CreateInstance<PanelSettings>();
                settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                settings.referenceResolution = new Vector2Int(1920, 1080);
                settings.match = 0.5f;
                panelRenderer.panelSettings = settings;
            }
            // Runs right away if the UI already exists, and again on every reload.
            panelRenderer.RegisterUIReloadCallback(OnUIReload);
        }

        void OnDestroy()
        {
            if (panelRenderer != null) panelRenderer.UnregisterUIReloadCallback(OnUIReload);
        }

        void OnUIReload(PanelRenderer renderer, VisualElement rootElement, int version)
        {
            // Same version = the UI wasn't actually rebuilt (e.g. just disabled and re-enabled).
            if (version == uiVersion) return;
            uiVersion = version;
            root = rootElement;
            built = false;
            if (game != null) Build();
        }

        /// <summary>Called by ColonyGame at the start of every new game.</summary>
        public void Bind(ColonyGame colonyGame)
        {
            game = colonyGame;
            if (root != null) Build(); // otherwise OnUIReload builds it once the root exists
        }

        /// <summary>True if the mouse is over a HUD element, so clicks there don't reach the map.</summary>
        public bool IsPointerOverUI(Vector2 screenPosition)
        {
            IPanel panel = root?.panel;
            if (!built || panel == null) return false;
            // Input System screen coordinates start at the bottom-left; UI Toolkit panels start at the top-left.
            Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screenPosition.x, Screen.height - screenPosition.y));
            return panel.Pick(panelPos) != null;
        }

        // ------------------------------------------------------------------ building the tree

        void Build()
        {
            root.Clear();
            root.styleSheets.Clear();
            if (styleSheet != null) root.styleSheets.Add(styleSheet);
            // The root covers the whole screen; let clicks pass through it to the map.
            root.pickingMode = PickingMode.Ignore;

            // Name tags live in a full-screen layer behind the panel and never block clicks.
            namesLayer = new VisualElement { pickingMode = PickingMode.Ignore };
            namesLayer.style.position = Position.Absolute;
            namesLayer.style.left = 0;
            namesLayer.style.top = 0;
            namesLayer.style.right = 0;
            namesLayer.style.bottom = 0;
            root.Add(namesLayer);

            var panel = new VisualElement();
            panel.AddToClassList("hud-panel");
            root.Add(panel);

            timeLabel = AddLabel(panel, "hud-title");
            airLabel = AddLabel(panel, "hud-cold");
            rockLabel = AddLabel(panel);
            jobsLabel = AddLabel(panel, "hud-dim");

            var world = game.World;
            int n = world.Colonists.Count;
            colonistLabels = new Label[n];
            warmthFills = new VisualElement[n];
            nameTags = new Label[n];

            var colonistBox = new VisualElement();
            colonistBox.AddToClassList("hud-section");
            panel.Add(colonistBox);
            for (int i = 0; i < n; i++)
            {
                var c = world.Colonists[i];
                var row = new VisualElement();
                row.AddToClassList("colonist-row");

                var swatch = new VisualElement();
                swatch.AddToClassList("colonist-swatch");
                swatch.style.backgroundColor = c.Color;
                row.Add(swatch);

                var bar = new VisualElement();
                bar.AddToClassList("warmth-bar");
                warmthFills[i] = new VisualElement();
                warmthFills[i].AddToClassList("warmth-fill");
                bar.Add(warmthFills[i]);
                row.Add(bar);

                colonistLabels[i] = AddLabel(row);
                colonistBox.Add(row);

                nameTags[i] = new Label(c.Name) { pickingMode = PickingMode.Ignore };
                nameTags[i].AddToClassList("name-tag");
                namesLayer.Add(nameTags[i]);
            }

            var toolRow = new VisualElement();
            toolRow.AddToClassList("tool-row");
            panel.Add(toolRow);
            var cfg = world.Config;
            string[] toolNames = { "1  Dig", $"2  Wall ({cfg.wallCost})", $"3  Heater ({cfg.heaterCost})", "4  Cancel" };
            toolButtons = new Button[Tools.Length];
            for (int i = 0; i < Tools.Length; i++)
            {
                Tool t = Tools[i];
                // The lambda runs when the button is clicked.
                var button = new Button(() => game.SetTool(t)) { text = toolNames[i] };
                // Not focusable: otherwise Space (our pause key) would also "press" the last-clicked button.
                button.focusable = false;
                button.AddToClassList("tool-button");
                toolRow.Add(button);
                toolButtons[i] = button;
            }

            tileLabel = AddLabel(panel, "hud-section", "hud-dim");
            logLabel = AddLabel(panel, "hud-section");

            helpBox = new VisualElement();
            helpBox.AddToClassList("hud-section");
            panel.Add(helpBox);
            AddLabel(helpBox, "hud-dim").text =
                "Left-drag: use tool   ·   Right-drag: cancel orders\n" +
                "WASD / middle-drag: pan   ·   Wheel: zoom\n" +
                "Space: pause   ·   F: speed   ·   T: heat map   ·   H: hide help\n\n" +
                "Dig rock → colonists haul it to the green stockpile → build walls and heaters. " +
                "A heater only works well inside walls: leave a 1-tile gap as a door.";

            gameOverBox = new VisualElement();
            gameOverBox.AddToClassList("game-over");
            gameOverLabel = AddLabel(gameOverBox, "game-over-text");
            var again = new Button(game.Restart) { text = "Play again  (R)", focusable = false };
            again.AddToClassList("tool-button");
            again.style.width = 240;
            again.style.flexGrow = 0;
            gameOverBox.Add(again);
            root.Add(gameOverBox);

            built = true;
            textTimer = 0f;
            Refresh();
        }

        static Label AddLabel(VisualElement parent, params string[] classes)
        {
            var label = new Label();
            label.AddToClassList("hud-label");
            foreach (var c in classes) label.AddToClassList(c);
            parent.Add(label);
            return label;
        }

        // ------------------------------------------------------------------ updating

        // LateUpdate runs after every Update, so colonists have already moved this frame.
        void LateUpdate()
        {
            if (!built || game == null || game.World == null) return;

            // Name tags follow colonists every frame.
            IPanel panel = root.panel;
            if (panel != null && game.Camera != null)
            {
                for (int i = 0; i < nameTags.Length; i++)
                {
                    Vector3 above = game.ColonistView(i).position + Vector3.up * 0.55f;
                    Vector2 p = RuntimePanelUtils.CameraTransformWorldToPanel(panel, above, game.Camera);
                    nameTags[i].style.left = p.x;
                    nameTags[i].style.top = p.y;
                }
            }

            // Text changes less often; ten updates a second is plenty.
            textTimer -= Time.unscaledDeltaTime;
            if (textTimer <= 0f)
            {
                textTimer = 0.1f;
                Refresh();
            }
        }

        void Refresh()
        {
            var world = game.World;
            var cfg = world.Config;

            int s = Mathf.FloorToInt(world.Elapsed), goal = Mathf.FloorToInt(cfg.surviveSeconds);
            string speed = game.Paused ? "PAUSED" : $"×{game.Speed}";
            timeLabel.text = $"Survive  {s / 60}:{s % 60:00} / {goal / 60}:{goal % 60:00}    {speed}";
            airLabel.text = $"Outside air  {world.OutsideTemp:0.0}°C   (falling to {cfg.coldestTemp:0}°C)";
            rockLabel.text = $"Rock in stockpile: {world.StoredRock}" +
                             (world.ReservedRock > 0 ? $"   ({world.ReservedRock} promised to builders)" : "");
            jobsLabel.text = $"Jobs waiting: {world.Jobs.Count}";

            for (int i = 0; i < colonistLabels.Length; i++)
            {
                var c = world.Colonists[i];
                colonistLabels[i].text = c.IsDead ? $"{c.Name}  DEAD" : $"{c.Name}  {c.Warmth:0}%  ·  {c.Activity}";
                warmthFills[i].style.width = Length.Percent(c.Warmth);
                warmthFills[i].style.backgroundColor = Color.Lerp(new Color(0.35f, 0.6f, 1f), new Color(1f, 0.6f, 0.25f), c.Warmth / 100f);
                nameTags[i].style.color = c.IsDead ? new Color(0.6f, 0.6f, 0.65f) : Color.white;
            }

            for (int i = 0; i < toolButtons.Length; i++)
                toolButtons[i].EnableInClassList("tool-button--selected", game.CurrentTool == Tools[i]);

            int tile = game.HoverTile;
            if (tile >= 0)
            {
                var g = world.Grid;
                string what = g.Stockpile[tile] ? "Stockpile" : g.Type[tile].ToString();
                if (g.Debris[tile] > 0) what += $" + {g.Debris[tile]} loose rock";
                Job j = world.Jobs.At(tile);
                if (j != null) what += $"  [{j.Type}{(j.Worker != null ? " by " + j.Worker.Name : "")}]";
                tileLabel.text = $"Tile ({g.X(tile)},{g.Y(tile)}): {what}, {g.Temp[tile]:0.0}°C";
            }
            else tileLabel.text = " ";

            logLabel.text = string.Join("\n", world.Log);
            helpBox.style.display = game.ShowHelp ? DisplayStyle.Flex : DisplayStyle.None;

            gameOverBox.style.display = world.GameOver ? DisplayStyle.Flex : DisplayStyle.None;
            gameOverLabel.text = world.Won ? "You survived the long cold!" : "The colony froze.";
        }
    }
}
