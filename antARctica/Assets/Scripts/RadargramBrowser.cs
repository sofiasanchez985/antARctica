using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// The home menu's radargram list: flies the map so the chosen radargram sits in front of the user,
// then selects it, like Pol-XR's teleport to faraway radargrams.
public class RadargramBrowser : MonoBehaviour
{
    public Transform antarctica;
    public float viewDistance = 0.8f;
    public float flyDuration = 0.8f;
    public float fadedAlpha = 0.15f;

    Coroutine flight;
    readonly List<(RadarEvents radar, float alpha, float fade)> faded = new List<(RadarEvents, float, float)>();

    public void FlyTo(Transform radar)
    {
        if (!radar || !antarctica) return;
        var events = radar.GetComponent<RadarEvents>();
        RestoreFaded();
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
        FadeBlockers(events);
        events.SychronizeMenu();
        flight = null;
    }

    public void RestoreFaded()
    {
        // Leave any radargram whose transparency the user has changed since it was faded.
        foreach (var (radar, alpha, fade) in faded)
            if (radar && Mathf.Approximately(radar.Alpha, fade)) radar.SetAlpha(alpha);
        faded.Clear();
    }

    // Radargrams are parallel and close together, so fade the ones between the eye and the destination.
    void FadeBlockers(RadarEvents destination)
    {
        Vector3 eye = Camera.main.transform.position;
        Transform target = destination.transform.GetChild(0);
        foreach (var other in antarctica.GetComponentsInChildren<RadarEvents>())
        {
            Transform quad = other.transform.GetChild(0);
            if (other == destination || !quad.gameObject.activeInHierarchy) continue;
            bool blocks = false;
            for (int i = 0; i <= 4 && !blocks; i++)
                for (int j = -1; j <= 1 && !blocks; j++)
                    blocks = Blocks(quad, eye, target.TransformPoint(new Vector3(i / 4f - 0.5f, j * 0.3f, 0)));
            if (!blocks) continue;
            float fade = Mathf.Min(other.Alpha, fadedAlpha);
            faded.Add((other, other.Alpha, fade));
            other.SetAlpha(fade);
        }
    }

    // Whether a Unity quad (a unit square in its local XY plane) lies on the segment from one point to another.
    static bool Blocks(Transform quad, Vector3 from, Vector3 to)
    {
        var ray = new Ray(from, to - from);
        if (!new Plane(quad.forward, quad.position).Raycast(ray, out float distance)) return false;
        if (distance >= Vector3.Distance(from, to)) return false;
        Vector3 local = quad.InverseTransformPoint(ray.GetPoint(distance));
        return Mathf.Abs(local.x) <= 0.5f && Mathf.Abs(local.y) <= 0.5f;
    }
}
