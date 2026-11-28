using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Repeated-press chopping QTE with a filling/draining progress bar.
///
/// Attach alongside an Interactable on the cutting board. Keep that
/// Interactable's Carryable OFF. Every E press adds progress; progress drains
/// when the player stops pressing. At full progress, the selected item is
/// replaced in the same hotbar slot by its chopped version.
///
/// Chopped prefabs are found in Resources/KayKitRestaurant by name:
///   food_ingredient_carrot -> food_ingredient_carrot_chopped
///
/// Optional overrides handle products whose name is not simply "_chopped".
/// </summary>
[RequireComponent(typeof(Interactable))]
public class ChoppingStation : MonoBehaviour, IProgressPrompt, IDropBlocker
{
    [Header("Drop Blocking")]
    [Tooltip("Radius around the board where Q drop is ignored, so items cannot land here and get stuck.")]
    [SerializeField, Min(0f)] private float dropBlockRadius = 2f;

    [Header("QTE")]
    [Tooltip("Progress added by each E press. 0.34 = about three presses to fill.")]
    [SerializeField, Range(0.01f, 1f)] private float pressGain = 0.34f;

    [Tooltip("Seconds to wait after the last press before the bar starts draining.")]
    [SerializeField, Min(0f)] private float drainDelay = 0.35f;

    [Tooltip("Progress lost per second once draining starts. 0.5 = full to empty in 2s.")]
    [SerializeField, Min(0f)] private float drainRate = 0.5f;

    [Tooltip("Minimum seconds between counted presses. Stops one E press registering twice.")]
    [SerializeField, Min(0f)] private float pressDebounce = 0.08f;

    [Header("Visuals / Audio")]
    [Tooltip("Optional knife object. It gets a quick down/up motion on each press.")]
    [SerializeField] private Transform knifeTransform;

    [Tooltip("Local-space knife movement during a chop.")]
    [SerializeField] private Vector3 knifeChopOffset = new Vector3(0f, -0.15f, 0f);

    [Tooltip("Duration of one knife chop in seconds.")]
    [SerializeField, Min(0.01f)] private float chopAnimationTime = 0.12f;

    [Tooltip("Leave empty to load Resources/Audio_SFX/Cutting.")]
    [SerializeField] private AudioClip chopSound;

    [SerializeField, Range(0f, 1f)] private float volume = 0.8f;

    [Header("Recipes")]
    [Tooltip("Resources folder containing the chopped ingredient prefabs.")]
    [SerializeField] private string recipeFolder = "KayKitRestaurant";

    [Tooltip("Suffix appended to the source item name.")]
    [SerializeField] private string choppedSuffix = "_chopped";

    [Tooltip("Manual recipes for items whose result does not use the suffix above. An override can also point directly at a prefab, e.g. a custom fries model.")]
    [SerializeField] private RecipeOverride[] overrides =
    {
        new RecipeOverride("food_ingredient_tomato", "food_ingredient_tomato_slices"),
        new RecipeOverride("food_ingredient_ham", "food_ingredient_steak"),
        new RecipeOverride("food_ingredient_steak", "food_ingredient_steak_pieces"),
        new RecipeOverride("food_ingredient_steak_pieces", "food_ingredient_burger_uncooked"),
        new RecipeOverride("food_ingredient_potato_chopped", "food_ingredient_fries"),
    };

    private Interactable interactable;
    private PlayerInventory inventory;
    private AudioSource audioSource;
    private Coroutine knifeRoutine;
    private Vector3 knifeRestPosition;

    private Transform trackedItem;
    private float progress;
    private float lastPressTime = -999999f;

    /// <summary>Progress bar is shown whenever the selected item can be chopped.</summary>
    public bool ShowProgress { get { return HasChoppableSelected(); } }

    public float Progress01 { get { return Mathf.Clamp01(progress); } }

    /// <summary>
    /// Blocks Q drops near the board so items cannot land on it and get stuck.
    /// Horizontal distance only: the player's pivot is lower than the board.
    /// </summary>
    public bool BlocksDrop(Vector3 playerPosition)
    {
        if (!isActiveAndEnabled) return false;

        Vector3 station = transform.position;
        Vector3 player = playerPosition;
        station.y = 0f;
        player.y = 0f;

        return (station - player).sqrMagnitude <= dropBlockRadius * dropBlockRadius;
    }

    private void Awake()
    {
        interactable = GetComponent<Interactable>();
        interactable.Carryable = false;
        interactable.Interacted += OnInteract;

        if (chopSound == null)
        {
            chopSound = Resources.Load<AudioClip>("Audio_SFX/Cutting");
        }

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null && chopSound != null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
        }
        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0f;
        }

        if (knifeTransform != null)
        {
            knifeRestPosition = knifeTransform.localPosition;
        }

        pressGain = Mathf.Clamp01(pressGain);
        pressDebounce = Mathf.Max(0f, pressDebounce);
        drainDelay = Mathf.Max(0f, drainDelay);
        drainRate = Mathf.Max(0f, drainRate);
        chopAnimationTime = Mathf.Max(0.01f, chopAnimationTime);
    }

    private void OnDestroy()
    {
        if (interactable != null)
        {
            interactable.Interacted -= OnInteract;
        }
        if (audioSource != null) audioSource.Stop();
    }

    private void Update()
    {
        if (GameSession.Ended) return;

        if (inventory == null)
        {
            inventory = FindAnyObjectByType<PlayerInventory>();
        }

        Transform selected = inventory != null ? inventory.SelectedItem : null;

        // A different selected item/slot invalidates any partial progress.
        if (!ReferenceEquals(selected, trackedItem))
        {
            if (progress > 0f) ResetProgress();
            trackedItem = selected;
        }

        if (progress > 0f && Time.time - lastPressTime > drainDelay)
        {
            progress = Mathf.Max(0f, progress - drainRate * Time.deltaTime);
        }

        string desiredPrompt;
        if (inventory == null)
        {
            desiredPrompt = "Chop";
        }
        else
        {
            ChopRecipe recipe = ResolveRecipe(selected);
            desiredPrompt = recipe != null
                ? "Chop " + DisplayName(selected.name)
                : "Nothing to Chop";
        }

        if (interactable != null && interactable.Prompt != desiredPrompt)
        {
            interactable.Prompt = desiredPrompt;
        }
    }

    private void OnInteract(GameObject interactor)
    {
        PlayerInventory playerInventory = interactor != null
            ? interactor.GetComponent<PlayerInventory>()
            : null;
        if (playerInventory == null) return;

        inventory = playerInventory;
        Transform selected = inventory.SelectedItem;
        ChopRecipe recipe = ResolveRecipe(selected);
        if (recipe == null) return;

        if (!ReferenceEquals(trackedItem, selected))
        {
            ResetProgress();
            trackedItem = selected;
        }

        if (Time.time - lastPressTime < pressDebounce) return;
        lastPressTime = Time.time;

        progress = Mathf.Clamp01(progress + pressGain);
        PlayChopSound();
        KickKnife();

        if (progress >= 1f)
        {
            CompleteChop(inventory, recipe);
        }
    }

    private void CompleteChop(PlayerInventory playerInventory, ChopRecipe recipe)
    {
        GameObject prefab = recipe.Prefab != null
            ? recipe.Prefab
            : Resources.Load<GameObject>(ResourcePath(recipe.Name));
        if (prefab == null)
        {
            Debug.LogWarning("ChoppingStation: could not load chopped prefab '" + recipe.Name +
                             "' from Resources/" + recipeFolder + ".", this);
            if (audioSource != null) audioSource.Stop();
            ResetProgress();
            return;
        }

        // Keep the prefab's authored orientation instead of forcing upright.
        GameObject chopped = Instantiate(prefab, transform.position + Vector3.up * 0.25f, prefab.transform.rotation);
        chopped.name = recipe.Name;

        Interactable itemInteractable = chopped.GetComponent<Interactable>();
        if (itemInteractable == null)
        {
            itemInteractable = chopped.AddComponent<Interactable>();
        }
        itemInteractable.Carryable = true;
        itemInteractable.Prompt = "Take " + DisplayName(recipe.Name);

        if (!playerInventory.ReplaceSelected(chopped.transform))
        {
            Destroy(chopped);
        }

        // Cut any still-playing one-shot so the chop sound does not continue
        // after the item has finished.
        if (audioSource != null) audioSource.Stop();

        ResetProgress();
        trackedItem = null; // next selected item starts a fresh QTE
    }

    private void ResetProgress()
    {
        progress = 0f;
        lastPressTime = -999999f;
    }

    private bool HasChoppableSelected()
    {
        if (inventory == null)
        {
            inventory = FindAnyObjectByType<PlayerInventory>();
        }
        return inventory != null && ResolveRecipe(inventory.SelectedItem) != null;
    }

    private ChopRecipe ResolveRecipe(Transform item)
    {
        if (item == null) return null;

        string source = CleanName(item.name);

        // Overrides are checked first, so an item ending in "_chopped" can still
        // have a second chop step (e.g. chopped potato -> fries).
        if (overrides != null)
        {
            for (int i = 0; i < overrides.Length; i++)
            {
                RecipeOverride entry = overrides[i];
                if (string.IsNullOrEmpty(entry.sourceName)
                    || !string.Equals(CleanName(entry.sourceName), source, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (entry.resultPrefab != null)
                {
                    return new ChopRecipe(CleanName(entry.resultPrefab.name), entry.resultPrefab);
                }

                if (!string.IsNullOrEmpty(entry.resultName))
                {
                    return new ChopRecipe(CleanName(entry.resultName), null);
                }
            }
        }

        if (!source.StartsWith("food_ingredient_", StringComparison.OrdinalIgnoreCase)) return null;
        if (!string.IsNullOrEmpty(choppedSuffix)
            && source.EndsWith(choppedSuffix, StringComparison.OrdinalIgnoreCase))
        {
            return null; // already chopped and no explicit second-step recipe
        }

        string result = source + choppedSuffix;
        return Resources.Load<GameObject>(ResourcePath(result)) != null
            ? new ChopRecipe(result, null)
            : null;
    }

    private string ResourcePath(string itemName)
    {
        return string.IsNullOrEmpty(recipeFolder) ? itemName : recipeFolder + "/" + itemName;
    }

    private static string CleanName(string name)
    {
        return string.IsNullOrEmpty(name) ? string.Empty : name.Replace("(Clone)", string.Empty).Trim();
    }

    private static string DisplayName(string rawName)
    {
        string name = CleanName(rawName);
        const string prefix = "food_ingredient_";
        if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            name = name.Substring(prefix.Length);
        }

        name = name.Replace('_', ' ').Trim();
        if (name.Length == 0) return "Item";

        // Lower-case the rest so "CARROT" does not look shouty.
        name = char.ToUpper(name[0]) + name.Substring(1).ToLowerInvariant();
        return name;
    }

    private void PlayChopSound()
    {
        if (chopSound != null && audioSource != null)
        {
            // Stop first so fast repeated presses don't stack overlapping
            // copies of the clip into a continuous looping sound.
            audioSource.Stop();
            audioSource.PlayOneShot(chopSound, volume);
        }
    }

    private void KickKnife()
    {
        if (knifeTransform == null || knifeRoutine != null) return;
        knifeRoutine = StartCoroutine(KnifeChop());
    }

    private IEnumerator KnifeChop()
    {
        float half = chopAnimationTime * 0.5f;
        Vector3 down = knifeRestPosition + knifeChopOffset;

        for (float t = 0f; t < half; t += Time.deltaTime)
        {
            knifeTransform.localPosition = Vector3.Lerp(knifeRestPosition, down, t / half);
            yield return null;
        }

        knifeTransform.localPosition = down;

        for (float t = 0f; t < half; t += Time.deltaTime)
        {
            knifeTransform.localPosition = Vector3.Lerp(down, knifeRestPosition, t / half);
            yield return null;
        }

        knifeTransform.localPosition = knifeRestPosition;
        knifeRoutine = null;
    }

    [Serializable]
    private struct RecipeOverride
    {
        public string sourceName;
        public string resultName;

        [Tooltip("Optional: assign the result prefab directly. Overrides Result Name and works outside Resources.")]
        public GameObject resultPrefab;

        public RecipeOverride(string sourceName, string resultName)
        {
            this.sourceName = sourceName;
            this.resultName = resultName;
            this.resultPrefab = null;
        }
    }

    /// <summary>Resolved output of a chop recipe: a display/asset name and,
    /// when supplied by an override, the prefab to instantiate directly.</summary>
    private sealed class ChopRecipe
    {
        public readonly string Name;
        public readonly GameObject Prefab;

        public ChopRecipe(string name, GameObject prefab)
        {
            Name = name;
            Prefab = prefab;
        }
    }
}
