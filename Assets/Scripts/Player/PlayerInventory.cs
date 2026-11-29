using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Minecraft-style hotbar inventory for the player. One slot per Capacity and
/// always exactly one slot selected (never deselected). Picked-up items are
/// hidden away and shown as 3D-rendered icons in the slots; the selected slot's
/// real item appears on the dog's head/hands. Number keys 1-9 and the mouse
/// wheel move the selection; the drop key drops the selected item.
///
/// Attach to the player (same GameObject as MovementController and
/// PlayerInteractor). PlayerInteractor fills this automatically when the player
/// interacts with carryable items.
/// </summary>
public class PlayerInventory : MonoBehaviour
{
    [Tooltip("Number of hotbar slots (one item per slot).")]
    [SerializeField] private int capacity = 3;

    [Tooltip("Optional UI prefab for a slot (needs a HotbarSlotUI component). Leave empty for plain built-in slots.")]
    [SerializeField] private GameObject slotPrefab;

    [Tooltip("Where the selected item's 3D model appears. Leave empty to auto-create a point above the player (mouth/head).")]
    [SerializeField] private Transform carryRoot;

    [Tooltip("Auto-created carry point only: height above the player's origin.")]
    [SerializeField] private float carryHeight = 1.4f;

    [Tooltip("Transform the selected item drops from when pressing the drop key. Assign an empty at the dog's mouth/hands/head. Leave empty to use the carry point.")]
    [SerializeField] private Transform dropPoint;

    [Tooltip("Key that drops the selected item.")]
    [SerializeField] private Key dropKey = Key.Q;

    private static readonly Key[] DigitKeys =
    {
        Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5,
        Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9
    };

    private Transform[] slots;
    private Texture[] icons;
    private Quaternion[] itemRotations;
    private HotbarSlotUI[] slotUIs;
    private int selectedIndex;
    private GameObject builtRoot;

    public int Capacity { get { return capacity; } }
    public int SelectedIndex { get { return selectedIndex; } }

    /// <summary>Item in the currently selected slot, or null if that slot is empty.</summary>
    public Transform SelectedItem
    {
        get
        {
            if (slots == null || selectedIndex < 0 || selectedIndex >= slots.Length) return null;
            return slots[selectedIndex];
        }
    }

    public int Count
    {
        get
        {
            int count = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null) count++;
            }
            return count;
        }
    }

    public bool IsFull { get { return Count >= capacity; } }

    /// <summary>Carried items, slot 0 first. Nulls (empty slots) are skipped.</summary>
    public IReadOnlyList<Transform> Items
    {
        get
        {
            List<Transform> result = new List<Transform>();
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null) result.Add(slots[i]);
            }
            return result;
        }
    }

    private void Awake()
    {
        capacity = Mathf.Max(1, capacity);
        slots = new Transform[capacity];
        icons = new Texture[capacity];
        itemRotations = new Quaternion[capacity];
        slotUIs = new HotbarSlotUI[capacity];
        for (int i = 0; i < capacity; i++) itemRotations[i] = Quaternion.identity;

        if (carryRoot == null)
        {
            GameObject root = new GameObject("CarryRoot");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = new Vector3(0f, carryHeight, 0f);
            carryRoot = root.transform;
        }

        BuildHotbar();
        SelectSlot(0); // Minecraft rule: never without a selected slot
    }

    private void Update()
    {
        RefreshHotbarVisibility();
        if (GameSession.Ended || RecipeBookUI.IsOpen) return;

        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            int digitCount = Mathf.Min(capacity, DigitKeys.Length);
            for (int i = 0; i < digitCount; i++)
            {
                if (kb[DigitKeys[i]].wasPressedThisFrame) SelectSlot(i);
            }

            if (kb[dropKey].wasPressedThisFrame && !IsDropBlocked()) DropSelected();
        }

        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll > 0.01f) SelectSlot(selectedIndex - 1);
            else if (scroll < -0.01f) SelectSlot(selectedIndex + 1);
        }
    }

    /// <summary>Hides the hotbar while the recipe panel or results screen is up.</summary>
    private void RefreshHotbarVisibility()
    {
        if (builtRoot == null) return;

        bool shouldHide = GameSession.Ended || RecipeBookUI.IsOpen;
        if (builtRoot.activeSelf == shouldHide) builtRoot.SetActive(!shouldHide);
    }

    /// <summary>
    /// True when an active IDropBlocker (e.g. the chopping board) covers the
    /// player's position. Called only on a drop press, so the scan is cheap.
    /// </summary>
    public bool IsDropBlocked()
    {
        MonoBehaviour[] behaviours = FindObjectsByType<MonoBehaviour>();
        for (int i = 0; i < behaviours.Length; i++)
        {
            IDropBlocker blocker = behaviours[i] as IDropBlocker;
            if (blocker != null && blocker.BlocksDrop(transform.position)) return true;
        }
        return false;
    }

    /// <summary>Puts an item in the selected slot (or the first empty one),
    /// renders its hotbar icon, and selects that slot so it appears on the dog.</summary>
    public bool TryAdd(Transform item)
    {
        if (item == null) return false;

        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] == item) return false; // already carried
        }

        int target = -1;
        if (slots[selectedIndex] == null)
        {
            target = selectedIndex;
        }
        else
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] == null) { target = i; break; }
            }
        }
        if (target < 0) return false;

        // Render while the item is still active in the world.
        Texture icon = ItemIconCache.GetIcon(item);
        if (icon == null)
        {
            Debug.LogWarning("PlayerInventory: could not render a hotbar icon for " + item.name + ".", this);
        }

        // Keep the real item under the dog, hidden; only the selected one shows.
        // Disable its world collider while carried so it cannot push the player
        // around (or through the floor) before it is dropped again.
        SetItemCollidersEnabled(item, false);

        // Remember its authored rotation so dishes such as the pizza stay flat
        // when carried, dropped, reloaded onto a tray, or rendered as an icon.
        Quaternion authoredRotation = item.localRotation;
        item.SetParent(carryRoot, false);
        item.localPosition = Vector3.zero;
        item.localRotation = authoredRotation;
        item.gameObject.SetActive(false);

        slots[target] = item;
        icons[target] = icon;
        itemRotations[target] = authoredRotation;
        SelectSlot(target);
        return true;
    }

    /// <summary>Moves the selection to another slot (wraps around). There is no
    /// "no selection" state; an empty slot simply shows no item on the dog.</summary>
    public void SelectSlot(int index)
    {
        int count = slots.Length;
        selectedIndex = ((index % count) + count) % count;

        for (int i = 0; i < count; i++)
        {
            bool show = (i == selectedIndex && slots[i] != null);
            if (slots[i] != null)
            {
                slots[i].gameObject.SetActive(show);
                if (show)
                {
                    slots[i].localPosition = Vector3.zero;
                    slots[i].localRotation = itemRotations[i];
                }
            }
            RefreshSlot(i);
        }
    }

    /// <summary>Drops the selected item from the assigned Drop Point (or the
    /// carry point). It falls until it lands on a surface below. The slot stays
    /// selected (now empty), so the dog shows nothing.</summary>
    public Transform DropSelected()
    {
        int index = selectedIndex;
        Transform item = slots[index];
        if (item == null) return null;

        Quaternion rotation = itemRotations[index];
        slots[index] = null;
        icons[index] = null;
        itemRotations[index] = Quaternion.identity;

        item.gameObject.SetActive(true);
        item.SetParent(null);

        Transform origin = dropPoint != null ? dropPoint : carryRoot;
        Vector3 startPosition = origin != null ? origin.position : transform.position + Vector3.up * carryHeight;

        DroppedItem dropped = item.GetComponent<DroppedItem>();
        if (dropped == null) dropped = item.gameObject.AddComponent<DroppedItem>();
        dropped.BeginDrop(transform, startPosition, rotation);

        RefreshSlot(index);
        return item;
    }

    /// <summary>
    /// Replaces the selected slot's item with a new one, keeping the same slot
    /// selected. Used by stations that transform an item, e.g. chopping.
    /// The new item must be active when passed in so its icon can be rendered.
    /// </summary>
    public bool ReplaceSelected(Transform newItem)
    {
        if (newItem == null || slots == null) return false;

        int index = selectedIndex;
        Transform oldItem = slots[index];
        if (ReferenceEquals(oldItem, newItem)) return false;

        // If the new item somehow lives in another slot, clear that slot first.
        for (int i = 0; i < slots.Length; i++)
        {
            if (ReferenceEquals(slots[i], newItem))
            {
                slots[i] = null;
                icons[i] = null;
                itemRotations[i] = Quaternion.identity;
                RefreshSlot(i);
            }
        }

        Texture icon = ItemIconCache.GetIcon(newItem);
        SetItemCollidersEnabled(newItem, false);
        Quaternion authoredRotation = newItem.localRotation;

        // Hide the old item immediately so it cannot overlap the replacement
        // for a frame while Destroy is deferred to the end of the frame.
        if (oldItem != null)
        {
            oldItem.gameObject.SetActive(false);
            Destroy(oldItem.gameObject);
        }

        newItem.SetParent(carryRoot, false);
        newItem.localPosition = Vector3.zero;
        newItem.localRotation = authoredRotation;
        newItem.gameObject.SetActive(false);

        slots[index] = newItem;
        icons[index] = icon;
        itemRotations[index] = authoredRotation;
        SelectSlot(index); // re-show the selected item and refresh the slot UI
        return true;
    }

    /// <summary>Removes and returns the item in the currently selected slot.</summary>
    public Transform RemoveSelected()
    {
        return Remove(SelectedItem);
    }

    /// <summary>Destroys the item in the selected slot, e.g. when returning it
    /// to an infinite dispenser. Avoids briefly showing the item in the world.</summary>
    public bool DestroySelected()
    {
        Transform item = SelectedItem;
        if (item == null) return false;

        int index = selectedIndex;
        slots[index] = null;
        icons[index] = null;
        itemRotations[index] = Quaternion.identity;
        Destroy(item.gameObject);
        RefreshSlot(index);
        return true;
    }

    /// <summary>Takes a specific item out of the inventory (e.g. an order
    /// system consuming ingredients). Returns it at its current world position.</summary>
    public Transform Remove(Transform item)
    {
        if (item == null) return null;

        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != item) continue;

            slots[i] = null;
            icons[i] = null;
            itemRotations[i] = Quaternion.identity;
            SetItemCollidersEnabled(item, true);
            item.gameObject.SetActive(true);
            item.SetParent(null);
            RefreshSlot(i);
            return item;
        }
        return null;
    }

    private void RefreshSlot(int index)
    {
        if (slotUIs[index] != null)
        {
            slotUIs[index].Setup(index + 1, icons[index], index == selectedIndex);
        }
    }

    private void BuildHotbar()
    {
        // Self-building overlay canvas, like the prompt bar.
        builtRoot = new GameObject("Hotbar");
        Canvas canvas = builtRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;

        CanvasScaler scaler = builtRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        GameObject container = new GameObject("Slots");
        container.transform.SetParent(builtRoot.transform, false);
        RectTransform containerRect = container.AddComponent<RectTransform>();
        containerRect.anchorMin = new Vector2(0.5f, 0f);
        containerRect.anchorMax = new Vector2(0.5f, 0f);
        containerRect.pivot = new Vector2(0.5f, 0f);
        containerRect.anchoredPosition = new Vector2(0f, 48f);
        containerRect.sizeDelta = new Vector2(capacity * 72f, 72f);

        HorizontalLayoutGroup layout = container.AddComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.spacing = 8f;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        bool usePrefab = slotPrefab != null;
        for (int i = 0; i < capacity; i++)
        {
            HotbarSlotUI ui = null;
            if (usePrefab)
            {
                GameObject slot = Instantiate(slotPrefab, container.transform);
                ui = slot.GetComponent<HotbarSlotUI>();
                if (ui == null)
                {
                    Debug.LogError("PlayerInventory: the slot prefab has no HotbarSlotUI component - using plain slots instead.", this);
                    Destroy(slot);
                    usePrefab = false; // fall back for this and remaining slots
                }
            }

            if (ui == null)
            {
                BuildFallbackSlot(container.transform, out ui);
            }

            slotUIs[i] = ui;
            RefreshSlot(i);
        }
    }

    private static void BuildFallbackSlot(Transform parent, out HotbarSlotUI ui)
    {
        GameObject slot = new GameObject("Slot");
        slot.transform.SetParent(parent, false);
        RectTransform rect = slot.AddComponent<RectTransform>();
        rect.sizeDelta = new Vector2(64f, 64f);

        Image background = slot.AddComponent<Image>();
        background.raycastTarget = false;

        GameObject highlightObject = new GameObject("SelectedHighlight");
        highlightObject.transform.SetParent(slot.transform, false);
        RectTransform highlightRect = highlightObject.AddComponent<RectTransform>();
        highlightRect.anchorMin = Vector2.zero;
        highlightRect.anchorMax = Vector2.one;
        highlightRect.offsetMin = Vector2.zero;
        highlightRect.offsetMax = Vector2.zero;
        Image highlight = highlightObject.AddComponent<Image>();
        highlight.color = new Color(1f, 0.85f, 0.3f, 0.22f);
        highlight.raycastTarget = false;

        GameObject iconObject = new GameObject("Icon");
        iconObject.transform.SetParent(slot.transform, false);
        RectTransform iconRect = iconObject.AddComponent<RectTransform>();
        iconRect.anchorMin = Vector2.zero;
        iconRect.anchorMax = Vector2.one;
        iconRect.offsetMin = new Vector2(6f, 6f);
        iconRect.offsetMax = new Vector2(-6f, -6f);
        RawImage icon = iconObject.AddComponent<RawImage>();
        icon.raycastTarget = false;

        GameObject indexObject = new GameObject("Index");
        indexObject.transform.SetParent(slot.transform, false);
        RectTransform indexRect = indexObject.AddComponent<RectTransform>();
        indexRect.anchorMin = new Vector2(0f, 1f);
        indexRect.anchorMax = new Vector2(0f, 1f);
        indexRect.pivot = new Vector2(0f, 1f);
        indexRect.anchoredPosition = new Vector2(4f, -2f);
        indexRect.sizeDelta = new Vector2(24f, 24f);

        TextMeshProUGUI indexText = indexObject.AddComponent<TextMeshProUGUI>();
        TMP_FontAsset font = TMP_Settings.defaultFontAsset;
        if (font == null) font = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        if (font != null) indexText.font = font;
        else Debug.LogWarning("PlayerInventory: no TextMeshPro font asset found - import TMP Essential Resources (Window > TextMeshPro > Import TMP Essential Resources).");
        indexText.fontSize = 20f;
        indexText.color = new Color(0.85f, 0.85f, 0.85f, 1f);
        indexText.alignment = TextAlignmentOptions.TopLeft;
        indexText.raycastTarget = false;

        ui = slot.AddComponent<HotbarSlotUI>();
        ui.Wire(icon, background, highlight, indexText);
    }

    private static void SetItemCollidersEnabled(Transform item, bool enabled)
    {
        if (item == null) return;

        Collider[] colliders = item.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            colliders[i].enabled = enabled;
        }
    }

    private void OnDestroy()
    {
        if (builtRoot != null)
        {
            Destroy(builtRoot);
        }
    }
}
