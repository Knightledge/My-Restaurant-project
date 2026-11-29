using TMPro;
using UnityEngine;

/// <summary>
/// Visual for one slot on the diner order board. Put this on each slot panel you
/// create, then drag its table-number text and dish-list text into the fields.
/// DinerOrderHud calls Setup() to fill and show/hide the slot.
/// </summary>
public class DinerOrderSlotUI : MonoBehaviour
{
    [Tooltip("TextMeshProUGUI at the top center of the slot, e.g. 'Table 1'.")]
    [SerializeField] private TMP_Text tableLabel;

    [Tooltip("TextMeshProUGUI below the table number, left-aligned, one dish per line.")]
    [SerializeField] private TMP_Text dishesLabel;

    [Tooltip("Optional panel GameObject to show/hide. Leave empty to use this slot's own GameObject.")]
    [SerializeField] private GameObject root;

    private string lastTable = null;
    private string lastDishes = null;

    /// <summary>Shows or hides this slot's actual panel GameObject.</summary>
    public void SetVisible(bool visible)
    {
        GameObject target = root != null ? root : gameObject;
        if (target != null && target.activeSelf != visible)
        {
            target.SetActive(visible);
        }
    }

    /// <summary>Sets the slot's text and visibility.</summary>
    public void Setup(string tableText, string dishesText, bool visible)
    {
        SetVisible(visible);

        SetText(tableLabel, tableText ?? string.Empty, ref lastTable);
        SetText(dishesLabel, dishesText ?? string.Empty, ref lastDishes);
    }

    private static void SetText(TMP_Text label, string value, ref string cached)
    {
        if (label == null) return;
        label.richText = true; // allows green <color> tags for served dishes
        if (string.Equals(cached, value, System.StringComparison.Ordinal)) return;
        cached = value;
        label.text = value;
    }
}
