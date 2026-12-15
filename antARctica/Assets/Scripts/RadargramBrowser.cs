using System.Collections;
using UnityEngine;

// The home menu's radargram list: flies the map so the chosen radargram sits in front of the user,
// then selects it, like Pol-XR's teleport to faraway radargrams.
public class RadargramBrowser : MonoBehaviour
{
    public Transform antarctica;
    public float viewDistance = 0.8f;
    public float flyDuration = 0.8f;

    Coroutine flight;

    public void FlyTo(Transform radar)
    {
        if (!radar || !antarctica) return;
        var events = radar.GetComponent<RadarEvents>();
        events.ToggleRadar(true);

        Transform head = Camera.main.transform;
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        forward = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;
        Vector3 target = head.position + forward * viewDistance;
        Vector3 destination = antarctica.position + (target - radar.position);

        if (flight != null) StopCoroutine(flight);
        flight = StartCoroutine(Fly(destination, events));
    }

    IEnumerator Fly(Vector3 destination, RadarEvents events)
    {
        Vector3 start = antarctica.position;
        for (float t = 0; t < 1; t += Time.deltaTime / flyDuration)
        {
            antarctica.position = Vector3.Lerp(start, destination, Mathf.SmoothStep(0, 1, t));
            yield return null;
        }
        antarctica.position = destination;
        // A point on another radargram must not be read or saved against this one.
        if (events.MarkObj.transform.parent != events.transform)
        {
            events.MarkObj.transform.SetParent(antarctica, true);
            events.MarkObj.SetActive(false);
            events.MeasureObj.SetActive(false);
            events.line.SetActive(false);
        }
        events.SychronizeMenu();
        flight = null;
    }
}
