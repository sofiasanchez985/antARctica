using UnityEngine;

// A see-through horizontal plane at a chosen depth below the ice surface. Tracing a reflector
// across many radargrams, such as the Beardmore Basal Body at ~316 m, is easier against it.
public class DepthPlane : MonoBehaviour
{
    // Radargram vertical scale in the Antarctica frame; the ice surface is at y = 0.
    public float metersPerUnit = 100f;
    public float maxDepth = 600f;

    public void SetDepth01(float value) => SetDepth(value * maxDepth);

    public void SetDepth(float meters)
    {
        var position = transform.localPosition;
        position.y = -meters / metersPerUnit;
        transform.localPosition = position;
    }

    public void SetVisible(bool visible) => gameObject.SetActive(visible);
}
