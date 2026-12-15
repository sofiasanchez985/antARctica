# antARctica: migration plan from HoloLens (MRTK2) to Android XR / XREAL Aura

Source: `sofiasanchez985/antARctica` @ `main`, Unity project in `antARctica/`.

## 1. Current state

| Area | Today |
|---|---|
| Unity | 2020.3.32f1, Built-in render pipeline, Gamma color space |
| XR stack | MRTK 2.7.3 (local `.tgz` packages), Windows Mixed Reality plugin 4.6.2, XR Management 4.0.1 |
| Target | UWP / HoloLens 2 (`WSATestCertificate.pfx`) |
| Your code | 5 scripts, 634 lines in `Assets/Scripts/` |
| Scene | `Assets/Scenes/antarctica.unity` (one main scene) |
| Data | `Assets/Resources/`: 281 MB (40 radar images = 164 MB, split CSV lines = 57 MB, `All_Lines_DICE_SurfElev.csv` = 57 MB, small pick files) |
| Other | MRTK example scenes and scripts in `Assets/Samples/`, JMO MatCap shaders |

### MRTK usage in the main scene (component counts)

| MRTK component | Count | What it does in antARctica |
|---|---|---|
| `PressableButtonHoloLens2` + `Interactable` + `PhysicalPressEventRouter` + `NearInteractionTouchable` + `ButtonConfigHelper` | 14 each | Menu buttons and toggles |
| `PinchSlider` (+ `SliderSounds`) | 5 | Horizontal/vertical scale, rotation, transparency, vertical exaggeration |
| `ObjectManipulator` + `NearInteractionGrabbable` + `ConstraintManager` + `RotationAxisConstraint` / `MinMaxScaleConstraint` | 5 / 9 / 6 | Grab, move, rotate and scale radar images and the map |
| `BoundsControl` | 1 (+ on radar image prefab) | Scale/rotate handles on the Antarctica model and radar images |
| `SolverHandler`, `HandBounds`, `HandConstraintPalmUp`, `Follow` | 1–2 | Hand menu that appears on palm-up, menu follows the user |
| `SpeechInputHandler` | 1 | Voice keywords "Menu" and "Select" |
| `MixedRealityLineRenderer` + `SimpleLineDataProvider` | 10 | Lines in the UI |
| `MixedRealityStandard` shader | 8 materials | Most materials |

### MRTK usage in your scripts

| Script | MRTK dependency |
|---|---|
| `MenuEvents.cs` | 5× `Interactable` (`IsToggled`), 5× `PinchSlider` (`SliderValue`, `SliderEventData`), `BoundsControl` |
| `RadarEvents.cs` | `IMixedRealityPointerHandler` (`OnPointerDown`, uses `eventData.Pointer.Result.Details.Point`), `BoundsControl` |
| `CSVReadPlot.cs`, `MarkObj.cs`, `UpdateLine.cs` | None. Port unchanged |

## 2. Target stack (per Unity's XREAL Aura guidance, Oct 2026)

- Unity 6.6 (move to 6.7 LTS when released), **Android XR build profile**
- Unity OpenXR: Android XR 1.5, OpenXR Plugin 1.18+
- XR Interaction Toolkit 3.7 (min 3.5.1) + XR Hands 1.10 (min 1.9)
- AR Foundation 6.2+ / OpenXR Spatial Entities (only if you want planes or anchors)
- Universal Render Pipeline (URP), Vulkan, Linear color space

Device constraints for XREAL Aura: hands-first input plus the compute puck trackpad; optical see-through display (black renders as transparent); smaller field of view; **no eye tracking**, no face tracking.

## 3. Component mapping

| MRTK2 | Android XR replacement |
|---|---|
| `MixedRealityToolkit`, input module, gaze provider | `XR Origin (XR Rig)` + XR Interaction Manager + XRI Starter Assets input actions (hands only) |
| `PressableButtonHoloLens2` / `Interactable` toggles | uGUI `Button` / `Toggle` on a world-space Canvas with `TrackedDeviceGraphicRaycaster` (poke + ray) |
| `PinchSlider` | uGUI `Slider` on the same Canvas (`onValueChanged(float)`) |
| `ObjectManipulator` + constraints | `XRGrabInteractable` + `XRGeneralGrabTransformer` (two-hand scale, axis constraints, min/max scale) |
| `BoundsControl` | Two-hand scale and rotate with `XRGeneralGrabTransformer` (decided: no handles) |
| `IMixedRealityPointerHandler.OnPointerDown` + hit point | `XRSimpleInteractable.selectEntered` + `XRRayInteractor.TryGetCurrent3DRaycastHit` for the hit point |
| Hand menu (`HandConstraintPalmUp`, `SolverHandler`) | XRI Starter Assets hand menu. Optional for v1 |
| `Follow` solver | Small "lazy follow" script, or the XRI `LazyFollow` component |
| `SpeechInputHandler` | Removed (decided: no voice commands) |
| `MixedRealityLineRenderer` | Unity `LineRenderer` |
| `MixedRealityStandard` shader | URP Lit / Unlit |
| JMO MatCap shaders (Built-in only) | Shader Graph matcap, or URP Unlit with a texture |
| Particle default materials | URP `Particles/Unlit` |

## 4. Code changes

1. **`MenuEvents.cs`**
   - `Interactable` → `UnityEngine.UI.Toggle` (`IsToggled` → `isOn`).
   - `PinchSlider` → `UnityEngine.UI.Slider` (`SliderValue` → `value`), handlers take `float` instead of `SliderEventData`.
   - `BoundingBoxToggle()` → enable or disable the `XRGrabInteractable` instead of `BoundsControl`.
   - `WriteButton()` writes to `Assets/dialog.txt`, which doesn't exist on Android. Use `Path.Combine(Application.persistentDataPath, "dialog.txt")`.
   - `TextMeshPro` (3D) stays, or move labels to `TextMeshProUGUI` on the Canvas.
2. **`RadarEvents.cs`**
   - Remove `IMixedRealityPointerHandler`. Subscribe to `XRSimpleInteractable.selectEntered` (or the grab interactable's `selectEntered`). Get the hit point from the interactor's ray hit or poke position.
   - `ToggleRadar()` enables/disables the interactable instead of `BoundsControl`.
   - `SychronizeMenu()` uses `Camera.main`. That works once the XR Origin camera is tagged `MainCamera`.
3. **`CSVReadPlot.cs`, `MarkObj.cs`, `UpdateLine.cs`**: no XR changes.

## 5. Steps

| # | Step | Where | Done when |
|---|---|---|---|
| 0 | Branch `android-xr`. Keep `main` as the HoloLens version | Git | Branch exists |
| 1 | Delete `Assets/Samples/Mixed Reality Toolkit Examples`, `Assets/MRTK`, `MixedRealityToolkit.Generated`, `Packages/MixedReality/*.tgz`, Windows MR and WSA packages, `WSATestCertificate.pfx` | Editor (2020.3) or git | Project contains only your code, scene, data and shaders |
| 2 | Open in Unity 6.6, let it upgrade the project. Fix compile errors with stubbed MRTK references | Editor | Project opens, compiles |
| 3 | Switch to the Android XR build profile. Install OpenXR Android XR, XRI, XR Hands. Convert to URP, Linear, Vulkan | Editor | Empty scene builds an APK |
| 4 | Port `MenuEvents.cs` and `RadarEvents.cs` (section 4) | Devin cloud PR | Compiles. Logic unchanged |
| 5 | Rebuild the scene: XR Origin, world-space Canvas menu (14 buttons, 5 sliders), grab interactables on the map and radar images, wire events | Editor + local agent | Every menu action works in Editor play mode with the XR Device Simulator |
| 6 | Convert materials (MRTK Standard, MatCap, particles) to URP | Editor | No pink materials |
| 7 | Data and size: confirm whether `All_Lines_DICE_SurfElev.csv` (57 MB) is still used, since the scene loads the split folder. Remove it if not. Set radar textures to ASTC with max size suited to the headset | Editor | APK size reduced, load time acceptable |
| 8 | Device test on XREAL Aura: hand input, readability on the see-through display (dark radar images and the transparency slider look fainter), field of view and menu placement | Device | Checklist below passes |

## 6. Device test checklist

- Pick a radar line → mark appears at the hit point, menu opens in front of you
- Measurement mode → distance shows in the menu
- Sliders: horizontal/vertical scale, rotation, transparency, vertical exaggeration
- Toggles: radar on/off, picks on/off, all radar, all picks, DEM toggles
- Grab, move, two-hand scale of the map and radar images, with scale limits respected
- Write button → `dialog.txt` appears in the app's persistent data folder
- Reset and Home buttons
- Works with hands only (near poke/grab and far ray-pinch)

## 7. Decisions

- **Input**: hands only. The puck is not used for input (it stays in a pocket as power).
- **Scale and rotate**: grab to move and rotate, two hands to scale and rotate, existing sliders kept. No bounds handles.
- **Voice commands**: dropped.

## 8. Risks

- **Unity licence**: Unity Personal is labelled for games and entertainment. antARctica is research visualisation, so check eligibility before relying on Personal.
- **Optical see-through**: dark images lose contrast. Consider a light backing plane behind radar images.
- **Hardware needed**: the Unity Editor (with a licence) and the XREAL Aura glasses. Devin cloud sessions can do the C# porting and review, but scene rebuilding and device testing are best done locally.

## 9. References

- Unity: [XREAL Aura games made with Unity](https://unity.com/blog/xreal-aura-games-made-with-unity)
- Unity Discussions: [Time to build for XREAL Aura with Android XR](https://discussions.unity.com/t/time-to-build-for-xreal-aura-with-android-xr/1740578)
- Starter project: [TakashiYoshinaga/AndroidXR-StarterKit](https://github.com/TakashiYoshinaga/AndroidXR-StarterKit)
