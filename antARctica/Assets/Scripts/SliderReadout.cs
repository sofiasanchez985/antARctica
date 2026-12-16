using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Shows a slider's value as text, mapped through offset + scale * value.
public class SliderReadout : MonoBehaviour
{
    public Slider slider;
    public TMP_Text text;
    public string format = "{0:0.0}";
    public float offset;
    public float scale = 1;

    void OnEnable()
    {
        slider.onValueChanged.AddListener(Show);
        Show(slider.value);
    }

    void OnDisable() => slider.onValueChanged.RemoveListener(Show);

    public void Show(float value)
    {
        if (text) text.text = string.Format(format, offset + scale * value);
    }
}
