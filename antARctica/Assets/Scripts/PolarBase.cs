using UnityEngine;

// Switches the polar grid between a disc under the ice shelf and the full disc out to 75°S.
public class PolarBase : MonoBehaviour
{
    public GameObject shelf;
    public GameObject full;

    public void ShowFull(bool on)
    {
        if (full) full.SetActive(on);
        if (shelf) shelf.SetActive(!on);
    }
}
