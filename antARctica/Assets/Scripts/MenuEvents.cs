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

    // The scale for calculating the text value
    public float scale = 1000;

    // Text objects
    public TextMeshPro Title;
    public TextMeshPro VerticalTMP;
    public TextMeshPro HorizontalTMP;
    public TextMeshPro RotationDegreeTMP;
    public TextMeshPro TransparencyTMP;
    public TextMeshPro MarkTMP;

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

            // Set scaled dimensions text
            VerticalTMP.text = string.Format(
                "Original:   {0} m \n" +
                "Current:    {1} m \n" +
                "Strain:     {2}",
                (originalScale.y * scale).ToString(),
                (radarImage.localScale.y * scale).ToString(),
                (Math.Abs(originalScale.y - radarImage.localScale.y) * scale).ToString());

            // going to need a database for this/some spreadsheet with the values
            HorizontalTMP.text = string.Format(
                "Original:   {0} m \n" +
                "Current:    {1} m \n" +
                "Strain:     {2}",
                (originalScale.x * scale).ToString(),
                (radarImage.localScale.x * scale).ToString(),
                (Math.Abs(originalScale.x - radarImage.localScale.x) * scale).ToString());

            // Set rotation text
            RotationDegreeTMP.text = string.Format("ROTATION:      {0}°", radarImage.localEulerAngles.y.ToString());

            // Set rotation text
            TransparencyTMP.text = string.Format("Transparency:      {0}%", transparencySlider.value * 100);

            // Update the selected point coordinates
            float maxX = radarImage.localScale.x * scale;
            float maxY = radarImage.localScale.y * scale;
            float radarX = (MarkObj.transform.localPosition.x + 0.5f) * maxX;
            float radarY = (MarkObj.transform.localPosition.y - yOrigin) * maxY;
            Vector2 measure;
            if (MeasureObj.activeSelf == false) measure = new Vector2(0, 0);
            else
                measure = new Vector2((MeasureObj.transform.localPosition.x - MarkObj.transform.localPosition.x) * maxX,
                (MeasureObj.transform.localPosition.y - MarkObj.transform.localPosition.y) * maxY);

            if (MarkObj.transform.parent.name != "Antarctica")
            {
                MarkTMP.text = string.Format(
                    "{0}: ({1}, {2})\n" +
                    "X: {3}, Y: {4}\n",
                    MarkObj.transform.parent.name, radarX.ToString(), radarY.ToString(), maxX.ToString(), maxY.ToString());
                if (GetMeasureMode())
                    MarkTMP.text += string.Format("Distance: {0}m", Vector2.Distance(measure, new Vector2(0, 0)));
            }
                
            else
                MarkTMP.text = "No selected points.";
        }
    }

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
        SubMenuRadar.gameObject.SetActive(true);
        SubMenuMain.gameObject.SetActive(false);
    }

    // The reset button for the radarImage transform.
    public void ResetButton()
    {
        if (MainMenu)
        {
            AllCSVPicksToggle.SetIsOnWithoutNotify(true);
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
        foreach (Transform child in CSVPicksContainer) child.localScale = newScale;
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