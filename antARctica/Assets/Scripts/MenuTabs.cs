using UnityEngine;
using UnityEngine.UI;

// Switches between the home menu's pages and highlights the active tab.
public class MenuTabs : MonoBehaviour
{
    public GameObject[] pages;
    public Button[] tabs;
    public Color activeColor = new Color(0.16f, 0.42f, 0.58f);
    public Color inactiveColor = new Color(0.12f, 0.16f, 0.23f);

    int current;

    void OnEnable() => Show(current);

    public void Show(int index)
    {
        current = index;
        for (int i = 0; i < pages.Length; i++)
        {
            if (pages[i]) pages[i].SetActive(i == index);
            if (i >= tabs.Length || !tabs[i]) continue;
            var colors = tabs[i].colors;
            colors.normalColor = colors.selectedColor = i == index ? activeColor : inactiveColor;
            tabs[i].colors = colors;
        }
    }
}
