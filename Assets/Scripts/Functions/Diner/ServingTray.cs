using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A carryable serving tray. It takes one hotbar slot but can hold several
/// finished dishes. Looking at a dropped tray with a finished dish selected
/// shows a Load prompt; E adds that dish and consumes it. Loaded dishes are
/// shown as their real prefabs, stacked on top of each other. With no valid
/// dish selected, E picks the tray up. A selected tray serves every matching
/// dish when used at a table.
/// </summary>
[RequireComponent(typeof(Interactable))]
public class ServingTray : MonoBehaviour
{
    private const int TrayPriority = -10;

    [Tooltip("Maximum number of finished dishes this tray can hold.")]
    [SerializeField, Min(1)] private int capacity = 4;

    [Tooltip("Optional parent for the dish models. Leave empty to place them on the tray root.")]
    [SerializeField] private Transform dishAnchor;

    [Tooltip("World-space max dimension each loaded dish model is normalized to.")]
    [SerializeField, Min(0.01f)] private float dishVisualSize = 0.22f;

    [Tooltip("Height of the bottom dish above the tray surface.")]
    [SerializeField, Min(0f)] private float dishHeight = 0.06f;

    [Tooltip("How long the load feedback stays on the prompt.")]
    [SerializeField, Min(0.1f)] private float feedbackSeconds = 1.2f;

    private readonly List<string> dishes = new List<string>();
    private readonly List<GameObject> visuals = new List<GameObject>();
    private readonly List<float> dishHeights = new List<float>();
    private readonly List<float> dishBottomOffsets = new List<float>();

    private Interactable interactable;
    private PlayerInventory inventory;
    private DinerManager manager;
    private float feedbackUntil;

    private void Awake()
    {
        // A dropped tray should still be pickupable, but it must not steal the
        // tray-station prompt when both are in range.
        interactable = GetComponent<Interactable>();
        if (interactable == null) interactable = gameObject.AddComponent<Interactable>();

        interactable.Carryable = true;
        interactable.Priority = TrayPriority;
        if (string.IsNullOrEmpty(interactable.Prompt)) interactable.Prompt = PickupPrompt();

        interactable.Interacted -= OnInteract;
        interactable.Interacted += OnInteract;

        RefreshPrompt();
    }

    private void OnDestroy()
    {
        if (interactable != null) interactable.Interacted -= OnInteract;

        for (int i = 0; i < visuals.Count; i++)
        {
            if (visuals[i] != null) Destroy(visuals[i]);
        }
        visuals.Clear();
        dishHeights.Clear();
        dishBottomOffsets.Clear();
    }

    private void Update()
    {
        if (inventory == null) inventory = FindAnyObjectByType<PlayerInventory>();
        if (manager == null) manager = FindAnyObjectByType<DinerManager>();

        if (feedbackUntil > 0f && Time.time >= feedbackUntil) feedbackUntil = 0f;
        RefreshPrompt();
    }

    public int Capacity { get { return Mathf.Max(1, capacity); } }
    public int Count { get { return dishes.Count; } }
    public bool IsFull { get { return dishes.Count >= Capacity; } }
    public bool IsEmpty { get { return dishes.Count == 0; } }
    public IReadOnlyList<string> Dishes { get { return dishes; } }

    /// <summary>Adds one finished dish. The source prefab is cloned as a small
    /// visual on the tray with all gameplay scripts removed.</summary>
    public bool Load(string dishName, Transform sourceItem)
    {
        if (IsFull || string.IsNullOrEmpty(dishName)) return false;

        dishes.Add(dishName);

        float height = 0f;
        float bottomOffset = 0f;
        GameObject visual = sourceItem != null
            ? CreateDishVisual(sourceItem, out height, out bottomOffset)
            : null;

        visuals.Add(visual);
        dishHeights.Add(height);
        dishBottomOffsets.Add(bottomOffset);
        RebuildStack();
        return true;
    }

    /// <summary>Removes the given tray dish indices. Indices are sorted and
    /// removed back-to-front so multiple serves stay correct.</summary>
    public bool RemoveDishes(List<int> indices)
    {
        if (indices == null || indices.Count == 0) return false;

        indices.Sort();
        for (int i = indices.Count - 1; i >= 0; i--)
        {
            int index = indices[i];
            if (index < 0 || index >= dishes.Count) continue;

            dishes.RemoveAt(index);

            if (index < visuals.Count)
            {
                GameObject visual = visuals[index];
                if (visual != null) Destroy(visual);
                visuals.RemoveAt(index);
            }

            if (index < dishHeights.Count) dishHeights.RemoveAt(index);
            if (index < dishBottomOffsets.Count) dishBottomOffsets.RemoveAt(index);
        }

        RebuildStack();
        return true;
    }

    public string Summary()
    {
        if (dishes.Count == 0) return "empty";
        return string.Join(", ", dishes);
    }

    /// <summary>Dropped-tray interaction. A valid menu dish is loaded onto the
    /// tray instead of the tray being picked up; otherwise this is a pickup.</summary>
    private void OnInteract(GameObject player)
    {
        PlayerInventory playerInventory = player != null ? player.GetComponent<PlayerInventory>() : null;
        if (playerInventory == null) return;

        inventory = playerInventory;

        DinerManager.DishEntry dish;
        if (!HasLoadableDish(out dish)) return;

        Transform selected = inventory.SelectedItem;
        if (!Load(selected.name, selected)) return;

        // Keep Carryable off until RefreshPrompt runs again so PlayerInteractor
        // does not also add this tray to the inventory after the load.
        if (interactable != null) interactable.Carryable = false;
        playerInventory.DestroySelected();
        ShowFeedback("Loaded " + dish.displayName + " on tray");
    }

    /// <summary>True when the selected hotbar item is a finished menu dish that
    /// can still fit on this tray.</summary>
    private bool HasLoadableDish(out DinerManager.DishEntry dish)
    {
        dish = null;
        if (IsFull || inventory == null) return false;

        Transform selected = inventory.SelectedItem;
        if (selected == null || selected.GetComponent<ServingTray>() != null) return false;

        if (manager == null) manager = FindAnyObjectByType<DinerManager>();
        if (manager == null) return false;

        dish = manager.FindDish(selected.name);
        return dish != null;
    }

    /// <summary>Sets the visible prompt and whether E means "load" or "pick up".</summary>
    private void RefreshPrompt()
    {
        if (interactable == null || feedbackUntil > 0f) return;

        DinerManager.DishEntry dish;
        bool loading = HasLoadableDish(out dish);

        // While a load is available, Carryable stays off so PlayerInteractor
        // routes E through the normal Interact path instead of the pickup path.
        interactable.Carryable = !loading;

        string prompt = loading
            ? "Load " + dish.displayName + " on tray (" + Count + "/" + Capacity + ")"
            : PickupPrompt();

        if (interactable.Prompt != prompt) interactable.Prompt = prompt;
    }

    private string PickupPrompt()
    {
        return "Take Serving Tray (" + Count + "/" + Capacity + ")";
    }

    private void ShowFeedback(string message)
    {
        if (interactable == null) return;
        interactable.Prompt = message;
        feedbackUntil = Time.time + Mathf.Max(0.1f, feedbackSeconds);
    }

    /// <summary>Clones the actual dish prefab, strips gameplay components, and
    /// normalizes it to the tray's display size. Stacking is handled by RebuildStack.</summary>
    private GameObject CreateDishVisual(Transform source, out float stackedHeight, out float bottomOffset)
    {
        Transform parent = dishAnchor != null ? dishAnchor : transform;
        GameObject visual = Instantiate(source.gameObject, parent, false);
        visual.name = source.name + " (Tray)";

        // This clone is display-only. Strip gameplay scripts and colliders so it
        // cannot register prompts, be picked up, or block anything.
        MonoBehaviour[] behaviours = visual.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < behaviours.Length; i++) DestroyImmediate(behaviours[i]);
        Collider[] colliders = visual.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++) DestroyImmediate(colliders[i]);

        // Keep the prefab's authored rotation (the pizza uses -90 X to lie flat),
        // but neutralize its carried pose and scale before measuring.
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localScale = Vector3.one;

        // Measure in the tray/dish-anchor space so the stack uses the visual's
        // actual on-tray height, not its unrotated prefab-space height.
        Bounds bounds = CalculateParentBounds(visual.transform, parent);
        float maxDimension = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
        float scale = maxDimension > 0.0001f
            ? Mathf.Max(0.01f, dishVisualSize) / maxDimension
            : 1f;
        visual.transform.localScale = Vector3.one * scale;

        stackedHeight = Mathf.Max(0.02f, bounds.size.y * scale);
        bottomOffset = -bounds.min.y * scale;
        return visual;
    }

    /// <summary>Places every loaded dish directly on top of the one below it.
    /// Called after loading and after serving so removed dishes leave no gaps.</summary>
    private void RebuildStack()
    {
        float stackTop = 0f;

        for (int i = 0; i < visuals.Count; i++)
        {
            float height = i < dishHeights.Count ? dishHeights[i] : 0f;
            float bottomOffset = i < dishBottomOffsets.Count ? dishBottomOffsets[i] : 0f;

            // A tiny deterministic wobble keeps identical dishes readable
            // without turning the stack back into a grid.
            float wobble = (i % 2 == 0 ? -1f : 1f) * Mathf.Min(0.015f, height * 0.08f);

            if (visuals[i] != null)
            {
                visuals[i].transform.localPosition = new Vector3(
                    wobble,
                    Mathf.Max(0f, dishHeight) + bottomOffset + stackTop,
                    0f
                );
            }

            stackTop += height;
        }
    }

    /// <summary>Combined bounds of every enabled renderer under root, expressed
    /// in the tray's space so authored rotations affect stacking height.</summary>
    private static Bounds CalculateParentBounds(Transform root, Transform space)
    {
        if (space == null) space = root;

        Bounds result = new Bounds(Vector3.zero, Vector3.zero);
        bool found = false;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled) continue;

            Vector3 center = space.InverseTransformPoint(renderer.bounds.center);
            Vector3 extents = space.InverseTransformVector(renderer.bounds.extents);
            extents = new Vector3(Mathf.Abs(extents.x), Mathf.Abs(extents.y), Mathf.Abs(extents.z));

            Bounds parentSpace = new Bounds(center, extents * 2f);
            if (!found)
            {
                result = parentSpace;
                found = true;
            }
            else
            {
                result.Encapsulate(parentSpace);
            }
        }

        return result;
    }
}
