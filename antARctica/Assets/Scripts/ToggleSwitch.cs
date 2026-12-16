using UnityEngine;
using UnityEngine.UI;

// Pill-shaped switch visuals for a Toggle: slides the knob and recolours the track.
[RequireComponent(typeof(Toggle))]
public class ToggleSwitch : MonoBehaviour
{
    public RectTransform knob;
    public Image track;
    public Color onColor = new Color(0.31f, 0.76f, 0.97f);
    public Color offColor = new Color(0.27f, 0.32f, 0.40f);
    public float padding = 1.5f;

    Toggle toggle;
    bool? shown;

    void Awake() => toggle = GetComponent<Toggle>();

    // Polled because MenuEvents changes toggles with SetIsOnWithoutNotify.
    void LateUpdate()
    {
        if (shown != toggle.isOn) Apply(toggle.isOn);
    }

    public void Apply(bool on)
    {
        shown = on;
        if (track) track.color = on ? onColor : offColor;
        if (!knob) return;
        float side = on ? 1 : 0;
        knob.anchorMin = knob.anchorMax = knob.pivot = new Vector2(side, 0.5f);
        knob.anchoredPosition = new Vector2(on ? -padding : padding, 0);
    }
}
