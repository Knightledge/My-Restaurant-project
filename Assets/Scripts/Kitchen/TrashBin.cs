using UnityEngine;

/// <summary>
/// Fixed trash can. Uses the same selected-hotbar-slot pattern as the
/// dispensers' Return action: when the player interacts, the currently selected
/// item is destroyed instead of being dropped into the world.
///
/// Attach to the existing Trash object. The Interactable is added automatically
/// and kept non-carryable.
/// </summary>
[RequireComponent(typeof(Interactable))]
public class TrashBin : MonoBehaviour
{
    private const string PromptText = "Throw Away";

    private Interactable interactable;
    private PlayerInventory playerInventory;

    private void Awake()
    {
        interactable = GetComponent<Interactable>();
        interactable.Carryable = false;
        interactable.Prompt = string.Empty;
        interactable.Interacted += OnInteract;
    }

    private void Start()
    {
        playerInventory = FindAnyObjectByType<PlayerInventory>();
    }

    private void Update()
    {
        if (GameSession.Ended) return;

        if (playerInventory == null) playerInventory = FindAnyObjectByType<PlayerInventory>();

        string desiredPrompt = playerInventory != null && playerInventory.SelectedItem != null
            ? PromptText
            : string.Empty;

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
        if (GameSession.Ended) return;

        PlayerInventory inventory = interactor != null ? interactor.GetComponent<PlayerInventory>() : null;
        if (inventory == null || inventory.SelectedItem == null) return;

        // Same as a dispenser Return: consume the selected slot instantly.
        inventory.DestroySelected();
    }
}
