using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Marks a scene object as interactable. The PlayerInteractor on the player
/// shows this object's prompt while it is the closest interactable in range,
/// and fires On Interact when the player presses the interaction key.
///
/// Attach to the object itself, or - for large objects like the conveyor belt -
/// to a child empty placed where the player should stand, and drag that empty
/// into Detection Point. No collider is required: the player script finds
/// interactables through a registry, not physics.
/// </summary>
public class Interactable : MonoBehaviour
{
    [Tooltip("What the prompt says, e.g. 'Take Ingredient' shows as '[E] Take Ingredient'.")]
    [SerializeField] private string prompt = "Interact";

    [Tooltip("Can be picked up into the player's inventory (ingredients and other loose items). Leave OFF for fixed objects like stoves and doors. Items riding a conveyor belt are marked carryable automatically. Keep the Interactable on the prefab's ROOT so the whole item gets carried.")]
    [SerializeField] private bool carryable;

    [Tooltip("When ON, PlayerInteractor prefixes the prompt with [E]. Turn OFF for objects whose prompt already contains its own controls (e.g. a plate).")]
    [SerializeField] private bool showInteractionKey = true;

    [Tooltip("For large objects: where distance to the player is measured from. Drag a child empty placed at the spot the player stands. Leave empty to use this object's own position.")]
    [SerializeField] private Transform detectionPoint;

    [Tooltip("Seconds this is locked out after being used (stops key-mash double-triggering). 0 = no cooldown.")]
    [SerializeField] private float cooldown = 0f;

    [Tooltip("Targeting priority when several interactables are in range. Higher wins; carryables still win ties. Use negative values for items that should not steal station prompts.")]
    [SerializeField] private int priority;

    [Tooltip("Fired when the player interacts. Wire anything here: ConveyorBelt.RemoveFrontItem, sounds, Animator.SetTrigger, doors, ...")]
    [SerializeField] private UnityEvent onInteract;

    /// <summary>Code-driven hook, fired in addition to On Interact. A prefab's
    /// On Interact event can't reference scene objects, so spawned items use
    /// this instead - e.g. the conveyor belt subscribes its riding items to
    /// take themselves off the belt when interacted with.</summary>
    public event System.Action<GameObject> Interacted;

    // Every enabled Interactable in loaded scenes. Self-maintaining through
    // OnEnable/OnDisable, so the player script never needs colliders to find
    // them.
    private static readonly List<Interactable> registry = new List<Interactable>();
    public static IReadOnlyList<Interactable> Registry { get { return registry; } }

    private float lastInteractTime = -999999f;

    private void OnEnable()
    {
        registry.Add(this);
    }

    private void OnDisable()
    {
        registry.Remove(this);
    }

    public string Prompt { get { return prompt; } set { prompt = value; } }

    /// <summary>Can the player pick this up into their inventory? The belt
    /// marks its riding items carryable automatically.</summary>
    public bool Carryable { get { return carryable; } set { carryable = value; } }

    /// <summary>Whether PlayerInteractor adds the [E] prefix to this prompt.</summary>
    public bool ShowInteractionKey { get { return showInteractionKey; } set { showInteractionKey = value; } }

    /// <summary>Targeting priority. Higher values win over nearby interactables.</summary>
    public int Priority { get { return priority; } set { priority = value; } }

    /// <summary>Where the player's distance to this interactable is measured.</summary>
    public Vector3 DetectionPosition
    {
        get { return detectionPoint != null ? detectionPoint.position : transform.position; }
    }

    /// <summary>Runs the interaction (called by PlayerInteractor on key press).
    /// The interactor parameter is the player's GameObject, for subclasses
    /// that care who did the interacting.</summary>
    public void Interact(GameObject interactor)
    {
        if (Time.time - lastInteractTime < cooldown) return;
        lastInteractTime = Time.time;
        if (onInteract != null) onInteract.Invoke();
        if (Interacted != null) Interacted(interactor);
    }
}
