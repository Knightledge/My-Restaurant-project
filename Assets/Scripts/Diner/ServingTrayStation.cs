using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Counter/station that dispenses empty serving trays and loads finished dishes
/// onto the tray in the player's inventory. The tray itself occupies one hotbar
/// slot; dishes loaded onto it do not.
/// </summary>
[RequireComponent(typeof(Interactable))]
public class ServingTrayStation : MonoBehaviour
{
    [Tooltip("Serving tray prefab. It should have a ServingTray component; one is added if missing.")]
    [SerializeField] private GameObject trayPrefab;

    [Tooltip("How long feedback messages stay on the prompt.")]
    [SerializeField, Min(0.1f)] private float feedbackSeconds = 1.8f;

    private Interactable interactable;
    private PlayerInventory inventory;
    private DinerManager manager;
    private float feedbackUntil;

    private void Awake()
    {
        interactable = GetComponent<Interactable>();
        interactable.Carryable = false;
        interactable.Interacted += OnInteract;

        if (trayPrefab == null)
        {
            Debug.LogWarning("ServingTrayStation: assign a Tray Prefab in the Inspector.", this);
        }
    }

    private void OnDestroy()
    {
        if (interactable != null) interactable.Interacted -= OnInteract;
    }

    private void Update()
    {
        if (inventory == null) inventory = FindAnyObjectByType<PlayerInventory>();
        if (manager == null) manager = FindAnyObjectByType<DinerManager>();

        if (feedbackUntil > 0f && Time.time >= feedbackUntil) feedbackUntil = 0f;
        RefreshPrompt();
    }

    private void OnInteract(GameObject player)
    {
        PlayerInventory playerInventory = player != null ? player.GetComponent<PlayerInventory>() : null;
        if (playerInventory == null) return;

        inventory = playerInventory;
        ServingTray tray = FindTray(playerInventory);

        if (tray == null)
        {
            TakeTray(playerInventory);
            return;
        }

        LoadDish(playerInventory, tray);
    }

    private void TakeTray(PlayerInventory playerInventory)
    {
        if (trayPrefab == null)
        {
            ShowFeedback("No tray prefab assigned");
            return;
        }

        if (playerInventory.IsFull)
        {
            ShowFeedback("Inventory full");
            return;
        }

        GameObject trayObject = Instantiate(trayPrefab, transform.position + Vector3.up * 0.5f, Quaternion.identity);
        trayObject.name = "Serving Tray";

        ServingTray tray = trayObject.GetComponent<ServingTray>();
        if (tray == null) tray = trayObject.AddComponent<ServingTray>();

        Interactable itemInteractable = trayObject.GetComponent<Interactable>();
        if (itemInteractable == null) itemInteractable = trayObject.AddComponent<Interactable>();
        itemInteractable.Carryable = true;
        itemInteractable.Prompt = TrayPrompt(tray);

        if (!playerInventory.TryAdd(trayObject.transform))
        {
            Destroy(trayObject);
            ShowFeedback("Inventory full");
            return;
        }

        ShowFeedback("Took Serving Tray");
    }

    private void LoadDish(PlayerInventory playerInventory, ServingTray tray)
    {
        Transform selected = playerInventory.SelectedItem;
        if (selected == null || selected.GetComponent<ServingTray>() != null)
        {
            ShowFeedback(tray.IsFull ? "Tray full" : "Select a finished dish");
            return;
        }

        if (tray.IsFull)
        {
            ShowFeedback("Tray full");
            return;
        }

        if (manager == null) manager = FindAnyObjectByType<DinerManager>();
        DinerManager.DishEntry dish = manager != null ? manager.FindDish(selected.name) : null;
        if (dish == null)
        {
            ShowFeedback("That is not a menu dish");
            return;
        }

        if (!tray.Load(selected.name, selected))
        {
            ShowFeedback("Tray full");
            return;
        }

        playerInventory.DestroySelected();
        UpdateTrayPrompt(tray);
        ShowFeedback("Loaded " + dish.displayName + " on tray");
    }

    private void RefreshPrompt()
    {
        if (interactable == null || feedbackUntil > 0f) return;

        ServingTray tray = FindTray(inventory);
        string prompt;

        if (tray == null && trayPrefab == null)
        {
            prompt = "No tray prefab assigned";
        }
        else if (tray == null)
        {
            prompt = inventory != null && inventory.IsFull ? "Inventory full" : "Take Serving Tray";
        }
        else if (tray.IsFull)
        {
            prompt = "Tray full - take it to a table";
        }
        else
        {
            Transform selected = inventory != null ? inventory.SelectedItem : null;
            if (selected == null || selected.GetComponent<ServingTray>() != null)
            {
                prompt = "Select a finished dish";
            }
            else if (manager == null || manager.FindDish(selected.name) == null)
            {
                prompt = "That is not a menu dish";
            }
            else
            {
                DinerManager.DishEntry dish = manager.FindDish(selected.name);
                prompt = "Load " + (dish != null ? dish.displayName : "Dish") + " on tray";
            }
        }

        if (interactable.Prompt != prompt) interactable.Prompt = prompt;
    }

    private static ServingTray FindTray(PlayerInventory playerInventory)
    {
        if (playerInventory == null) return null;

        IReadOnlyList<Transform> items = playerInventory.Items;
        if (items == null) return null;

        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] == null) continue;
            ServingTray tray = items[i].GetComponent<ServingTray>();
            if (tray != null) return tray;
        }
        return null;
    }

    private static string TrayPrompt(ServingTray tray)
    {
        if (tray == null) return "Serving Tray";
        return "Serving Tray (" + tray.Count + "/" + tray.Capacity + ")";
    }

    private static void UpdateTrayPrompt(ServingTray tray)
    {
        if (tray == null) return;
        Interactable itemInteractable = tray.GetComponent<Interactable>();
        if (itemInteractable != null) itemInteractable.Prompt = TrayPrompt(tray);
    }

    private void ShowFeedback(string message)
    {
        if (interactable == null) return;
        interactable.Prompt = message;
        feedbackUntil = Time.time + Mathf.Max(0.1f, feedbackSeconds);
    }
}
