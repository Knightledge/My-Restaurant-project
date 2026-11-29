using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// Diner order board made from up to five manually-created slots. Each slot
/// shows one table: table number at the top, remaining dishes listed below.
/// Slots are packed to the left, so when a table is fully served the following
/// tables shift left into the empty slot. Assign your DinerOrderSlotUI panels in
/// the Inspector; leave Manager empty to auto-find the DinerManager.
/// </summary>
public class DinerOrderHud : MonoBehaviour
{
    private const int MaxSlots = 5;
    private const string ServedColor = "#66FF66";

    [Tooltip("Up to five order slots, in left-to-right display order.")]
    [SerializeField] private DinerOrderSlotUI[] slots = new DinerOrderSlotUI[MaxSlots];

    [Tooltip("Optional TMP text that shows '+N more' when more than five tables have orders.")]
    [SerializeField] private TMP_Text overflowText;

    [Tooltip("Optional whole-panel GameObject. Hidden while no tables have pending orders.")]
    [SerializeField] private GameObject panelRoot;

    [Tooltip("DinerManager to read orders from. Leave empty to auto-find.")]
    [SerializeField] private DinerManager manager;

    private readonly List<DinerOrderSlotUI> activeSlots = new List<DinerOrderSlotUI>(MaxSlots);
    private readonly List<DinerTable> activeTables = new List<DinerTable>(MaxSlots);
    private readonly List<int> activeTableNumbers = new List<int>(MaxSlots);
    private readonly StringBuilder dishBuilder = new StringBuilder();

    private bool warnedMissingSlots;
    private string lastOverflow = null;
    private CanvasGroup visibilityGroup;

    private void Awake()
    {
        if (manager == null) manager = FindAnyObjectByType<DinerManager>();

        // If this component sits on the panel itself, use a CanvasGroup so the
        // refresh loop keeps running while the panel is visually hidden.
        if (panelRoot == gameObject)
        {
            visibilityGroup = panelRoot.GetComponent<CanvasGroup>();
            if (visibilityGroup == null) visibilityGroup = panelRoot.AddComponent<CanvasGroup>();
        }

        RebuildSlotList();
    }

    private void Update()
    {
        Refresh();
    }

    private void RebuildSlotList()
    {
        activeSlots.Clear();
        if (slots == null) return;

        int count = Mathf.Min(MaxSlots, slots.Length);
        for (int i = 0; i < count; i++)
        {
            if (slots[i] != null) activeSlots.Add(slots[i]);
        }
    }

    private void Refresh()
    {
        if (manager == null) manager = FindAnyObjectByType<DinerManager>();

        activeTables.Clear();
        activeTableNumbers.Clear();

        if (manager != null)
        {
            IReadOnlyList<DinerTable> tables = manager.Tables;
            if (tables != null)
            {
                for (int i = 0; i < tables.Count; i++)
                {
                    DinerTable table = tables[i];
                    if (table == null) continue;

                    // Use pending orders, not IsOccupied or Orders.Count. Served
                    // orders intentionally remain in Orders so they can show
                    // green while the table still has work to do, so a fully
                    // served table must be skipped here or its slot never clears.
                    if (table.PendingOrderCount <= 0) continue;

                    activeTables.Add(table);
                    activeTableNumbers.Add(i + 1);
                }
            }
        }

        bool hasOrders = activeTables.Count > 0;
        bool visible = hasOrders && !GameSession.Ended && !RecipeBookUI.IsOpen;
        SetPanelVisible(visible);

        if (activeSlots.Count == 0)
        {
            if (!warnedMissingSlots)
            {
                Debug.LogWarning("DinerOrderHud: no order slots assigned. Create slot panels with DinerOrderSlotUI and drag them into Slots.", this);
                warnedMissingSlots = true;
            }
            UpdateOverflow(0);
            return;
        }

        for (int i = 0; i < activeSlots.Count; i++)
        {
            if (i < activeTables.Count)
            {
                activeSlots[i].Setup(
                    "Table " + activeTableNumbers[i],
                    BuildDishes(activeTables[i].Orders),
                    visible && i < activeTables.Count);
            }
            else
            {
                activeSlots[i].Setup(string.Empty, string.Empty, false);
            }
        }

        UpdateOverflow(activeTables.Count - activeSlots.Count);
    }

    private void SetPanelVisible(bool visible)
    {
        if (panelRoot != null && panelRoot != gameObject)
        {
            if (panelRoot.activeSelf != visible) panelRoot.SetActive(visible);
            return;
        }

        if (panelRoot != null && visibilityGroup != null)
        {
            visibilityGroup.alpha = visible ? 1f : 0f;
            visibilityGroup.interactable = visible;
            visibilityGroup.blocksRaycasts = visible;
            return;
        }

        // Panel Root is empty in the current scene, so hide each slot's real
        // root here. Use the slot helper because the root may be a parent
        // GameObject rather than the component's own GameObject.
        for (int i = 0; i < activeSlots.Count; i++)
        {
            activeSlots[i].SetVisible(visible);
        }

        if (overflowText != null && overflowText.gameObject.activeSelf != visible)
        {
            overflowText.gameObject.SetActive(visible);
        }
    }

    private string BuildDishes(IReadOnlyList<DinerOrder> orders)
    {
        dishBuilder.Length = 0;
        if (orders == null) return string.Empty;

        for (int i = 0; i < orders.Count; i++)
        {
            DinerOrder order = orders[i];
            if (order == null) continue;
            if (dishBuilder.Length > 0) dishBuilder.Append('\n');

            string dishName = order.DishName ?? string.Empty;
            if (order.Served)
            {
                dishBuilder.Append("<color=").Append(ServedColor).Append('>')
                    .Append(dishName)
                    .Append("</color>");
            }
            else
            {
                dishBuilder.Append(dishName);
            }
        }
        return dishBuilder.ToString();
    }

    private void UpdateOverflow(int extra)
    {
        string overflow = extra > 0 ? "+" + extra + " more" : string.Empty;
        if (overflowText == null) return;
        if (string.Equals(overflow, lastOverflow, System.StringComparison.Ordinal)) return;

        lastOverflow = overflow;
        overflowText.text = overflow;
    }
}
