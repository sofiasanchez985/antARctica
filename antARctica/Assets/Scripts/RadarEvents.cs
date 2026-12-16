using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[RequireComponent(typeof(XRGrabInteractable))]
public class RadarEvents : MonoBehaviour
{
    // Pop up menu and the mark object.
    public GameObject Menu;
    public GameObject MarkObj;

    // Measurement tool
    public GameObject MeasureObj;
    public GameObject line;

    // The file root under the "Resources" folder.
    public string fileRoot = "Radar Images";
    public Texture defaultText;

    // The transparency value.
    private float alpha = 1.0f;
    public float Alpha => alpha;

    // Keep the scales within range.
    private float scaleX, scaleY, scaleZ;
    private float[] scaleRange = { 0.5f, 1.5f };

    // Return the original scale.
    public Vector3 GetScale() { return new Vector3(scaleX, scaleY, scaleZ); }

    // The original transform.
    private Vector3 position;
    private Vector3 rotation;

    // The line scale and assigned or not.
    private Vector3 LineScale;
    private int DotCount = 0;
    private Transform CSVLine = null;

    private XRGrabInteractable grabInteractable;

    void Awake()
    {
        grabInteractable = GetComponent<XRGrabInteractable>();
    }

    void OnEnable()
    {
        grabInteractable.selectEntered.AddListener(OnSelectEntered);
        grabInteractable.selectExited.AddListener(OnSelectExited);
    }

    void OnDisable()
    {
        grabInteractable.selectEntered.RemoveListener(OnSelectEntered);
        grabInteractable.selectExited.RemoveListener(OnSelectExited);
    }

    // Start is called before the first frame update
    void Start()
    {
        // Get and set the texture of the radar image object.
        // Need to fix the file path to relative path, or find another way to locate the pictures.
        Texture content = Resources.Load<Texture2D>(fileRoot + '/' + this.transform.name);
        if (content != null)
        {
            transform.GetChild(0).gameObject.GetComponent<Renderer>().material.SetTexture("_MainTex", content);
            transform.GetChild(1).gameObject.GetComponent<Renderer>().material.SetTexture("_MainTex", content);
        }
        else
        {
            transform.GetChild(0).gameObject.GetComponent<Renderer>().material.SetTexture("_MainTex", defaultText);
            transform.GetChild(1).gameObject.GetComponent<Renderer>().material.SetTexture("_MainTex", defaultText);
        }

        scaleX = this.transform.localScale.x;
        scaleY = this.transform.localScale.y;
        scaleZ = this.transform.localScale.z;
        // Local, so Reset still works after the whole map has been moved.
        position = this.transform.localPosition;
        rotation = this.transform.localEulerAngles;
    }

    // Update is called once per frame
    void Update() {}

    // Show the menu and mark and update the variables.
    private void OnSelectEntered(SelectEnterEventArgs args)
    {
        // Only the first hand places a mark; a second hand joining is a two-hand scale/rotate.
        if (grabInteractable.interactorsSelecting.Count > 1) return;

        Vector3 hitPoint = GetHitPoint(args.interactorObject);
        SychronizeMenu();

        // Measurement
        if (Menu.GetComponent<MenuEvents>().GetMeasureMode() && (MarkObj.transform.parent == this.transform))
        {
            MeasureObj.SetActive(true);
            MeasureObj.transform.rotation = this.transform.rotation;
            MeasureObj.transform.SetParent(this.transform);
            MeasureObj.transform.position = hitPoint;
            line.SetActive(true);
        }
        else
        {
            // Clean up!
            line.SetActive(false);
            MeasureObj.SetActive(false);

            // The mark.
            MarkObj.SetActive(true);
            MarkObj.transform.rotation = this.transform.rotation;
            MarkObj.transform.SetParent(this.transform);
            MarkObj.transform.position = hitPoint;
        }
    }

    // Once every hand lets go, sync the size sliders with any two-hand resize.
    private void OnSelectExited(SelectExitEventArgs args)
    {
        // Skip if the menu now shows another radar (e.g. one grabbed with the other hand).
        if (grabInteractable.interactorsSelecting.Count == 0
            && Menu.GetComponent<MenuEvents>().IsSelected(this.transform))
            ConstrainScale();
    }

    // Far selection uses the ray hit; near selection (poke or grab) uses the closest point on the collider.
    private Vector3 GetHitPoint(IXRSelectInteractor interactor)
    {
        if (interactor is XRRayInteractor ray && ray.TryGetCurrent3DRaycastHit(out RaycastHit hit))
            return hit.point;
        Vector3 handPosition = interactor.GetAttachTransform(grabInteractable).position;
        return GetComponent<BoxCollider>().ClosestPoint(handPosition);
    }

    // Change the transparancy of the radar images.
    public void SetAlpha(float newAlpha)
    {
        alpha = newAlpha;
        transform.GetChild(0).gameObject.GetComponent<Renderer>().material.color = new Color(1.0f, 1.0f, 1.0f, newAlpha);
        transform.GetChild(1).gameObject.GetComponent<Renderer>().material.color = new Color(1.0f, 1.0f, 1.0f, newAlpha);
    }

    // Assign the line to the radar image.
    public void SetLine(Transform line, int inputCount)
    {
        DotCount += inputCount;
        if (CSVLine)
        {
            // Merge the two lines.
            ParticleSystem originalLine = CSVLine.GetComponent<ParticleSystem>();
            var main = originalLine.main;
            ParticleSystem.Particle[] CSVPoints = new ParticleSystem.Particle[DotCount];
            originalLine.GetParticles(CSVPoints);

            ParticleSystem newLine = line.GetComponent<ParticleSystem>();
            ParticleSystem.Particle[] newPoints = new ParticleSystem.Particle[inputCount];
            newLine.GetParticles(newPoints);
            for (int i = 1; i <= inputCount; i++) CSVPoints[DotCount - i] = newPoints[inputCount - i];

            main.maxParticles = DotCount;
            originalLine.Emit(inputCount);
            originalLine.SetParticles(CSVPoints, DotCount + inputCount);
        }
        else
        {
            line.parent = this.transform;
            line.name = "Line";
            CSVLine = line;
            LineScale = line.localScale;
        }
    }

    // Reset the radar shape.
    public void ResetRadar()
    {
        this.transform.localPosition = position;
        this.transform.localRotation = Quaternion.Euler(rotation);
        this.transform.localScale = new Vector3(scaleX, scaleY, scaleZ);
        SetAlpha(1);
        ToggleRadar(true);
    }

    public void UndoAddPoint(bool UndoAll)
    {
        ParticleSystem originalLine = CSVLine.GetComponent<ParticleSystem>();
        var main = originalLine.main;
        if (main.maxParticles > DotCount)
        {
            main.maxParticles = UndoAll ? DotCount : main.maxParticles - 1;
            ParticleSystem.Particle[] CSVPoints = new ParticleSystem.Particle[main.maxParticles];
            originalLine.GetParticles(CSVPoints);
            originalLine.SetParticles(CSVPoints, main.maxParticles);
        }
    }

    public void ToggleRadar(bool toggle)
    {
        this.transform.GetComponent<BoxCollider>().enabled = toggle;
        grabInteractable.enabled = toggle;
        transform.GetChild(0).gameObject.SetActive(toggle);
        transform.GetChild(1).gameObject.SetActive(toggle);
        if (MarkObj.transform.parent == transform) MarkObj.gameObject.SetActive(toggle);
    }

    // Toggle the line.
    public bool LineShown => CSVLine && CSVLine.GetComponent<ParticleSystemRenderer>().enabled;

    public void ToggleLine(bool toggle)
    {
        if (!CSVLine) return;
        CSVLine.localScale = toggle ? LineScale : new Vector3(0, 0, 0);
        CSVLine.GetComponent<ParticleSystemRenderer>().enabled = toggle;
    }

    public void SychronizeMenu()
    {
        // The menu.
        Vector3 newPosition = Camera.main.transform.position + Camera.main.transform.forward * 0.6f;
        Menu.transform.GetComponent<MenuEvents>().ResetRadarSelected(this.transform, newPosition, alpha);
        Menu.transform.GetComponent<MenuEvents>().CloseButton(false);
        ConstrainScale();
    }

    // Keep the scales within range and sync the size sliders.
    private void ConstrainScale()
    {
        Vector3 scale = this.transform.localScale;
        scale.x = scale.x > scaleX * scaleRange[1] ? scaleX * scaleRange[1] : scale.x;
        scale.x = scale.x < scaleX * scaleRange[0] ? scaleX * scaleRange[0] : scale.x;
        scale.y = scale.y > scaleY * scaleRange[1] ? scaleY * scaleRange[1] : scale.y;
        scale.y = scale.y < scaleY * scaleRange[0] ? scaleY * scaleRange[0] : scale.y;
        scale.z = scaleZ;
        this.transform.localScale = scale;
        Menu.transform.GetComponent<MenuEvents>().ConstraintSlider(scale.x / scaleX - 0.5f, scale.y / scaleY - 0.5f);
    }
}