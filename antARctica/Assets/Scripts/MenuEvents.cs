using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public class MenuEvents : MonoBehaviour
{
    // The current menu type, true stands for main menu.
    private bool MainMenu;
    public Transform SubMenuRadar;
    public Transform SubMenuMain;

    // Initially set to an empty object to avoid null reference.
    private Transform radarImage = null;
    public bool IsSelected(Transform radar) { return radarImage == radar; }
    public Transform RadarImagesContainer;
    public Transform CSVPicksContainer;
    public Transform Dems;
    public Transform Antarctica;

    // The data needed for smoothing the menu movement.
    private Vector3 targetPosition;
    private Vector3 targetScale = new Vector3(1.0f, 1.0f, 1.0f);
    private bool updatePosition = false;

    // The sliders.
    public Slider horizontalSlider;
    public Slider verticalSlider;
    public Slider rotationSlider;
    public Slider transparencySlider;
    public Slider verticalExaggerationSlider;

    // The initial scale, rotation and position of the radar image.
    private Vector3 originalScale;
    private float scaleX;
    private float scaleY;

    // Scene scale: one unit is 10 km horizontally (EPSG:3031 / 10 000) and 100 m vertically.
    const float MetersPerUnitHorizontal = 10000f;
    const float MetersPerUnitVertical = 100f;

    // Text objects
    public TMP_Text Title;
    public TMP_Text VerticalTMP;
    public TMP_Text HorizontalTMP;
    public TMP_Text RotationDegreeTMP;
    public TMP_Text TransparencyTMP;
    public TMP_Text MarkTMP;

    // Radar Menu Toggle Buttons
    public Toggle RadarToggle;
    public Toggle CSVPicksToggle;
    public Toggle AllRadarToggle;
    public Toggle AllCSVPicksToggle;
    public Toggle MeasurementToggle;
    public bool GetMeasureMode() { return MeasurementToggle.isOn; }

    // The information needed for updating the selected point coordinates.
    public GameObject MarkObj;
    public Color MarkColor;
    public GameObject MeasureObj;
    public GameObject MeasureLine;
    // Written to Application.persistentDataPath, the only writable app folder on Android.
    public string SelectionFileName = "dialog.txt";
    private float yOrigin = 1.75f / 5.5f;

    void Start()
    {
        // Deactivate the radar menu before any selection happens; deactivate the bounding box.
        HomeButton(true);
        BoundingBoxToggle();
        MeasureLine.SetActive(false);
    }

    // Update is called once per frame
    void Update()
    {
        // The starting animation for menu.
        if (Vector3.Distance(targetPosition, this.transform.position) > 2) updatePosition = true;
        else if (Vector3.Distance(targetPosition, this.transform.position) < 0.01f) updatePosition = false;
        if (updatePosition) this.transform.position = Vector3.Lerp(this.transform.position, targetPosition, 0.5f);
        this.transform.rotation = Quaternion.Lerp(this.transform.rotation, Camera.main.transform.rotation, 0.01f);
        this.transform.localScale = Vector3.Lerp(this.transform.localScale, targetScale, 0.5f);
        if (this.transform.localScale.x < 0.1f) this.gameObject.SetActive(false);

        if (!MainMenu)
        {
            // Update the rotation slider value accordingly.
            float rounded_angle = (float)(radarImage.rotation.eulerAngles.y / 360.0f);
            rounded_angle = rounded_angle >= 0 ? rounded_angle : rounded_angle + 1.0f;
            if (Mathf.Abs(rotationSlider.value - rounded_angle) > 0.01f)
                rotationSlider.value = rounded_angle;

            // Size readouts with the strain they imply.
            VerticalTMP.text = StrainText(originalScale.y * MetersPerUnitVertical, radarImage.localScale.y * MetersPerUnitVertical, "m", "0");
            HorizontalTMP.text = StrainText(originalScale.x * MetersPerUnitHorizontal / 1000, radarImage.localScale.x * MetersPerUnitHorizontal / 1000, "km", "0.0");
            RotationDegreeTMP.text = $"{radarImage.localEulerAngles.y:0}\u00b0";
            TransparencyTMP.text = $"{transparencySlider.value * 100:0}%";

            // The selected point: distance along the radargram and depth below the ice surface.
            if (MarkObj.transform.parent && MarkObj.transform.parent.name != "Antarctica")
            {
                Vector3 mark = MarkObj.transform.localPosition;
                float alongKm = (mark.x + 0.5f) * originalScale.x * MetersPerUnitHorizontal / 1000;
                float depth = (yOrigin - mark.y) * originalScale.y * MetersPerUnitVertical;
                MarkTMP.text = $"{MarkObj.transform.parent.name}\nAlong track   {alongKm:0.0} km\nDepth below surface   {depth:0} m";
                if (GetMeasureMode() && MeasureObj.activeSelf)
                {
                    Vector3 delta = MeasureObj.transform.localPosition - mark;
                    var meters = new Vector2(delta.x * originalScale.x * MetersPerUnitHorizontal, delta.y * originalScale.y * MetersPerUnitVertical);
                    MarkTMP.text += $"\nDistance   {meters.magnitude:0} m   (depth change {-meters.y:0} m)";
                }
            }
            else
                MarkTMP.text = "Pinch a radargram to drop a point.";
        }
    }

    static string StrainText(float original, float current, string unit, string format) =>
        $"{original.ToString(format)} \u2192 {current.ToString(format)} {unit}   {(current - original) / original * 100:+0;-0;0}%";

    // Reset the original radar image transform and re-assign the new radar image.
    public void ResetRadarSelected(Transform newRadar, Vector3 newPosition, float newAlpha)
    {
        targetPosition = newPosition;

        if (radarImage != newRadar)
        {
            // Switch to new radar and reset the values.
            radarImage = newRadar;
            originalScale = radarImage.GetComponent<RadarEvents>().GetScale();

            // Set the title of the menu to the current radar.
            Title.text = radarImage.name;
        }

        MainMenu = false;
        RadarToggle.SetIsOnWithoutNotify(true);
        CSVPicksToggle.SetIsOnWithoutNotify(radarImage.GetComponent<RadarEvents>().LineShown);
        SubMenuRadar.gameObject.SetActive(true);
        SubMenuMain.gameObject.SetActive(false);
    }

    // The reset button for the radarImage transform.
    public void ResetButton()
    {
        if (MainMenu)
        {
            AllRadarToggle.SetIsOnWithoutNotify(true);
            foreach (Transform child in RadarImagesContainer) child.GetComponent<RadarEvents>().ResetRadar();
            MainCSVToggling();
        }
        else
        {
            RadarToggle.SetIsOnWithoutNotify(true);
            CSVPicksToggle.SetIsOnWithoutNotify(true);
            radarImage.GetComponent<RadarEvents>().ResetRadar();
            radarImage.GetComponent<RadarEvents>().ToggleLine(true);
        }
    }

    // The write button for writting the coordinates into a file.
    // Reference https://forum.unity.com/threads/how-to-write-a-file.8864/
    // Be aware of the file path issue! And try to keep a history...
    public void WriteButton()
    {
        // Only save a point dropped on the selected radargram.
        if (MarkObj.transform.parent != radarImage) return;
        RadarToggle.SetIsOnWithoutNotify(true);
        RadarToggling();
        CSVPicksToggle.SetIsOnWithoutNotify(true);
        CSVToggling();

        string selectionPath = Path.Combine(Application.persistentDataPath, SelectionFileName);
        if (File.Exists(selectionPath))
        {
            List<string> tempList = new List<string> { MarkTMP.text };
            File.AppendAllLines(selectionPath, tempList);
        }
        else
        {
            var sr = File.CreateText(selectionPath);
            sr.WriteLine(MarkTMP.text);
            sr.Close();
        }

        ParticleSystem CSVLine = radarImage.Find("Line").GetComponent<ParticleSystem>();
        var main = CSVLine.main;
        int CSVLength = main.maxParticles + 1;
        ParticleSystem.Particle[] CSVPoints = new ParticleSystem.Particle[CSVLength];
        CSVLine.GetParticles(CSVPoints);

        // Transform the position into particle coordinates.
        Vector3 newPos = MarkObj.transform.TransformPoint(Vector3.zero) - CSVLine.transform.TransformPoint(Vector3.zero);
        newPos.x /= CSVLine.transform.lossyScale.x;
        newPos.y /= CSVLine.transform.lossyScale.y;
        newPos.z /= CSVLine.transform.lossyScale.z;

        // Set the particle format.
        CSVPoints[CSVLength - 1] = CSVPoints[0];
        CSVPoints[CSVLength - 1].position = newPos;
        CSVPoints[CSVLength - 1].startColor = MarkColor;

        // Emit and set the new particle.
        main.maxParticles += 1;
        CSVLine.Emit(1);
        CSVLine.SetParticles(CSVPoints, CSVLength);
    }

    // The close button, make the menu disappear and deactivated.
    public void CloseButton(bool shutDown)
    {
        if (shutDown) targetScale = new Vector3(0.0f, 0.0f, 0.0f);
        else
        {
            targetScale = new Vector3(1.0f, 1.0f, 1.0f);
            if (this.transform.localScale.x < 0.1f) this.transform.localScale = new Vector3(0.1f, 0.1f, 0.1f);
            this.gameObject.SetActive(true);
        }
    }

    // Switch between different sub menus.
    public void HomeButton(bool home)
    {
        MainMenu = home;
        var browser = GetComponent<RadargramBrowser>();
        if (home && browser) browser.RestoreFaded();
        Title.text = home? "AntARctica" : radarImage.name;
        SubMenuRadar.gameObject.SetActive(!home);
        SubMenuMain.gameObject.SetActive(home);
    }

    // The four slider update interface.
    public void OnVerticalSliderUpdated(float value)
    {
        scaleY = 0.5f + value;
        if (radarImage) radarImage.localScale = new Vector3(originalScale.x * scaleX, originalScale.y * scaleY, originalScale.z);
    }

    public void OnHorizontalSliderUpdated(float value)
    {
        scaleX = 0.5f + value;
        if (radarImage) radarImage.localScale = new Vector3(originalScale.x * scaleX, originalScale.y * scaleY, originalScale.z);
    }

    public void OnRotateSliderUpdated(float value)
    {
        float rotate = 360.0f * value;
        if (radarImage) radarImage.localRotation = Quaternion.Euler(0, rotate, 0);
    }

    public void OnTransparencySliderUpdated(float value)
    {
        if (radarImage) radarImage.GetComponent<RadarEvents>().SetAlpha(1 - value);
    }

    // Main Menu Vertical Exaggeration Slider
    public void OnVerticalExaggerationSliderUpdated(float value)
    {
        foreach (Transform child in Dems) child.localScale = new Vector3(1, 0.5f + value, 1);
    }

    // Main Menu Toggling CSV and radar images.
    public void MainCSVToggling()
    {
        Vector3 newScale = AllCSVPicksToggle.isOn ? new Vector3(1, 1, 1) : new Vector3(0, 0, 0);
        foreach (Transform child in CSVPicksContainer)
        {
            child.localScale = newScale;
            if (child.TryGetComponent(out ParticleSystemRenderer picks)) picks.enabled = AllCSVPicksToggle.isOn;
        }
        foreach (Transform child in RadarImagesContainer)
            child.GetComponent<RadarEvents>().ToggleLine(AllCSVPicksToggle.isOn);
    }

    public void MainRadarToggling()
    {
        foreach (Transform child in RadarImagesContainer)
            child.GetComponent<RadarEvents>().ToggleRadar(AllRadarToggle.isOn);
    }

    // Single radar toggling.
    public void CSVToggling() { radarImage.GetComponent<RadarEvents>().ToggleLine(CSVPicksToggle.isOn); }
    public void RadarToggling() { radarImage.GetComponent<RadarEvents>().ToggleRadar(RadarToggle.isOn); }

    // Find the dem according to name.
    public void DemToggle(string name)
    {
        GameObject targetDem = Dems.Find(name).gameObject;
        targetDem.SetActive(!targetDem.activeSelf);
    }

    // Switch between two states of the bounding box.
    public void BoundingBoxToggle()
    {
        bool originalState = Antarctica.GetComponent<BoxCollider>().enabled;
        Antarctica.GetComponent<BoxCollider>().enabled = !originalState;
        Antarctica.GetComponent<XRGrabInteractable>().enabled = !originalState;
    }

    // Synchronize the sliders
    public void ConstraintSlider(float x, float y)
    {
        // Slider.value doesn't fire onValueChanged when unchanged, so set the multipliers directly.
        scaleX = 0.5f + x;
        scaleY = 0.5f + y;
        horizontalSlider.value = x;
        verticalSlider.value = y;
    }
}