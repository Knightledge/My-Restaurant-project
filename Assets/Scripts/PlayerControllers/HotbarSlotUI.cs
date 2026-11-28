using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Visual for one hotbar slot. Put this on your own slot prefab and wire the
/// fields in the Inspector, or let PlayerInventory create a plain slot at
/// runtime and wire it through Wire().
/// </summary>
public class HotbarSlotUI : MonoBehaviour
{
    [SerializeField] private RawImage icon;
    [SerializeField] private Image background;
    [SerializeField] private Image highlight;
    [SerializeField] private TMP_Text indexLabel;

    [SerializeField] private Color normalColor = new Color(0.08f, 0.08f, 0.08f, 0.9f);
    [SerializeField] private Color selectedColor = new Color(0.22f, 0.22f, 0.22f, 0.95f);

    /// <summary>Used by the runtime fallback slot builder.</summary>
    public void Wire(RawImage iconImage, Image backgroundImage, Image highlightImage, TMP_Text indexText)
    {
        icon = iconImage;
        background = backgroundImage;
        highlight = highlightImage;
        indexLabel = indexText;
    }

    /// <summary>Updates this slot's appearance from the inventory.</summary>
    public void Setup(int index, Texture iconTexture, bool selected)
    {
        if (indexLabel != null) indexLabel.text = index.ToString();
        if (icon != null)
        {
            icon.texture = iconTexture;
            icon.enabled = iconTexture != null;
            icon.color = Color.white;
            icon.material = null; // force Unity's default UI material
            icon.raycastTarget = false;
        }
        if (highlight != null) highlight.gameObject.SetActive(selected);
        if (background != null) background.color = selected ? selectedColor : normalColor;
    }
}
