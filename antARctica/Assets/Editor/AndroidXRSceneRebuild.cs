using System.Collections.Generic;
using System.Linq;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.PackageManager.UI;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;
using UnityEngine.XR.Interaction.Toolkit.UI;

// Converts the HoloLens (MRTK) scene to Android XR.
// Run "Import XR Samples" once (it triggers a recompile), then "Rebuild Scene".
// Batch mode: Unity -batchmode -quit -projectPath <path> -executeMethod AndroidXRSceneRebuild.<Method>
public static class AndroidXRSceneRebuild
{
    const string ScenePath = "Assets/Scenes/antarctica.unity";
    const string RadarPrefabPath = "Assets/Prefabs/radarImage.prefab";
    const string BackplateMaterialPath = "Assets/Materials/AndroidXR/MenuBackplate.mat";
    const float Mm = 0.001f; // Canvases use 1 unit = 1 mm.

    static readonly (string package, string sample)[] Samples =
    {
        ("com.unity.xr.interaction.toolkit", "Starter Assets"),
        ("com.unity.xr.hands", "HandVisualizer"),
        ("com.unity.xr.interaction.toolkit", "Hands Interaction Demo"),
    };

    // MRTK PinchSlider start/end distances along its local Y axis, copied from the original scene.
    static readonly Dictionary<string, (float start, float end, float value)> Sliders = new()
    {
        { "Vertical Exaggeration Slider", (-0.036118742f, 0.035961412f, 0.5f) },
        { "Transparency Slider", (-0.03578194f, 0.035774786f, 0f) },
        { "Horizontal Slider", (-0.03580455f, 0.03569305f, 0.5f) },
        { "Rotation Slider", (-0.03578949f, 0.03576724f, 0f) },
        { "Vertical Slider", (-0.03578949f, 0.035714466f, 0.5f) },
    };

    // The MRTK buttons were icon-only; their hidden text just said "Toggle".
    static readonly Dictionary<string, string> ButtonLabels = new()
    {
        { "ButtonReset", "Reset" }, { "ButtonClose", "Close" }, { "ButtonHome", "Home" }, { "ButtonWrite", "Write" },
    };

    [MenuItem("antARctica/1. Import XR Samples")]
    public static void ImportSamples()
    {
        foreach (var (package, name) in Samples)
        {
            var all = Sample.FindByPackage(package, null).ToList();
            var sample = all.FirstOrDefault(s => s.displayName == name);
            if (string.IsNullOrEmpty(sample.displayName))
                throw new System.Exception($"[Rebuild] Sample '{name}' not found in {package}. Available: {string.Join(", ", all.Select(s => s.displayName))}");
            if (sample.isImported) { Debug.Log($"[Rebuild] Already imported: {name}"); continue; }
            if (!sample.Import(Sample.ImportOptions.HideImportWindow))
                throw new System.Exception($"[Rebuild] Failed to import sample '{name}'");
            Debug.Log($"[Rebuild] Imported sample '{name}' to {sample.importPath}");
        }
        AssetDatabase.Refresh();
    }

    [MenuItem("antARctica/2. Rebuild Scene for Android XR")]
    public static void Rebuild()
    {
        var rigPrefab = FindSamplePrefab("XR Interaction Hands Setup", "XR Origin Hands (XR Rig)");
        if (rigPrefab == null)
            throw new System.Exception("[Rebuild] Hands Interaction Demo prefab not found. Run ImportSamples first.");

        FixRadarPrefab();

        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        if (Object.FindAnyObjectByType<XROrigin>(FindObjectsInactive.Include))
            throw new System.Exception($"[Rebuild] {ScenePath} is already rebuilt. Restore it from git before running again.");
        var cam = ReplaceRig(scene, rigPrefab);
        var menu = Object.FindAnyObjectByType<MenuEvents>(FindObjectsInactive.Include);
        RebuildMenu(menu, cam);
        SetupGrab(menu.Antarctica.gameObject, 0.25f, 4f);
        StripMissingScripts(scene);
        FixMissingMaterials(scene, menu.transform);
        UnwrapSliderLabels(menu.transform);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[Rebuild] Done");
    }

    static GameObject FindSamplePrefab(params string[] names)
    {
        var paths = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Samples" }).Select(AssetDatabase.GUIDToAssetPath).ToList();
        foreach (var name in names)
        {
            var path = paths.FirstOrDefault(p => System.IO.Path.GetFileNameWithoutExtension(p) == name);
            if (path != null) { Debug.Log($"[Rebuild] Using rig prefab {path}"); return AssetDatabase.LoadAssetAtPath<GameObject>(path); }
        }
        return null;
    }

    static void FixRadarPrefab()
    {
        var root = PrefabUtility.LoadPrefabContents(RadarPrefabPath);
        int removed = GameObjectUtility.RemoveMonoBehavioursWithMissingScript(root);
        SetupGrab(root, 0.5f, 1.5f);
        PrefabUtility.SaveAsPrefabAsset(root, RadarPrefabPath);
        PrefabUtility.UnloadPrefabContents(root);
        Debug.Log($"[Rebuild] radarImage.prefab: removed {removed} missing scripts, added XRGrabInteractable");
    }

    static Camera ReplaceRig(Scene scene, GameObject rigPrefab)
    {
        var roots = scene.GetRootGameObjects();
        var oldCam = roots.SelectMany(r => r.GetComponentsInChildren<Camera>(true)).FirstOrDefault();
        Vector3 position = oldCam ? oldCam.transform.position : Vector3.zero;
        float yaw = oldCam ? oldCam.transform.eulerAngles.y : 0f;
        float near = oldCam ? oldCam.nearClipPlane : 0.1f;

        foreach (var root in roots)
            if (root.name is "MixedRealityPlayspace" or "MixedRealityToolkit" or "AsyncCoroutineRunner" or "EventSystem")
            {
                Debug.Log($"[Rebuild] Removed {root.name}");
                Object.DestroyImmediate(root);
            }

        var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab, scene);
        rig.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));

        // Device mode keeps the HoloLens convention: the scene origin is at eye height, not the floor.
        var origin = rig.GetComponentInChildren<XROrigin>(true);
        origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;
        origin.CameraYOffset = 0f;

        // Black is transparent on the optical see-through display.
        var cam = origin.Camera;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.clear;
        cam.nearClipPlane = near;
        cam.tag = "MainCamera";

        if (!Object.FindAnyObjectByType<EventSystem>(FindObjectsInactive.Include))
            new GameObject("EventSystem", typeof(EventSystem), typeof(XRUIInputModule));
        Debug.Log($"[Rebuild] Added {rig.name} at {position}");
        return cam;
    }

    static void SetupGrab(GameObject go, float minScale, float maxScale)
    {
        var grab = go.GetComponent<XRGrabInteractable>();
        if (!grab) grab = go.AddComponent<XRGrabInteractable>();
        grab.selectMode = InteractableSelectMode.Multiple;
        grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
        grab.useDynamicAttach = true;
        grab.throwOnDetach = false;
        // Only this object's collider, so parent and child interactables don't share colliders.
        grab.colliders.Clear();
        grab.colliders.Add(go.GetComponent<BoxCollider>());

        var body = go.GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;

        var transformer = go.GetComponent<XRGeneralGrabTransformer>();
        if (!transformer) transformer = go.AddComponent<XRGeneralGrabTransformer>();
        transformer.allowTwoHandedScaling = true;
        transformer.minimumScaleRatio = minScale;
        transformer.maximumScaleRatio = maxScale;
        grab.startingSingleGrabTransformers = new List<XRBaseGrabTransformer> { transformer };
        grab.startingMultipleGrabTransformers = new List<XRBaseGrabTransformer> { transformer };
        EditorUtility.SetDirty(go);
    }

    static void RebuildMenu(MenuEvents menu, Camera cam)
    {
        menu.AllRadarToggle = MakeToggle(menu, cam, "All Radar Image Toggle", true, t => UnityEventTools.AddVoidPersistentListener(t.onValueChanged, menu.MainRadarToggling));
        menu.AllCSVPicksToggle = MakeToggle(menu, cam, "All CSV Picks Toggle", true, t => UnityEventTools.AddVoidPersistentListener(t.onValueChanged, menu.MainCSVToggling));
        MakeToggle(menu, cam, "Bounding Box Toggle", false, t => UnityEventTools.AddVoidPersistentListener(t.onValueChanged, menu.BoundingBoxToggle));
        MakeToggle(menu, cam, "Base DEM Toggle", true, t => UnityEventTools.AddStringPersistentListener(t.onValueChanged, menu.DemToggle, "Bedmap2_bed"));
        MakeToggle(menu, cam, "Surface DEM Toggle", true, t => UnityEventTools.AddStringPersistentListener(t.onValueChanged, menu.DemToggle, "Bedmap2_surface_RIS"));
        menu.MeasurementToggle = MakeToggle(menu, cam, "Measure Toggle", false, t =>
        {
            UnityEventTools.AddBoolPersistentListener(t.onValueChanged, menu.MeasureObj.SetActive, false);
            UnityEventTools.AddBoolPersistentListener(t.onValueChanged, menu.MeasureLine.SetActive, false);
        });
        MakeToggle(menu, cam, "Picking Toggle", false, t => t.interactable = false); // Disabled in the HoloLens version too.
        menu.CSVPicksToggle = MakeToggle(menu, cam, "CSV Picks Toggle", true, t => UnityEventTools.AddVoidPersistentListener(t.onValueChanged, menu.CSVToggling));
        menu.RadarToggle = MakeToggle(menu, cam, "Radar Image Toggle", true, t => UnityEventTools.AddVoidPersistentListener(t.onValueChanged, menu.RadarToggling));

        MakeButton(menu, cam, "ButtonReset", b => UnityEventTools.AddVoidPersistentListener(b.onClick, menu.ResetButton));
        MakeButton(menu, cam, "ButtonClose", b => UnityEventTools.AddBoolPersistentListener(b.onClick, menu.CloseButton, true));
        MakeButton(menu, cam, "ButtonHome", b => UnityEventTools.AddBoolPersistentListener(b.onClick, menu.HomeButton, true));
        MakeButton(menu, cam, "ButtonWrite", b => UnityEventTools.AddVoidPersistentListener(b.onClick, menu.WriteButton));
        Remove(FindDeep(menu.transform, "ButtonMiniMap"), "it only toggled an MRTK solver");

        menu.verticalExaggerationSlider = MakeSlider(menu, cam, "Vertical Exaggeration Slider", menu.OnVerticalExaggerationSliderUpdated);
        menu.transparencySlider = MakeSlider(menu, cam, "Transparency Slider", menu.OnTransparencySliderUpdated);
        menu.horizontalSlider = MakeSlider(menu, cam, "Horizontal Slider", menu.OnHorizontalSliderUpdated);
        menu.rotationSlider = MakeSlider(menu, cam, "Rotation Slider", menu.OnRotateSliderUpdated);
        menu.verticalSlider = MakeSlider(menu, cam, "Vertical Slider", menu.OnVerticalSliderUpdated);
        EditorUtility.SetDirty(menu);
    }

    static Toggle MakeToggle(MenuEvents menu, Camera cam, string name, bool isOn, System.Action<Toggle> wire)
    {
        var old = FindDeep(menu.transform, name);
        if (!old) return null;
        var (center, size) = Bounds(old);
        var canvas = CreateCanvas(old, center, old.rotation, size, cam);
        var go = DefaultControls.CreateToggle(UiResources());
        Object.DestroyImmediate(go.transform.Find("Label").gameObject); // The scene keeps its 3D labels.
        Stretch(go.transform, canvas, 0);
        Stretch(go.transform.Find("Background"), go.transform, 0);
        Stretch(go.transform.Find("Background/Checkmark"), go.transform.Find("Background"), size.y / Mm * 0.15f);
        var toggle = go.GetComponent<Toggle>();
        toggle.SetIsOnWithoutNotify(isOn);
        wire(toggle);
        Remove(old, null);
        canvas.name = name;
        return toggle;
    }

    static Button MakeButton(MenuEvents menu, Camera cam, string name, System.Action<Button> wire)
    {
        var old = FindDeep(menu.transform, name);
        if (!old) return null;
        var label = ButtonLabels[name];
        var (center, size) = Bounds(old);
        var canvas = CreateCanvas(old, center, old.rotation, size, cam);
        var go = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button));
        Stretch(go.transform, canvas, 0);
        var image = go.GetComponent<Image>();
        image.sprite = UiResources().standard;
        image.type = Image.Type.Sliced;
        var text = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        Stretch(text.transform, go.transform, 1);
        text.text = label;
        text.enableAutoSizing = true;
        text.fontSizeMin = 2;
        text.fontSizeMax = 8;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.black;
        var button = go.GetComponent<Button>();
        wire(button);
        Remove(old, null);
        canvas.name = name;
        return button;
    }

    static Slider MakeSlider(MenuEvents menu, Camera cam, string name, UnityEngine.Events.UnityAction<float> onChanged)
    {
        var old = FindDeep(menu.transform, name);
        if (!old) return null;
        var (startDistance, endDistance, value) = Sliders[name];
        Vector3 start = old.TransformPoint(Vector3.up * startDistance);
        Vector3 end = old.TransformPoint(Vector3.up * endDistance);
        Vector3 direction = (end - start).normalized;
        var rotation = Quaternion.LookRotation(old.forward, Vector3.Cross(old.forward, direction));
        var canvas = CreateCanvas(old, (start + end) / 2, rotation, new Vector2(Vector3.Distance(start, end), 0.012f), cam);
        var go = DefaultControls.CreateSlider(UiResources());
        Stretch(go.transform, canvas, 0);
        var slider = go.GetComponent<Slider>();
        slider.minValue = 0;
        slider.maxValue = 1;
        slider.SetValueWithoutNotify(value);
        UnityEventTools.AddPersistentListener(slider.onValueChanged, onChanged);
        Remove(old, null);
        canvas.name = name;
        return slider;
    }

    static (Vector3 center, Vector2 size) Bounds(Transform t)
    {
        var box = t.GetComponent<BoxCollider>();
        if (!box) return (t.position, new Vector2(0.032f, 0.032f));
        var size = Vector3.Scale(box.size, t.lossyScale);
        return (t.TransformPoint(box.center), new Vector2(Mathf.Abs(size.x), Mathf.Abs(size.y)));
    }

    static RectTransform CreateCanvas(Transform old, Vector3 center, Quaternion rotation, Vector2 sizeMeters, Camera cam)
    {
        var go = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(TrackedDeviceGraphicRaycaster));
        go.layer = LayerMask.NameToLayer("UI");
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = cam;
        var rt = (RectTransform)go.transform;
        rt.sizeDelta = sizeMeters / Mm;
        rt.SetPositionAndRotation(center, rotation);
        rt.localScale = Vector3.one * Mm;
        rt.SetParent(old.parent, true);
        rt.SetSiblingIndex(old.GetSiblingIndex());
        return rt;
    }

    static void Stretch(Transform child, Transform parent, float padding)
    {
        var rt = (RectTransform)child;
        rt.SetParent(parent, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.one * padding;
        rt.offsetMax = -Vector2.one * padding;
        rt.localScale = Vector3.one;
        rt.localRotation = Quaternion.identity;
        rt.anchoredPosition3D = new Vector3(rt.anchoredPosition.x, rt.anchoredPosition.y, 0);
        child.gameObject.layer = parent.gameObject.layer;
    }

    static DefaultControls.Resources UiResources() => new()
    {
        standard = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"),
        background = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd"),
        knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd"),
        checkmark = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Checkmark.psd"),
    };

    static Transform FindDeep(Transform root, string name)
    {
        var found = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.Trim() == name);
        if (!found) Debug.LogWarning($"[Rebuild] '{name}' not found under {root.name}");
        return found;
    }

    static void Remove(Transform t, string reason)
    {
        if (!t) return;
        if (PrefabUtility.IsPartOfPrefabInstance(t.gameObject))
            PrefabUtility.UnpackPrefabInstance(PrefabUtility.GetOutermostPrefabInstanceRoot(t.gameObject), PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        if (reason != null) Debug.Log($"[Rebuild] Removed {t.name}: {reason}");
        Object.DestroyImmediate(t.gameObject);
    }

    static void StripMissingScripts(Scene scene)
    {
        int removed = 0;
        foreach (var t in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)))
        {
            if (PrefabUtility.IsPrefabAssetMissing(t.gameObject)) continue;
            try { removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject); }
            catch (System.Exception e) { Debug.LogWarning($"[Rebuild] Could not strip {t.name}: {e.Message}"); }
        }
        Debug.Log($"[Rebuild] Removed {removed} missing-script components from the scene");
    }

    // Slider tick labels are single lines padded with spaces; Unity 6's TMP font is wider, so they wrapped.
    static void UnwrapSliderLabels(Transform menu)
    {
        foreach (var text in menu.GetComponentsInChildren<TMP_Text>(true).Where(t => t.name.StartsWith("Slider ")))
        {
            text.textWrappingMode = TextWrappingModes.NoWrap;
            EditorUtility.SetDirty(text);
        }
    }

    // MRTK's shaders were deleted with the toolkit, so its materials render pink.
    static void FixMissingMaterials(Scene scene, Transform menu)
    {
        var backplate = AssetDatabase.LoadAssetAtPath<Material>(BackplateMaterialPath);
        if (!backplate)
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(BackplateMaterialPath));
            backplate = new Material(Shader.Find("Unlit/Color")) { color = new Color(0.12f, 0.16f, 0.24f) };
            AssetDatabase.CreateAsset(backplate, BackplateMaterialPath);
        }

        static bool Broken(Material m) => !m || !m.shader || m.shader.name == "Hidden/InternalErrorShader";
        int fixedCount = 0;
        foreach (var r in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshRenderer>(true)))
        {
            if (r.GetComponent<TMP_Text>()) continue;
            var materials = r.sharedMaterials;
            if (!materials.Any(Broken)) continue;
            if (r.transform.IsChildOf(menu))
            {
                r.sharedMaterials = materials.Select(m => Broken(m) ? backplate : m).ToArray();
                fixedCount++;
            }
            else Debug.LogWarning($"[Rebuild] Broken material outside the menu (fix in the URP step): {r.name}");
        }
        Debug.Log($"[Rebuild] Replaced broken menu materials on {fixedCount} renderers");
    }
}
