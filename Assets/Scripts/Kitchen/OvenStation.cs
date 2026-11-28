using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Oven station for prepared plates.
///
/// Keep Interactable Carryable OFF. Press E with a prepared Plate selected to
/// put it in the oven. Baking runs on a timer; when it finishes the prompt
/// becomes "Take Out ...". Press E during the take-out window to get the dish,
/// or wait too long and it burns into burger trash.
///
/// Only plates that are prepared for one of this oven's recipes are accepted.
/// Result prefabs are assigned directly in the Inspector so prefabs outside
/// Resources (e.g. the meat pie model) work.
/// </summary>
[RequireComponent(typeof(Interactable))]
public class OvenStation : MonoBehaviour, IProgressPrompt
{
    [Header("Recipes")]
    [SerializeField] private OvenRecipe[] recipes =
    {
        new OvenRecipe("Pizza", new[]
        {
            "food_ingredient_potato_mashed",
            "food_ingredient_cheese_chopped",
            "food_ingredient_tomato_slices",
        }),
        new OvenRecipe("Meat Pie", new[]
        {
            "food_ingredient_potato_mashed",
            "food_ingredient_steak_pieces",
        }),
    };

    [Tooltip("Resources path used for the burnt output.")]
    [SerializeField] private string burntResourceName = "KayKitRestaurant/food_ingredient_burger_trash";

    [Tooltip("Where the plate sits while baking. Leave empty to use the oven itself.")]
    [SerializeField] private Transform plateAnchor;

    [Header("Timing")]
    [SerializeField, Range(0.5f, 20f)] private float bakeSeconds = 6f;
    [SerializeField, Range(1f, 15f)] private float takeOutWindow = 3f;

    [Header("Insertion")]
    [Tooltip("How close the player must be for E to insert the selected prepared plate.")]
    [SerializeField, Range(0.5f, 6f)] private float insertionRange = 2.5f;

    [Tooltip("How directly the player must face the oven for the E fallback (degrees, full cone).")]
    [SerializeField, Range(0f, 180f)] private float facingAngle = 120f;

    [Header("Audio")]
    [SerializeField] private AudioClip startSound;
    [SerializeField] private AudioClip doneSound;
    [SerializeField] private AudioClip burnSound;

    private enum OvenState { Idle, Baking, Ready }

    private Interactable interactable;
    private PlayerInventory inventory;
    private PlayerInteractor interactor;
    private AudioSource audioSource;

    private OvenState state;
    private OvenRecipe activeRecipe;
    private Transform plateInOven;
    private float progress;
    private float takeOutLeft;

    public bool ShowProgress { get { return state == OvenState.Baking; } }
    public float Progress01 { get { return Mathf.Clamp01(progress); } }

    private void Awake()
    {
        interactable = GetComponent<Interactable>();
        interactable.Carryable = false;
        interactable.Interacted += OnInteract;

        if (doneSound == null) doneSound = Resources.Load<AudioClip>("Audio_SFX/OvenDoneCooking");
        if (burnSound == null) burnSound = Resources.Load<AudioClip>("Audio_SFX/BurntMeat");

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null && (startSound != null || doneSound != null || burnSound != null))
        {
            audioSource = gameObject.AddComponent<AudioSource>();
        }
        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0f;
        }

        if (recipes != null)
        {
            for (int i = 0; i < recipes.Length; i++)
            {
                if (recipes[i].resultPrefab == null)
                {
                    Debug.LogWarning("OvenStation: assign a Result Prefab for '" + recipes[i].recipeName +
                                     "' in the Inspector.", this);
                }
            }
        }

        RefreshPrompt();
    }

    private void OnDestroy()
    {
        if (interactable != null) interactable.Interacted -= OnInteract;
        if (audioSource != null) audioSource.Stop();
        if (plateInOven != null) Destroy(plateInOven.gameObject);
    }

    private void Update()
    {
        if (GameSession.Ended) return;

        if (inventory == null) inventory = FindAnyObjectByType<PlayerInventory>();
        if (interactor == null) interactor = FindAnyObjectByType<PlayerInteractor>();

        // Fallback: a nearby carryable (e.g. the plate still on the counter) can
        // steal PlayerInteractor's target, so pressing E at the oven would just
        // pick that up. Accept the selected prepared plate directly when the
        // player is in range/facing and the normal target is not this oven.
        Keyboard kb = Keyboard.current;
        if (kb != null && !RecipeBookUI.IsOpen && kb.eKey.wasPressedThisFrame && state == OvenState.Idle && inventory != null)
        {
            if (interactor == null || !ReferenceEquals(interactor.CurrentTarget, interactable))
            {
                if (PlayerCanReach(inventory.transform)) TryInsertPlate(inventory);
            }
        }

        if (state == OvenState.Baking)
        {
            progress = Mathf.Min(1f, progress + Time.deltaTime / Mathf.Max(0.1f, bakeSeconds));
            if (progress >= 1f)
            {
                state = OvenState.Ready;
                takeOutLeft = Mathf.Max(1f, takeOutWindow);
                if (audioSource != null) audioSource.Stop();
                Play(doneSound);
            }
        }
        else if (state == OvenState.Ready)
        {
            takeOutLeft -= Time.deltaTime;
            if (takeOutLeft <= 0f)
            {
                Finish(true);
                return;
            }
        }

        RefreshPrompt();
    }

    private void OnInteract(GameObject interactorObject)
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (state == OvenState.Baking) return;

        if (state == OvenState.Ready)
        {
            Finish(false);
            return;
        }

        PlayerInventory playerInventory = interactorObject != null
            ? interactorObject.GetComponent<PlayerInventory>()
            : null;
        if (playerInventory == null) return;

        TryInsertPlate(playerInventory);
    }

    /// <summary>Attempts to take the selected prepared plate and start baking.</summary>
    private void TryInsertPlate(PlayerInventory playerInventory)
    {
        Transform selected = playerInventory.SelectedItem;
        if (selected == null) return;

        Plate plate = selected.GetComponent<Plate>();
        if (plate == null) return;

        OvenRecipe match = FindRecipe(plate);
        if (match == null) return;

        Transform taken = playerInventory.RemoveSelected();
        if (taken == null) return;

        plateInOven = taken;
        Transform parent = plateAnchor != null ? plateAnchor : transform;
        taken.SetParent(parent, false);
        taken.localPosition = Vector3.zero;
        taken.localRotation = Quaternion.identity;

        Interactable plateInteractable = taken.GetComponent<Interactable>();
        if (plateInteractable != null) plateInteractable.enabled = false;
        Plate plateComponent = taken.GetComponent<Plate>();
        if (plateComponent != null) plateComponent.enabled = false;
        DroppedItem dropped = taken.GetComponent<DroppedItem>();
        if (dropped != null) dropped.enabled = false;

        activeRecipe = match;
        state = OvenState.Baking;
        progress = 0f;
        takeOutLeft = 0f;
        Play(startSound);
        RefreshPrompt();
    }

    /// <summary>Distance + facing check for the E fallback.</summary>
    private bool PlayerCanReach(Transform playerTransform)
    {
        if (playerTransform == null) return false;

        Vector3 point = interactable != null ? interactable.DetectionPosition : transform.position;
        Vector3 toOven = point - playerTransform.position;
        if (toOven.sqrMagnitude > insertionRange * insertionRange) return false;

        Vector3 flat = new Vector3(toOven.x, 0f, toOven.z);
        Vector3 forward = playerTransform.forward;
        forward.y = 0f;
        if (flat.sqrMagnitude < 0.0001f || forward.sqrMagnitude < 0.0001f) return true;

        float cos = Mathf.Cos(Mathf.Clamp(facingAngle, 0f, 180f) * 0.5f * Mathf.Deg2Rad);
        return Vector3.Dot(forward.normalized, flat.normalized) >= cos;
    }

    private OvenRecipe FindRecipe(Plate plate)
    {
        if (recipes == null) return null;

        // The plate has no "prepared" flag for cooking dishes any more - the
        // oven decides purely from the exact ingredients on the plate.
        Dictionary<string, int> plateCounts = CountNames(plate.Ingredients);

        for (int i = 0; i < recipes.Length; i++)
        {
            OvenRecipe recipe = recipes[i];
            if (SameCounts(plateCounts, CountNames(recipe.ingredientNames)))
            {
                return recipe;
            }
        }
        return null;
    }

    private void Finish(bool burnt)
    {
        GameObject prefab = burnt
            ? Resources.Load<GameObject>(burntResourceName)
            : (activeRecipe != null ? activeRecipe.resultPrefab : null);

        if (prefab == null)
        {
            Debug.LogWarning("OvenStation: no " + (burnt ? "burnt" : "cooked") +
                             " prefab available for this recipe.", this);
        }
        else
        {
            // Preserve the prefab's authored orientation (e.g. pizza lies flat).
            GameObject result = Instantiate(prefab, transform.position + Vector3.up * 0.35f, prefab.transform.rotation);
            string resultName = CleanName(prefab.name);
            result.name = resultName;

            Interactable itemInteractable = result.GetComponent<Interactable>();
            if (itemInteractable == null) itemInteractable = result.AddComponent<Interactable>();
            itemInteractable.Carryable = true;
            itemInteractable.Prompt = "Take " + DisplayName(resultName);

            if (inventory != null) inventory.TryAdd(result.transform);
        }

        if (plateInOven != null)
        {
            Destroy(plateInOven.gameObject);
            plateInOven = null;
        }

        if (audioSource != null) audioSource.Stop();
        if (!burnt) Play(doneSound);
        Play(burnt ? burnSound : null);

        state = OvenState.Idle;
        activeRecipe = null;
        progress = 0f;
        takeOutLeft = 0f;
        RefreshPrompt();
    }

    private void RefreshPrompt()
    {
        if (interactable == null) return;

        string prompt;
        switch (state)
        {
            case OvenState.Baking:
                prompt = "Baking " + (activeRecipe != null ? activeRecipe.recipeName : "") + "...";
                break;
            case OvenState.Ready:
                prompt = "Take Out " + (activeRecipe != null ? activeRecipe.recipeName : "") +
                         " (" + Mathf.CeilToInt(Mathf.Max(0f, takeOutLeft)) + "s)";
                break;
            default:
                prompt = "Insert Pizza or Meat Pie Plate";
                break;
        }

        if (interactable.Prompt != prompt) interactable.Prompt = prompt;
    }

    private void Play(AudioClip clip)
    {
        if (clip != null && audioSource != null) audioSource.PlayOneShot(clip, 0.8f);
    }

    private static Dictionary<string, int> CountNames(IEnumerable<string> names)
    {
        Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (names == null) return counts;
        foreach (string name in names)
        {
            if (!string.IsNullOrEmpty(name)) AddCount(counts, CleanName(name));
        }
        return counts;
    }

    private static void AddCount(Dictionary<string, int> counts, string name)
    {
        if (string.IsNullOrEmpty(name)) return;
        int count;
        counts.TryGetValue(name, out count);
        counts[name] = count + 1;
    }

    private static bool IsSubSet(Dictionary<string, int> subset, Dictionary<string, int> superset)
    {
        foreach (KeyValuePair<string, int> pair in subset)
        {
            int allowed;
            if (!superset.TryGetValue(pair.Key, out allowed) || pair.Value > allowed) return false;
        }
        return true;
    }

    private static bool SameCounts(Dictionary<string, int> a, Dictionary<string, int> b)
    {
        return a.Count == b.Count && IsSubSet(a, b);
    }

    private static string CleanName(string name)
    {
        return string.IsNullOrEmpty(name) ? string.Empty : name.Replace("(Clone)", string.Empty).Trim();
    }

    private static string DisplayName(string rawName)
    {
        string name = CleanName(rawName);
        const string prefix = "food_ingredient_";
        if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) name = name.Substring(prefix.Length);
        name = name.Replace('_', ' ').Trim();
        if (name.Length == 0) return "Item";
        return char.ToUpper(name[0]) + name.Substring(1).ToLowerInvariant();
    }

    [Serializable]
    private sealed class OvenRecipe
    {
        public string recipeName;
        public string[] ingredientNames;
        public GameObject resultPrefab;

        public OvenRecipe(string recipeName, string[] ingredientNames)
        {
            this.recipeName = recipeName;
            this.ingredientNames = ingredientNames;
            resultPrefab = null;
        }
    }
}
