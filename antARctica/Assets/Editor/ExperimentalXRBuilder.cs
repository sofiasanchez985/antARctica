using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;
using UnityEngine.XR.Interaction.Toolkit.UI;

// experimental-xr: placeholder IBCSO v2 terrain, a redesigned menu, a depth plane and a radargram browser.
// Runs on the scene AndroidXRSceneRebuild produced. Batch mode: -executeMethod ExperimentalXRBuilder.BuildAndCapture
public static class ExperimentalXRBuilder
{
    const string ScenePath = "Assets/Scenes/antarctica.unity";
    const string DemFolder = "Assets/DEMs";
    public const string SurfaceName = "IBCSO_ice_surface";
    public const string BedName = "IBCSO_bed";
    const float W = 320, H = 250; // Panel size in mm (canvas units).
    const float BbbDepth = 316;   // Beardmore Basal Body depth, Pol-XR (Boghosian et al.).

    static readonly Color PanelColor = new(0.06f, 0.09f, 0.14f, 0.985f);
    static readonly Color Raised = new(0.13f, 0.17f, 0.24f, 1f);
    static readonly Color Accent = new(0.31f, 0.76f, 0.97f, 1f);
    static readonly Color TextMain = new(0.93f, 0.96f, 1f, 1f);
    static readonly Color TextDim = new(0.58f, 0.66f, 0.76f, 1f);

    [MenuItem("antARctica/3. Build experimental-xr scene")]
    public static void Build()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var menu = Object.FindAnyObjectByType<MenuEvents>(FindObjectsInactive.Include);
        if (menu.transform.Find("Menu Panel"))
            throw new System.Exception("[Experimental] The scene is already built. Restore it from git before running again.");
        BuildTerrain(menu.Dems);
        var depthPlane = BuildDepthPlane(menu.Antarctica);
        var graticule = BuildGraticule(menu.Antarctica);
        BuildMenu(menu, depthPlane, graticule);
        TuneForHeadset(menu);
        Verify(menu);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[Experimental] Built scene");
    }

    public static void BuildAndCapture()
    {
        Build();
        Screenshots();
        TopViews();
    }

    // ---------- Headset performance and placement ----------

    const float MapScale = 0.1f;  // A tenth of the HoloLens size, so the whole shelf sits in front of the wearer.
    const float NearEdge = 0.9f;  // About 3 ft from the eyes to the shelf's near edge.
    const float BelowEye = 0.35f; // Ice surface height below the eyes.

    static void TuneForHeadset(MenuEvents menu)
    {
        // The Standard shader lit by six directional lights was the radargrams' only use of scene lighting.
        var radar = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/RadarImages/Radar_Mat.mat");
        radar.shader = Shader.Find("antARctica/Radargram");
        radar.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(radar);
        var lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(l => l.type == LightType.Directional).OrderBy(l => l.name).ToList();
        foreach (var light in lights.Skip(1)) light.gameObject.SetActive(false);
        // HDR makes the built-in pipeline render to an extra buffer and copy it every frame.
        var cam = Camera.main;
        cam.allowHDR = false;
        // Passthrough: Android XR shows the room while an AR Camera Manager is enabled and the background is transparent.
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.clear;
        if (!cam.GetComponent<ARCameraManager>()) cam.gameObject.AddComponent<ARCameraManager>();
        if (!Object.FindAnyObjectByType<ARSession>(FindObjectsInactive.Include)) new GameObject("AR Session", typeof(ARSession));
        var map = menu.Antarctica;
        map.localScale *= MapScale;
        // Two-handed scaling can still bring the map back up to its old size.
        var transformer = map.GetComponent<XRGeneralGrabTransformer>();
        if (transformer) transformer.maximumScaleRatio /= MapScale;
        var ice = menu.Dems.Find(SurfaceName).GetComponent<MeshFilter>();
        var shelf = GeometryUtility.CalculateBounds(ice.sharedMesh.vertices, ice.transform.localToWorldMatrix);
        // The rig tracks in Device mode, so the head starts at the camera offset, not at the editor camera's height.
        Vector3 head = cam.transform.parent.position;
        map.position += new Vector3(head.x - shelf.center.x, head.y - BelowEye - shelf.max.y, head.z + NearEdge - shelf.min.z);
        Debug.Log($"[Experimental] Tuned for headset: unlit radargrams, {lights.Count - 1} extra lights off, HDR off, passthrough on, map scale {map.localScale.x}, shelf {shelf.size.x:F2} m wide starting {NearEdge} m ahead");
    }

    // ---------- Terrain ----------

    static void BuildTerrain(Transform dems)
    {
        foreach (var child in dems.Cast<Transform>().ToList())
        {
            if (!PrefabUtility.IsPrefabAssetMissing(child.gameObject) && !child.name.StartsWith("Bedmap2")) continue;
            Debug.Log($"[Experimental] Removed missing DEM prefab {child.name}");
            Object.DestroyImmediate(child.gameObject);
        }
        var shader = Shader.Find("antARctica/Terrain");
        var bedMaterial = LoadOrCreate($"{DemFolder}/Terrain.mat", () => new Material(shader));
        // See-through ice, so the radargrams inside the shelf stay visible.
        var iceMaterial = LoadOrCreate($"{DemFolder}/IceSurface.mat", () =>
        {
            var m = new Material(shader) { renderQueue = (int)RenderQueue.Transparent };
            m.SetColor("_Tint", new Color(1, 1, 1, 0.45f));
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0);
            return m;
        });
        AddTerrain(dems, SurfaceName, "IBCSO_RossIceShelf_surface", iceMaterial, IceColour);
        AddTerrain(dems, BedName, "IBCSO_Ross_bed", bedMaterial, BedColour);
    }

    static void AddTerrain(Transform parent, string name, string data, Material material, System.Func<float, Color> colour)
    {
        var bytes = AssetDatabase.LoadAssetAtPath<TextAsset>($"{DemFolder}/Data/{data}.bytes").bytes;
        var mesh = HeightfieldMesh(bytes, colour);
        mesh.name = name;
        string meshPath = $"{DemFolder}/{name}.asset";
        AssetDatabase.DeleteAsset(meshPath);
        AssetDatabase.CreateAsset(mesh, meshPath);

        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        Debug.Log($"[Experimental] Added {name}: {mesh.vertexCount} vertices");
    }

    // The DEMs parent is rotated 180 degrees about Y and scaled (1e-4, 5e-3, 1e-4), so a vertex at
    // (-x, 2h, -y) metres lands at (x / 10 km, h / 100 m, y / 10 km): the radargrams' frame.
    // With flat, vertices go straight into the Antarctica frame at y = 0, giving just the grid's footprint.
    static Mesh HeightfieldMesh(byte[] bytes, System.Func<float, Color> colour, bool flat = false)
    {
        using var reader = new BinaryReader(new MemoryStream(bytes));
        int nx = reader.ReadInt32(), ny = reader.ReadInt32();
        float x0 = reader.ReadSingle(), y0 = reader.ReadSingle(), dx = reader.ReadSingle(), dy = reader.ReadSingle();
        var index = new int[nx * ny];
        var vertices = new List<Vector3>();
        var colours = new List<Color>();
        for (int j = 0; j < ny; j++)
            for (int i = 0; i < nx; i++)
            {
                float h = reader.ReadSingle();
                if (float.IsNaN(h)) { index[j * nx + i] = -1; continue; }
                index[j * nx + i] = vertices.Count;
                float x = x0 + i * dx, y = y0 + j * dy;
                vertices.Add(flat ? new Vector3(x / 1e4f, 0, y / 1e4f) : new Vector3(-x, 2 * h, -y));
                colours.Add(colour(h));
            }

        var triangles = new List<int>();
        for (int j = 0; j < ny - 1; j++)
            for (int i = 0; i < nx - 1; i++)
            {
                int a = index[j * nx + i], b = index[j * nx + i + 1];
                int c = index[(j + 1) * nx + i], d = index[(j + 1) * nx + i + 1];
                if (a >= 0 && b >= 0 && c >= 0) triangles.AddRange(new[] { a, c, b });
                if (b >= 0 && c >= 0 && d >= 0) triangles.AddRange(new[] { b, c, d });
            }

        var mesh = new Mesh { indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.SetVertices(vertices);
        mesh.SetColors(colours);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static Color IceColour(float h) =>
        Color.Lerp(new Color(0.62f, 0.76f, 0.88f), Color.white, Mathf.InverseLerp(10, 90, h));

    static Color BedColour(float h) => h >= 0
        ? Color.Lerp(new Color(0.42f, 0.36f, 0.30f), new Color(0.70f, 0.64f, 0.56f), Mathf.InverseLerp(0, 200, h))
        : Color.Lerp(new Color(0.03f, 0.10f, 0.28f), new Color(0.22f, 0.64f, 0.70f), Mathf.InverseLerp(-1100, -200, h));

    static DepthPlane BuildDepthPlane(Transform antarctica)
    {
        // Clipped to the ice-shelf outline: the surface grid's footprint, flattened.
        var bytes = AssetDatabase.LoadAssetAtPath<TextAsset>($"{DemFolder}/Data/IBCSO_RossIceShelf_surface.bytes").bytes;
        var mesh = HeightfieldMesh(bytes, _ => Color.white, flat: true);
        mesh.name = "DepthPlane";
        string meshPath = $"{DemFolder}/DepthPlane.asset";
        AssetDatabase.DeleteAsset(meshPath);
        AssetDatabase.CreateAsset(mesh, meshPath);
        var go = new GameObject("Depth Plane", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(antarctica, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var material = LoadOrCreate("Assets/Materials/AndroidXR/DepthPlane.mat",
            () => new Material(Shader.Find("Sprites/Default")) { color = new Color(Accent.r, Accent.g, Accent.b, 0.22f) });
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        var plane = go.AddComponent<DepthPlane>();
        plane.SetDepth(BbbDepth);
        go.SetActive(false);
        return plane;
    }

    // ---------- Polar graticule ----------

    // EPSG:3031 is polar stereographic (true scale at 71°S) with the South Pole at the origin, so parallels are
    // circles and meridians are rays: x = r sin(lon), z = r cos(lon). Radii are in Antarctica-frame units (10 km).
    static readonly (int lat, float radius)[] Parallels =
        { (88, 21.733f), (86, 43.478f), (84, 65.249f), (82, 87.058f), (80, 108.918f), (78, 130.842f), (76, 152.844f) };
    const float OuterRadius = 163.878f; // 75°S
    const float GraticuleY = -15f;      // Below the deepest seafloor (about -1300 m).

    // The default base is a disc just big enough for the shelf (about 720 km across); the menu can show the full one.
    static readonly Vector2 ShelfBaseCentre = new Vector2(-10, -92);
    const float ShelfBaseRadius = 72f;

    static GameObject BuildGraticule(Transform antarctica)
    {
        var root = new GameObject("Polar Graticule");
        root.transform.SetParent(antarctica, false);
        root.transform.localPosition = new Vector3(0, GraticuleY, 0);
        var polar = root.AddComponent<PolarBase>();
        polar.shelf = BuildBase(root.transform, "Shelf", ShelfBaseCentre, ShelfBaseRadius, 15);
        polar.full = BuildBase(root.transform, "Full", Vector2.zero, OuterRadius, 30);
        polar.ShowFull(false);
        return root;
    }

    // A disc of the polar grid, clipped to a circle around centre (Antarctica-frame x, z).
    static GameObject BuildBase(Transform parent, string name, Vector2 centre, float radius, int labelStep)
    {
        var root = new GameObject($"{name} Base");
        root.transform.SetParent(parent, false);
        var c = new Vector3(centre.x, 0, centre.y);
        bool Inside(Vector3 p) => new Vector2(p.x - centre.x, p.z - centre.y).magnitude <= radius + 0.01f;
        Vector3 Rim(float degrees, float y) => c + Polar(radius, degrees, y);

        var vertices = new List<Vector3> { c };
        var triangles = new List<int>();
        const int segments = 180;
        for (int i = 0; i <= segments; i++)
        {
            vertices.Add(Rim(i * 360f / segments, 0));
            if (i > 0) triangles.AddRange(new[] { 0, i, i + 1 });
        }
        AddMesh(root.transform, $"{name}Disc", vertices, triangles,
            LoadOrCreate("Assets/Materials/AndroidXR/PolarBase.mat", () => new Material(Shader.Find("Sprites/Default")) { color = new Color(0.55f, 0.45f, 0.22f, 0.55f) }));

        vertices = new List<Vector3>();
        triangles = new List<int>();
        foreach (var (_, r) in Parallels)
            for (int i = 0; i < 720; i++)
            {
                Vector3 a = Polar(r, i * 0.5f, 0.05f), b = Polar(r, (i + 1) * 0.5f, 0.05f);
                if (Inside(a) && Inside(b)) Strip(vertices, triangles, a, b, 0.25f);
            }
        for (int i = 0; i < segments; i++)
            Strip(vertices, triangles, Rim(i * 2f, 0.05f), Rim((i + 1) * 2f, 0.05f), 0.45f);
        for (int lon = -165; lon <= 180; lon += 15)
        {
            if (!ClipMeridian(centre, radius, lon, out float near, out float far)) continue;
            Strip(vertices, triangles, Polar(near, lon, 0.05f), Polar(far, lon, 0.05f), lon % 90 == 0 ? 0.3f : 0.18f);
            if (lon % labelStep == 0) Label(root.transform, LongitudeLabel(lon), Polar(far + 5, lon, 0.1f), lon + 180, 36);
        }
        AddMesh(root.transform, $"{name}Grid", vertices, triangles,
            LoadOrCreate("Assets/Materials/AndroidXR/PolarGrid.mat", () => new Material(Shader.Find("Sprites/Default")) { color = new Color(1, 1, 1, 0.6f) }));

        // Latitude labels along 180°, facing the calving front; longitude labels at the rim, top towards the pole.
        foreach (var (lat, r) in Parallels)
        {
            Vector3 at = Polar(r, 180, 0.1f) + new Vector3(3, 0, 1.5f);
            if (Inside(at)) Label(root.transform, $"{lat}\u00b0S", at, 0, 22);
        }
        if (Inside(Vector3.zero)) Label(root.transform, "South Pole", new Vector3(0, 0.1f, -2.5f), 0, 22);
        return root;
    }

    // The part of a meridian (a ray from the pole, out to 75°S) inside a circle: solve |t u - c| = r.
    static bool ClipMeridian(Vector2 centre, float radius, float lonDegrees, out float near, out float far)
    {
        float lon = lonDegrees * Mathf.Deg2Rad;
        float b = Mathf.Sin(lon) * centre.x + Mathf.Cos(lon) * centre.y;
        float disc = b * b - centre.sqrMagnitude + radius * radius;
        near = far = 0;
        if (disc < 0) return false;
        near = Mathf.Max(0, b - Mathf.Sqrt(disc));
        far = Mathf.Min(OuterRadius, b + Mathf.Sqrt(disc));
        return far - near > 0.01f;
    }

    static Vector3 Polar(float radius, float lonDegrees, float y)
    {
        float lon = lonDegrees * Mathf.Deg2Rad;
        return new Vector3(radius * Mathf.Sin(lon), y, radius * Mathf.Cos(lon));
    }

    static string LongitudeLabel(int lon) => lon switch
    {
        0 => "0\u00b0", 180 => "180\u00b0", < 0 => $"{-lon}\u00b0W", _ => $"{lon}\u00b0E",
    };

    // A flat ribbon in the XZ plane, so line widths scale with the map.
    static void Strip(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, float halfWidth)
    {
        Vector3 side = Vector3.Cross(Vector3.up, (b - a).normalized) * halfWidth;
        int i = vertices.Count;
        vertices.AddRange(new[] { a - side, a + side, b + side, b - side });
        triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
    }

    static void AddMesh(Transform parent, string name, List<Vector3> vertices, List<int> triangles, Material material)
    {
        var mesh = new Mesh { name = $"Polar{name}", indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        mesh.SetVertices(vertices);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        string path = $"{DemFolder}/Polar{name}.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
    }

    static void Label(Transform parent, string value, Vector3 position, float yaw, float size)
    {
        var go = new GameObject(value, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var text = go.AddComponent<TextMeshPro>();
        text.font = Font();
        text.text = value;
        text.fontSize = size;
        text.color = new Color(1, 1, 1, 0.85f);
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        ((RectTransform)go.transform).sizeDelta = new Vector2(30, 6);
        go.transform.localPosition = position;
        go.transform.localRotation = Quaternion.Euler(90, yaw, 0);
    }

    // ---------- Menu ----------

    static void BuildMenu(MenuEvents menu, DepthPlane depthPlane, GameObject graticule)
    {
        var root = menu.transform;
        var keep = new[] { menu.Dems, menu.Antarctica, menu.RadarImagesContainer, menu.CSVPicksContainer,
            menu.MarkObj ? menu.MarkObj.transform : null, menu.MeasureObj ? menu.MeasureObj.transform : null,
            menu.MeasureLine ? menu.MeasureLine.transform : null }.Where(t => t).ToArray();
        foreach (var child in root.Cast<Transform>().ToList())
        {
            if (keep.Any(k => k.IsChildOf(child))) { Debug.Log($"[Experimental] Kept menu child {child.name}"); continue; }
            if (PrefabUtility.IsPartOfPrefabInstance(child.gameObject))
                PrefabUtility.UnpackPrefabInstance(PrefabUtility.GetOutermostPrefabInstanceRoot(child.gameObject), PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            Object.DestroyImmediate(child.gameObject);
        }

        // Comfortable reading and reach distance, slightly below eye level.
        root.localPosition = new Vector3(0, -0.12f, 0.55f);
        root.localRotation = Quaternion.identity;

        var panel = NewUI("Menu Panel", root);
        var canvas = panel.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;
        panel.gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();
        panel.sizeDelta = new Vector2(W, H);
        panel.localPosition = Vector3.zero;
        panel.localRotation = Quaternion.identity;
        panel.localScale = Vector3.one * 0.001f;
        var background = Fill(panel, PanelColor, 8);
        background.raycastTarget = true;

        menu.Title = Text(panel, "Title", "AntARctica", 13, TextMain, 14, 9, 190, 17, FontStyles.Bold);
        Text(panel, "Subtitle", "Ross Ice Shelf \u00b7 ROSETTA-Ice shallow ice radar", 6, TextDim, 14, 26, 220, 9);
        Button(panel, "ButtonHome", "Home", W - 112, 11, 48, 18, b => UnityEventTools.AddBoolPersistentListener(b.onClick, menu.HomeButton, true));
        Button(panel, "ButtonClose", "Close", W - 60, 11, 48, 18, b => UnityEventTools.AddBoolPersistentListener(b.onClick, menu.CloseButton, true));
        Rect(panel, "Divider", 12, 40, W - 24, 0.6f, new Color(1, 1, 1, 0.1f), 0);

        BuildHome(menu, panel, depthPlane, graticule);
        BuildRadarPage(menu, panel);
        BuildGrabHandle(root, panel);

        menu.SubMenuRadar.gameObject.SetActive(false);
        EditorUtility.SetDirty(menu);
    }

    static void BuildHome(MenuEvents menu, RectTransform panel, DepthPlane depthPlane, GameObject graticule)
    {
        var home = Page(panel, "Main Page");
        menu.SubMenuMain = home;
        var layers = Page(home, "Layers Page");
        var browse = Page(home, "Radargrams Page");
        var tabs = home.gameObject.AddComponent<MenuTabs>();
        var tabLayers = Button(home, "Tab Layers", "Layers", 12, 46, 80, 17, b => UnityEventTools.AddIntPersistentListener(b.onClick, tabs.Show, 0));
        var tabBrowse = Button(home, "Tab Radargrams", "Radargrams", 96, 46, 96, 17, b => UnityEventTools.AddIntPersistentListener(b.onClick, tabs.Show, 1));
        tabs.pages = new[] { layers.gameObject, browse.gameObject };
        tabs.tabs = new[] { tabLayers, tabBrowse };
        tabs.Show(0);

        // Layers: left column switches.
        Section(layers, "LAYERS", 12, 72);
        float y = 84;
        menu.AllRadarToggle = Switch(layers, "All Radar Image Toggle", "Radargrams", 12, ref y, true, t => UnityEventTools.AddVoidPersistentListener(t.onValueChanged, menu.MainRadarToggling));
        menu.AllCSVPicksToggle = Switch(layers, "All CSV Picks Toggle", "Layer picks", 12, ref y, false, t => UnityEventTools.AddVoidPersistentListener(t.onValueChanged, menu.MainCSVToggling));
        Switch(layers, "Surface DEM Toggle", "Ice-shelf surface", 12, ref y, true, t => UnityEventTools.AddStringPersistentListener(t.onValueChanged, menu.DemToggle, SurfaceName));
        Switch(layers, "Base DEM Toggle", "Seafloor below the shelf", 12, ref y, true, t => UnityEventTools.AddStringPersistentListener(t.onValueChanged, menu.DemToggle, BedName));
        Switch(layers, "Depth Plane Toggle", "Depth plane", 12, ref y, false, t => UnityEventTools.AddPersistentListener(t.onValueChanged, depthPlane.SetVisible));
        Switch(layers, "Bounding Box Toggle", "Grab the whole map", 12, ref y, false, t => UnityEventTools.AddVoidPersistentListener(t.onValueChanged, menu.BoundingBoxToggle));
        Switch(layers, "Polar Grid Toggle", "Polar grid", 12, ref y, true, t => UnityEventTools.AddPersistentListener(t.onValueChanged, graticule.SetActive));

        // Layers: right column sliders.
        Section(layers, "VERTICAL EXAGGERATION", 170, 72);
        menu.verticalExaggerationSlider = ReadoutSlider(layers, "Vertical Exaggeration Slider", 170, 84, 138, 0.5f, menu.OnVerticalExaggerationSliderUpdated, "{0:0.0}\u00d7", 0.5f, 1);
        Section(layers, "DEPTH PLANE", 170, 108);
        ReadoutSlider(layers, "Depth Plane Slider", 170, 120, 138, BbbDepth / depthPlane.maxDepth, depthPlane.SetDepth01, "{0:0} m", 0, depthPlane.maxDepth);
        Text(layers, "Depth Plane Hint", "Line a reflector up across radargrams.\nThe Beardmore Basal Body sits near 316 m.", 6, TextDim, 170, 138, 140, 20);
        Section(layers, "SCENE", 170, 166);
        Button(layers, "Reset All Button", "Reset all radargrams", 170, 178, 138, 18, b => UnityEventTools.AddVoidPersistentListener(b.onClick, menu.ResetButton));
        float y2 = 202;
        Switch(layers, "Full Polar Base Toggle", "Full polar base", 170, ref y2, false, t => UnityEventTools.AddPersistentListener(t.onValueChanged, graticule.GetComponent<PolarBase>().ShowFull));

        // Radargram browser.
        var browser = menu.gameObject.GetComponent<RadargramBrowser>();
        if (!browser) browser = menu.gameObject.AddComponent<RadargramBrowser>();
        browser.antarctica = menu.Antarctica;
        var radars = menu.RadarImagesContainer.Cast<Transform>().OrderBy(r => Number(r.name)).ThenBy(r => r.name).ToList();
        Section(browse, $"RADARGRAMS ({radars.Count})   TAP ONE TO FLY THERE", 12, 72);
        const int columns = 6;
        const float bw = 46, bh = 17, gap = 4;
        for (int i = 0; i < radars.Count; i++)
        {
            var radar = radars[i];
            Button(browse, $"Fly To {radar.name}", radar.name, 12 + i % columns * (bw + gap), 84 + i / columns * (bh + gap), bw, bh,
                b => UnityEventTools.AddObjectPersistentListener(b.onClick, browser.FlyTo, radar));
        }
    }

    static void BuildRadarPage(MenuEvents menu, RectTransform panel)
    {
        var page = Page(panel, "Radar Page");
        menu.SubMenuRadar = page;

        Section(page, "SHOW", 12, 48);
        float y = 60;
        menu.RadarToggle = Switch(page, "Radar Image Toggle", "Radargram", 12, ref y, true, t => UnityEventTools.AddVoidPersistentListener(t.onValueChanged, menu.RadarToggling));
        menu.CSVPicksToggle = Switch(page, "CSV Picks Toggle", "Layer picks", 12, ref y, true, t => UnityEventTools.AddVoidPersistentListener(t.onValueChanged, menu.CSVToggling));
        menu.MeasurementToggle = Switch(page, "Measure Toggle", "Measure distance", 12, ref y, false, t =>
        {
            UnityEventTools.AddBoolPersistentListener(t.onValueChanged, menu.MeasureObj.SetActive, false);
            UnityEventTools.AddBoolPersistentListener(t.onValueChanged, menu.MeasureLine.SetActive, false);
        });

        Section(page, "SELECTED POINT", 12, 132);
        var readout = Rect(page, "Readout", 12, 144, 140, 54, Raised, 4);
        menu.MarkTMP = Text(readout, "MarkTMP", "Pinch a radargram to drop a point.", 6.5f, TextMain, 6, 5, 128, 46);
        Button(page, "ButtonWrite", "Save point", 12, 204, 68, 18, b => UnityEventTools.AddVoidPersistentListener(b.onClick, menu.WriteButton));
        Button(page, "ButtonReset", "Reset", 84, 204, 68, 18, b => UnityEventTools.AddVoidPersistentListener(b.onClick, menu.ResetButton));

        Section(page, "ADJUST", 170, 48);
        menu.horizontalSlider = InfoSlider(page, "Horizontal Slider", "Width", 170, 60, 0.5f, menu.OnHorizontalSliderUpdated, out menu.HorizontalTMP);
        menu.verticalSlider = InfoSlider(page, "Vertical Slider", "Height", 170, 94, 0.5f, menu.OnVerticalSliderUpdated, out menu.VerticalTMP);
        menu.rotationSlider = InfoSlider(page, "Rotation Slider", "Rotation", 170, 128, 0, menu.OnRotateSliderUpdated, out menu.RotationDegreeTMP);
        menu.transparencySlider = InfoSlider(page, "Transparency Slider", "Transparency", 170, 162, 0, menu.OnTransparencySliderUpdated, out menu.TransparencyTMP);
        Text(page, "Strain Hint", "Percentages are the strain implied by stretching.", 5.5f, TextDim, 170, 198, 140, 16);
    }

    // A grab bar under the panel moves the whole menu.
    static void BuildGrabHandle(Transform root, RectTransform panel)
    {
        Rect(panel, "Grab Bar", W / 2 - 40, H - 8, 80, 4.5f, new Color(1, 1, 1, 0.35f), 2.2f);
        var handle = new GameObject("Grab Handle", typeof(BoxCollider));
        handle.transform.SetParent(root, false);
        handle.transform.localPosition = new Vector3(0, -(H / 2 - 6) * 0.001f, 0);
        var collider = handle.GetComponent<BoxCollider>();
        collider.size = new Vector3(0.12f, 0.025f, 0.02f);

        var body = root.GetComponent<Rigidbody>();
        if (!body) body = root.gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        var grab = root.GetComponent<XRGrabInteractable>();
        if (!grab) grab = root.gameObject.AddComponent<XRGrabInteractable>();
        grab.colliders.Clear();
        grab.colliders.Add(collider);
        grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
        grab.throwOnDetach = false;
        grab.useDynamicAttach = true;
    }

    // Every MenuEvents reference is assigned, both DEMs exist and every control has a wired listener.
    static void Verify(MenuEvents menu)
    {
        var problems = new List<string>();
        foreach (var field in typeof(MenuEvents).GetFields(BindingFlags.Public | BindingFlags.Instance))
            if (typeof(Object).IsAssignableFrom(field.FieldType) && !(Object)field.GetValue(menu))
                problems.Add($"MenuEvents.{field.Name} is unassigned");
        foreach (var name in new[] { SurfaceName, BedName })
            if (!menu.Dems.Find(name)) problems.Add($"DEM {name} is missing");
        var controls = menu.GetComponentsInChildren<Selectable>(true);
        foreach (var control in controls)
        {
            UnityEventBase onChange = control switch { Button b => b.onClick, Toggle t => t.onValueChanged, Slider s => s.onValueChanged, _ => null };
            if (onChange == null) continue;
            if (onChange.GetPersistentEventCount() == 0) problems.Add($"{control.name} has no listener");
            for (int i = 0; i < onChange.GetPersistentEventCount(); i++)
                if (!onChange.GetPersistentTarget(i)) problems.Add($"{control.name} listener {i} has no target");
        }
        foreach (var problem in problems) Debug.LogError($"[Experimental] {problem}");
        Debug.Log($"[Experimental] Verified {controls.Length} controls: {problems.Count} problems");
    }

    // ---------- Widgets (all sizes in mm, positions from the parent's top-left corner) ----------

    static RectTransform NewUI(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform)) { layer = LayerMask.NameToLayer("UI") };
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        return rt;
    }

    static RectTransform Place(RectTransform rt, float x, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
        rt.anchoredPosition3D = new Vector3(x, -y, 0);
        rt.sizeDelta = new Vector2(w, h);
        rt.localScale = Vector3.one;
        rt.localRotation = Quaternion.identity;
        return rt;
    }

    static RectTransform Page(RectTransform parent, string name) => Place(NewUI(name, parent), 0, 0, W, H);

    static Sprite BuiltinSprite(string name) => AssetDatabase.GetBuiltinExtraResource<Sprite>(name);

    // UISprite has 10 px rounded corners; the multiplier turns that into the radius in mm.
    static Image Fill(RectTransform rt, Color colour, float radius)
    {
        var image = rt.gameObject.AddComponent<Image>();
        image.color = colour;
        image.raycastTarget = false;
        if (radius > 0)
        {
            image.sprite = BuiltinSprite("UI/Skin/UISprite.psd");
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 10f / radius;
        }
        return image;
    }

    static RectTransform Rect(RectTransform parent, string name, float x, float y, float w, float h, Color colour, float radius)
    {
        var rt = Place(NewUI(name, parent), x, y, w, h);
        Fill(rt, colour, radius);
        return rt;
    }

    static TMP_FontAsset Font() => TMP_Settings.defaultFontAsset
        ? TMP_Settings.defaultFontAsset
        : AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");

    static TMP_Text Text(RectTransform parent, string name, string value, float size, Color colour, float x, float y, float w, float h,
        FontStyles style = FontStyles.Normal, TextAlignmentOptions alignment = TextAlignmentOptions.TopLeft)
    {
        var rt = Place(NewUI(name, parent), x, y, w, h);
        var text = rt.gameObject.AddComponent<TextMeshProUGUI>();
        text.font = Font();
        text.text = value;
        text.fontSize = size;
        text.color = colour;
        text.fontStyle = style;
        text.alignment = alignment;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.raycastTarget = false;
        return text;
    }

    static void Section(RectTransform parent, string label, float x, float y)
    {
        var text = Text(parent, $"{label} Header", label, 5.5f, TextDim, x, y, 290, 9, FontStyles.Bold);
        text.characterSpacing = 6;
    }

    static ColorBlock Tint(Color normal) => new()
    {
        normalColor = normal,
        highlightedColor = Color.Lerp(normal, Color.white, 0.18f),
        pressedColor = Accent,
        selectedColor = normal,
        disabledColor = new Color(normal.r, normal.g, normal.b, 0.4f),
        colorMultiplier = 1,
        fadeDuration = 0.08f,
    };

    static Button Button(RectTransform parent, string name, string label, float x, float y, float w, float h, System.Action<Button> wire)
    {
        var rt = Place(NewUI(name, parent), x, y, w, h);
        var image = Fill(rt, Color.white, 4);
        image.raycastTarget = true;
        var button = rt.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.colors = Tint(Raised);
        Text(rt, "Label", label, 7, TextMain, 0, 0, w, h, FontStyles.Normal, TextAlignmentOptions.Center);
        wire(button);
        return button;
    }

    static Toggle Switch(RectTransform parent, string name, string label, float x, ref float y, bool isOn, System.Action<Toggle> wire)
    {
        const float rowWidth = 142, rowHeight = 19;
        var row = Place(NewUI(name, parent), x, y, rowWidth, rowHeight);
        y += 22;
        var hit = Fill(row, Color.white, 4);
        hit.raycastTarget = true;
        var toggle = row.gameObject.AddComponent<Toggle>();
        toggle.targetGraphic = hit;
        toggle.colors = new ColorBlock
        {
            normalColor = new Color(1, 1, 1, 0), highlightedColor = new Color(1, 1, 1, 0.07f), pressedColor = new Color(1, 1, 1, 0.14f),
            selectedColor = new Color(1, 1, 1, 0), disabledColor = new Color(1, 1, 1, 0), colorMultiplier = 1, fadeDuration = 0.08f,
        };
        Text(row, "Label", label, 7, TextMain, 5, 0, 100, rowHeight, FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
        var track = Rect(row, "Track", rowWidth - 36, 2.5f, 32, 14, Color.white, 7);
        var knob = Place(NewUI("Knob", track), 0, 0, 11, 11);
        var knobImage = knob.gameObject.AddComponent<Image>();
        knobImage.sprite = BuiltinSprite("UI/Skin/Knob.psd");
        knobImage.raycastTarget = false;
        var visual = row.gameObject.AddComponent<ToggleSwitch>();
        visual.knob = knob;
        visual.track = track.GetComponent<Image>();
        visual.onColor = Accent;
        toggle.SetIsOnWithoutNotify(isOn);
        visual.Apply(isOn);
        wire(toggle);
        return toggle;
    }

    static Slider SliderControl(RectTransform parent, string name, float x, float y, float w, float value, UnityAction<float> onChanged)
    {
        var go = DefaultControls.CreateSlider(new DefaultControls.Resources
        {
            standard = BuiltinSprite("UI/Skin/UISprite.psd"),
            background = BuiltinSprite("UI/Skin/Background.psd"),
            knob = BuiltinSprite("UI/Skin/Knob.psd"),
        });
        go.name = name;
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = LayerMask.NameToLayer("UI");
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        Place(rt, x, y, w, 14);

        var background = (RectTransform)go.transform.Find("Background");
        background.anchorMin = new Vector2(0, 0.38f);
        background.anchorMax = new Vector2(1, 0.62f);
        var backgroundImage = background.GetComponent<Image>();
        backgroundImage.sprite = BuiltinSprite("UI/Skin/UISprite.psd");
        backgroundImage.pixelsPerUnitMultiplier = 6;
        backgroundImage.color = new Color(0.27f, 0.32f, 0.40f);

        var fillArea = (RectTransform)go.transform.Find("Fill Area");
        fillArea.anchorMin = new Vector2(0, 0.38f);
        fillArea.anchorMax = new Vector2(1, 0.62f);
        fillArea.offsetMin = new Vector2(0, 0);
        fillArea.offsetMax = new Vector2(-7, 0);
        var fill = (RectTransform)fillArea.Find("Fill");
        fill.sizeDelta = new Vector2(7, 0);
        var fillImage = fill.GetComponent<Image>();
        fillImage.sprite = BuiltinSprite("UI/Skin/UISprite.psd");
        fillImage.pixelsPerUnitMultiplier = 6;
        fillImage.color = Accent;

        var slideArea = (RectTransform)go.transform.Find("Handle Slide Area");
        slideArea.offsetMin = new Vector2(7, 0);
        slideArea.offsetMax = new Vector2(-7, 0);
        var handle = (RectTransform)slideArea.Find("Handle");
        handle.sizeDelta = new Vector2(14, 0);

        var slider = go.GetComponent<Slider>();
        slider.colors = Tint(Color.white);
        slider.minValue = 0;
        slider.maxValue = 1;
        slider.SetValueWithoutNotify(value);
        UnityEventTools.AddPersistentListener(slider.onValueChanged, onChanged);
        return slider;
    }

    static Slider ReadoutSlider(RectTransform parent, string name, float x, float y, float w, float value, UnityAction<float> onChanged,
        string format, float offset, float scale)
    {
        var text = Text(parent, $"{name} Value", "", 7, Accent, x, y - 12, w, 10, FontStyles.Bold, TextAlignmentOptions.TopRight);
        var slider = SliderControl(parent, name, x, y, w, value, onChanged);
        var readout = slider.gameObject.AddComponent<SliderReadout>();
        readout.slider = slider;
        readout.text = text;
        readout.format = format;
        readout.offset = offset;
        readout.scale = scale;
        readout.Show(value);
        return slider;
    }

    static Slider InfoSlider(RectTransform parent, string name, string label, float x, float y, float value, UnityAction<float> onChanged, out TMP_Text info)
    {
        Text(parent, $"{name} Label", label, 6.5f, TextDim, x, y, 60, 10);
        info = Text(parent, $"{name} Info", "", 6.5f, TextMain, x + 40, y, 98, 10, FontStyles.Normal, TextAlignmentOptions.TopRight);
        return SliderControl(parent, name, x, y + 11, 138, value, onChanged);
    }

    static int Number(string name)
    {
        var match = Regex.Match(name, @"\d+");
        return match.Success ? int.Parse(match.Value) : int.MaxValue;
    }

    static T LoadOrCreate<T>(string path, System.Func<T> create) where T : Object
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset) return asset;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        asset = create();
        AssetDatabase.CreateAsset(asset, path);
        return asset;
    }

    // ---------- Screenshots (the scene is not saved) ----------

    [MenuItem("antARctica/4. Capture experimental-xr screenshots")]
    public static void Screenshots()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var menu = Object.FindAnyObjectByType<MenuEvents>(FindObjectsInactive.Include);
        var panel = (RectTransform)menu.transform.Find("Menu Panel");
        string folder = Path.GetFullPath("Logs/screenshots");
        Directory.CreateDirectory(folder);

        var cam = new GameObject("Screenshot Camera").AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.16f, 0.17f, 0.19f);
        cam.nearClipPlane = 0.01f;
        cam.farClipPlane = 300;
        cam.fieldOfView = 38;

        void MenuShot(string file)
        {
            cam.transform.SetPositionAndRotation(panel.position - panel.forward * 0.42f, panel.rotation);
            Capture(cam, Path.Combine(folder, file), 1600, 1250);
        }

        var tabs = menu.SubMenuMain.GetComponent<MenuTabs>();
        menu.SubMenuRadar.gameObject.SetActive(false);
        menu.SubMenuMain.gameObject.SetActive(true);
        tabs.Show(0);
        MenuShot("menu-layers.png");
        tabs.Show(1);
        MenuShot("menu-radargrams.png");

        // Example values for the radargram page; at runtime MenuEvents fills these in.
        menu.SubMenuMain.gameObject.SetActive(false);
        menu.SubMenuRadar.gameObject.SetActive(true);
        menu.Title.text = "L470";
        menu.HorizontalTMP.text = "81.3 \u2192 89.4 km   +10%";
        menu.VerticalTMP.text = "550 \u2192 550 m   0%";
        menu.RotationDegreeTMP.text = "0\u00b0";
        menu.TransparencyTMP.text = "40%";
        menu.MarkTMP.text = "L470\nAlong track   42.7 km\nDepth below surface   318 m";
        menu.transparencySlider.SetValueWithoutNotify(0.4f);
        MenuShot("menu-radargram.png");

        menu.gameObject.SetActive(false);
        var plane = Object.FindAnyObjectByType<DepthPlane>(FindObjectsInactive.Include);
        plane.gameObject.SetActive(true);
        Vector3 centre = menu.Antarctica.TransformPoint(new Vector3(-9.5f, -2f, -91f));
        cam.fieldOfView = 50;
        cam.transform.position = centre + new Vector3(0, 11, -17);
        cam.transform.LookAt(centre);
        Capture(cam, Path.Combine(folder, "scene-overview.png"), 1920, 1080);
        cam.transform.position = centre + new Vector3(6, 2.2f, -9);
        cam.transform.LookAt(centre + new Vector3(0, -0.4f, 0));
        Capture(cam, Path.Combine(folder, "scene-closeup.png"), 1920, 1080);
        plane.gameObject.SetActive(false);
        cam.transform.position = centre + new Vector3(0, 11, -17);
        cam.transform.LookAt(centre);
        menu.RadarImagesContainer.gameObject.SetActive(false);
        Capture(cam, Path.Combine(folder, "scene-terrain-only.png"), 1920, 1080);
        Object.DestroyImmediate(cam.gameObject);
    }

    // Straight down: the radargram area, then the whole polar base.
    public static void TopViews()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var menu = Object.FindAnyObjectByType<MenuEvents>(FindObjectsInactive.Include);
        menu.gameObject.SetActive(false);
        string folder = Path.GetFullPath("Logs/screenshots");
        Directory.CreateDirectory(folder);
        var cam = new GameObject("Screenshot Camera").AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.16f, 0.17f, 0.19f);
        cam.orthographic = true;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 500;
        Transform map = menu.Antarctica;
        void Top(string file, Vector3 centre, float halfSize)
        {
            cam.transform.SetPositionAndRotation(map.TransformPoint(centre) + Vector3.up * 100, Quaternion.Euler(90, 0, 0));
            cam.orthographicSize = halfSize * map.lossyScale.x;
            Capture(cam, Path.Combine(folder, file), 1600, 1600);
        }
        Top("top-shelf.png", new Vector3(-9.5f, 0, -91f), 55);
        Top("top-shelf-base.png", new Vector3(ShelfBaseCentre.x, 0, ShelfBaseCentre.y), ShelfBaseRadius + 10);
        Object.FindAnyObjectByType<PolarBase>(FindObjectsInactive.Include).ShowFull(true);
        Top("top-polar-base.png", Vector3.zero, OuterRadius + 14);
        Object.DestroyImmediate(cam.gameObject);
    }

    // What the wearer sees from the starting spot, then stepping back along the floor.
    public static void UserViews()
    {
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        string folder = Path.GetFullPath("Logs/screenshots");
        Directory.CreateDirectory(folder);
        var head = Camera.main.transform;
        // The XR Origin uses Device tracking, so the head starts at the rig's origin, not 1.6 m up.
        Vector3 eye = head.position;
        var cam = new GameObject("Screenshot Camera").AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.16f, 0.17f, 0.19f);
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 300;
        cam.fieldOfView = 60;
        foreach (float back in new[] { 0f, 10f, 25f })
        {
            cam.transform.SetPositionAndRotation(eye - Vector3.forward * back, Quaternion.Euler(8, 0, 0));
            Capture(cam, Path.Combine(folder, $"view-back-{back:0}m.png"), 1920, 1080);
        }
        Object.DestroyImmediate(cam.gameObject);
    }

    static void Capture(Camera cam, string path, int width, int height)
    {
        Canvas.ForceUpdateCanvases();
        foreach (var text in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude))
            text.ForceMeshUpdate();
        var target = new RenderTexture(width, height, 24) { antiAliasing = 8 };
        cam.targetTexture = target;
        cam.aspect = (float)width / height;
        cam.Render();
        RenderTexture.active = target;
        var image = new Texture2D(width, height, TextureFormat.RGB24, false);
        image.ReadPixels(new UnityEngine.Rect(0, 0, width, height), 0, 0);
        image.Apply();
        File.WriteAllBytes(path, image.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = null;
        Object.DestroyImmediate(target);
        Object.DestroyImmediate(image);
        Debug.Log($"[Experimental] Saved {path}");
    }
}
