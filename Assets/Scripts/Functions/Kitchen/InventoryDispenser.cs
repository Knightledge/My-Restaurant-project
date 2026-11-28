using System;
using UnityEngine;

/// <summary>
/// A fixed interactable container that gives the player an item straight into
/// their hotbar when interacted with (e.g. a bun crate). Attach this to the box
/// alongside an Interactable. Keep that Interactable's Carryable OFF - the box
/// stays in place; the spawned item is what gets carried.
///
/// Supply is infinite. If the inventory is full, nothing is spawned. If the
/// selected hotbar slot already contains this dispenser's item, pressing E puts
/// it back instead (the item is consumed by the infinite supply).
/// </summary>
[RequireComponent(typeof(Interactable))]
public class InventoryDispenser : MonoBehaviour
{
    [Tooltip("Item prefab to give the player. The bun model/prefab works.")]
    [SerializeField] private GameObject itemPrefab;

    [Tooltip("Where the item appears briefly before going into the hotbar. Usually an empty child at the box opening.")]
    [SerializeField] private Transform spawnPoint;

    [Tooltip("Prompt shown while looking at the box.")]
    [SerializeField] private string prompt = "Take Bun";

    [Tooltip("Prompt shown when the selected hotbar slot already holds this item.")]
    [SerializeField] private string returnPrompt = "Return Bun";

    [Tooltip("Prompt on the spawned item after it is dropped and can be picked up again.")]
    [SerializeField] private string itemPrompt = "Take Bun";

    private Interactable interactable;
    private PlayerInventory playerInventory;

    private void Awake()
    {
        interactable = GetComponent<Interactable>();

        // The crate itself must never be picked up.
        interactable.Carryable = false;
        interactable.Prompt = prompt;
        interactable.Interacted += OnInteract;
    }

    private void Start()
    {
        playerInventory = FindAnyObjectByType<PlayerInventory>();
    }

    private void Update()
    {
        if (playerInventory == null) playerInventory = FindAnyObjectByType<PlayerInventory>();

        string desiredPrompt = SelectedItemMatchesDispenser() ? returnPrompt : prompt;
        if (interactable != null && interactable.Prompt != desiredPrompt)
        {
            interactable.Prompt = desiredPrompt;
        }
    }

    private void OnDestroy()
    {
        if (interactable != null) interactable.Interacted -= OnInteract;
    }

    private void OnInteract(GameObject interactor)
    {
        if (itemPrefab == null)
        {
            Debug.LogWarning("InventoryDispenser: no Item Prefab assigned on " + gameObject.name + ".", this);
            return;
        }

        PlayerInventory inventory = interactor != null ? interactor.GetComponent<PlayerInventory>() : null;
        if (inventory == null)
        {
            Debug.LogWarning("InventoryDispenser: the interacting object has no PlayerInventory.", this);
            return;
        }

        // Selected item matches this box: put it back instead of taking another.
        if (IsMatchingItem(inventory.SelectedItem))
        {
            inventory.DestroySelected();
            return;
        }

        if (inventory.IsFull) return; // no space - don't waste an item

        Vector3 position = spawnPoint != null ? spawnPoint.position : transform.position + Vector3.up * 0.5f;
        // Keep the prefab's authored tilt; the spawn point only adds a facing.
        Quaternion rotation = spawnPoint != null
            ? spawnPoint.rotation * itemPrefab.transform.localRotation
            : itemPrefab.transform.rotation;

        GameObject spawned = Instantiate(itemPrefab, position, rotation);
        spawned.name = CleanName(itemPrefab.name);
        spawned.SetActive(true);

        // Keep the Interactable on the ROOT so the whole item gets carried.
        Interactable itemInteractable = spawned.GetComponent<Interactable>();
        if (itemInteractable == null) itemInteractable = spawned.AddComponent<Interactable>();
        itemInteractable.Carryable = true;
        itemInteractable.Prompt = itemPrompt;

        // A plate dispenser is often set up with the raw plate model, which has
        // no Plate component. Attach it automatically so LMB/RMB assembly works.
        if (spawned.GetComponent<Plate>() == null &&
            spawned.name.IndexOf("plate", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            spawned.AddComponent<Plate>();
        }

        if (!inventory.TryAdd(spawned.transform))
        {
            Destroy(spawned);
        }
    }

    private bool SelectedItemMatchesDispenser()
    {
        return playerInventory != null && IsMatchingItem(playerInventory.SelectedItem);
    }

    private bool IsMatchingItem(Transform item)
    {
        if (item == null || itemPrefab == null) return false;
        return CleanName(item.name) == CleanName(itemPrefab.name);
    }

    private static string CleanName(string name)
    {
        return name.Replace("(Clone)", string.Empty).Trim();
    }
}
