using ColonySim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Adds a "Colony" menu to Unity's top menu bar. Because this file is inside a folder
/// named "Editor", Unity compiles it into a separate editor-only assembly: it can use
/// UnityEditor APIs and is never included in a built game.
/// </summary>
public static class ColonySceneBuilder
{
    const string ScenePath = "Assets/Scenes/Colony.unity";
    const string MaterialFolder = "Assets/Colony/Materials";
    const string MaterialPath = MaterialFolder + "/SpriteUnlit.mat";
    const string UiFolder = "Assets/Colony/UI";
    const string ThemePath = UiFolder + "/ColonyTheme.tss";
    const string PanelSettingsPath = UiFolder + "/ColonyPanelSettings.asset";
    const string HudStylePath = UiFolder + "/ColonyHud.uss";

    [MenuItem("Colony/Build Colony Scene", priority = 0)]
    public static void BuildScene()
    {
        // Give the user a chance to save whatever scene is open before we replace it.
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Material material = GetOrCreateUnlitMaterial();

        // A scene is a saved collection of GameObjects. Start from a completely empty one.
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Camera: what the player sees. Orthographic = flat 2D view, no perspective.
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera"; // Camera.main finds the camera by this tag
        var cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = 22f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.06f, 0.07f, 0.1f);
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 100f;
        camGo.transform.position = new Vector3(32f, 20f, -10f);
        camGo.AddComponent<ColonyCamera>();

        // The game itself. Everything else (map, colonists) is spawned by this at runtime.
        var gameGo = new GameObject("Colony Game");
        var game = gameGo.AddComponent<ColonyGame>();
        game.spriteMaterial = material;

        // UI Toolkit HUD: a PanelRenderer shows a panel, PanelSettings says how it scales.
        var panelRenderer = gameGo.AddComponent<PanelRenderer>();
        panelRenderer.panelSettings = GetOrCreatePanelSettings();
        var hud = gameGo.AddComponent<ColonyHud>();
        hud.styleSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(HudStylePath);
        if (hud.styleSheet == null) Debug.LogWarning($"HUD stylesheet not found at {HudStylePath}; the HUD will be unstyled.");

        EditorSceneManager.SaveScene(scene, ScenePath);
        AddSceneToBuildSettings(ScenePath);

        Selection.activeGameObject = gameGo; // shows its settings in the Inspector
        EditorGUIUtility.PingObject(gameGo);
        Debug.Log($"Colony scene built and saved to {ScenePath}. Press Play (the ▶ button at the top) to run it.");
    }

    [MenuItem("Colony/Build Scene and Play", priority = 1)]
    public static void BuildAndPlay()
    {
        BuildScene();
        if (EditorSceneManager.GetActiveScene().path == ScenePath)
            EditorApplication.isPlaying = true;
    }

    static Material GetOrCreateUnlitMaterial()
    {
        var existing = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (existing != null) return existing;

        // URP's 2D renderer lights sprites with 2D Lights by default. We have no lights,
        // so use the Unlit sprite shader: colors show exactly as written.
        var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (shader == null) shader = Shader.Find("Sprites/Default");

        if (!AssetDatabase.IsValidFolder(MaterialFolder))
            AssetDatabase.CreateFolder("Assets/Colony", "Materials");

        var mat = new Material(shader) { name = "SpriteUnlit" };
        AssetDatabase.CreateAsset(mat, MaterialPath);
        AssetDatabase.SaveAssets();
        return mat;
    }

    static PanelSettings GetOrCreatePanelSettings()
    {
        var existing = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
        if (existing != null) return existing;

        if (!AssetDatabase.IsValidFolder(UiFolder))
            AssetDatabase.CreateFolder("Assets/Colony", "UI");

        // A theme gives buttons, sliders etc. their default look. This one-line .tss file
        // is exactly what Unity generates for its default runtime theme.
        if (AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath) == null)
        {
            System.IO.File.WriteAllText(ThemePath, "@import url(\"unity-theme://default\");\n");
            AssetDatabase.ImportAsset(ThemePath, ImportAssetOptions.ForceSynchronousImport);
        }

        var settings = ScriptableObject.CreateInstance<PanelSettings>();
        settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
        // Design at 1920x1080; scale up or down to fit the actual screen.
        settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        settings.referenceResolution = new Vector2Int(1920, 1080);
        settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
        settings.match = 0.5f;
        AssetDatabase.CreateAsset(settings, PanelSettingsPath);
        AssetDatabase.SaveAssets();
        return settings;
    }

    static void AddSceneToBuildSettings(string path)
    {
        var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        scenes.RemoveAll(s => s.path == path);
        scenes.Insert(0, new EditorBuildSettingsScene(path, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
