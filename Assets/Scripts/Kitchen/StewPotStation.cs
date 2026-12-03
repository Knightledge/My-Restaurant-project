using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Generic stew pot with hold-to-stir cooking.
///
/// Attach alongside an Interactable on the pot. Keep Carryable OFF.
/// Press E with a chopped ingredient selected to add it to the pot. Order does
/// not matter. When the pot contents exactly match a recipe (as a count-based
/// set), the prompt becomes "Hold E to Make ..." and holding E fills the simmer
/// bar. Releasing E drains it slowly. A wrong or extra ingredient invalidates
/// the mixture: the prompt goes blank and E stops working until the pot is
/// dumped with Q.
///
/// Result prefabs are assigned directly in the Inspector so any soup model can
/// be used, including prefabs outside Resources.
/// </summary>
[RequireComponent(typeof(Interactable))]
public class StewPotStation : MonoBehaviour, IProgressPrompt, IDropBlocker
{
    [Header("Recipes")]
    [SerializeField] private PotRecipe[] recipes =
    {
        new PotRecipe("Tomato Soup", new[]
        {
            "food_ingredient_tomato_slices",
            "food_ingredient_onion_chopped",
            "food_ingredient_steak_pieces",
        }),
        new PotRecipe("Potato Soup", new[]
        {
            "food_ingredient_potato_chopped",
            "food_ingredient_cheese_chopped",
            "food_ingredient_onion_chopped",
        }),
    };

    [Tooltip("Resources folder used only for the small ingredient visuals inside the pot.")]
    [SerializeField] private string resourceFolder = "KayKitRestaurant";

    [Tooltip("Where added ingredient visuals are parented. Leave empty to use the pot itself.")]
    [SerializeField] private Transform contentsAnchor;

    [SerializeField, Range(0.05f, 1f)] private float visualScale = 0.35f;

    [Header("Cooking")]
    [Tooltip("Seconds of stirring needed to finish the soup.")]
    [SerializeField, Range(0.5f, 10f)] private float stirSeconds = 3f;

    [Tooltip("Simmer lost per second when E is released.")]
    [SerializeField, Range(0f, 2f)] private float drainRate = 0.35f;

    [Tooltip("How close the player must be to dump the pot with Q.")]
    [SerializeField, Range(0.5f, 6f)] private float dumpRange = 2.5f;

    [Header("Audio")]
    [SerializeField] private AudioClip stirSound;
    [SerializeField] private AudioClip doneSound;

    private Interactable interactable;
    private PlayerInventory inventory;
    private AudioSource audioSource;

    private readonly List<string> contents = new List<string>();
    private readonly List<GameObject> contentVisuals = new List<GameObject>();

    private PotRecipe matchedRecipe;
    private bool invalidMixture;
    private bool warnedMissingPrefab;
    private float progress;
    private bool wasStirring;

    public bool ShowProgress { get { return matchedRecipe != null; } }
    public float Progress01 { get { return Mathf.Clamp01(progress); } }

    private void Awake()
    {
        interactable = GetComponent<Interactable>();
        interactable.Carryable = false;
        interactable.Interacted += OnInteract;

        if (doneSound == null) doneSound = Resources.Load<AudioClip>("Audio_SFX/OvenDoneCooking");

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null && (stirSound != null || doneSound != null))
        {
            audioSource = gameObject.AddComponent<AudioSource>();
        }
        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0f;
        }

        RefreshPrompt(false);
    }

    private void OnDestroy()
    {
        if (interactable != null) interactable.Interacted -= OnInteract;
        if (audioSource != null) audioSource.Stop();
        ClearVisuals();
    }

    private void Update()
    {
        if (GameSession.Ended) return;

        if (inventory == null) inventory = FindAnyObjectByType<PlayerInventory>();

        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        // Q near the pot dumps it. PlayerInventory also asks BlocksDrop so the
        // normal hotbar drop is suppressed while standing here.
        if (!RecipeBookUI.IsOpen && kb.qKey.wasPressedThisFrame && inventory != null && BlocksDrop(inventory.transform.position))
        {
            DumpPot();
            return;
        }

        bool stirring = !RecipeBookUI.IsOpen && matchedRecipe != null && kb.eKey.isPressed;

        if (matchedRecipe != null)
        {
            if (stirring)
            {
                if (!wasStirring) Play(stirSound);
                progress = Mathf.Min(1f, progress + Time.deltaTime / Mathf.Max(0.1f, stirSeconds));
                if (progress >= 1f)
                {
                    FinishCooking();
                    return;
                }
            }
            else if (progress > 0f)
            {
                progress = Mathf.Max(0f, progress - drainRate * Time.deltaTime);
            }
        }

        wasStirring = stirring;
        RefreshPrompt(stirring);
    }

    private void OnInteract(GameObject interactorObject)
    {
        if (invalidMixture || matchedRecipe != null) return;

        PlayerInventory playerInventory = interactorObject != null
            ? interactorObject.GetComponent<PlayerInventory>()
            : null;
        if (playerInventory == null) return;

        Transform selected = playerInventory.SelectedItem;
        if (selected == null) return;

        string itemName = CleanName(selected.name);
        if (string.IsNullOrEmpty(itemName)) return;

        Dictionary<string, int> proposed = CountNames(contents);
        AddCount(proposed, itemName);

        // The item is only accepted if the pot could still become at least one
        // known recipe. Extra/wrong items invalidate the mixture.
        bool stillPossible = false;
        if (recipes != null)
        {
            for (int i = 0; i < recipes.Length; i++)
            {
                if (IsSubSet(proposed, CountNames(recipes[i].ingredientNames)))
                {
                    stillPossible = true;
                    break;
                }
            }
        }

        contents.Add(itemName);
        SpawnVisual(itemName);
        playerInventory.DestroySelected();

        if (!stillPossible)
        {
            invalidMixture = true;
            matchedRecipe = null;
            progress = 0f;
            RefreshPrompt(false);
            return;
        }

        UpdateMatch();
    }

    private void UpdateMatch()
    {
        matchedRecipe = null;
        progress = 0f;
        warnedMissingPrefab = false;

        Dictionary<string, int> potCounts = CountNames(contents);
        if (recipes != null)
        {
            for (int i = 0; i < recipes.Length; i++)
            {
                if (SameCounts(potCounts, CountNames(recipes[i].ingredientNames)))
                {
                    matchedRecipe = recipes[i];
                    break;
                }
            }
        }

        RefreshPrompt(false);
    }

    private void FinishCooking()
    {
        PotRecipe recipe = matchedRecipe;
        if (recipe.resultPrefab == null)
        {
            if (!warnedMissingPrefab)
            {
                Debug.LogWarning("StewPotStation: assign a Result Prefab for '" + recipe.recipeName +
                                 "' in the Inspector.", this);
                warnedMissingPrefab = true;
            }
            progress = 1f;
            RefreshPrompt(false);
            return;
        }

        // Preserve the prefab's authored orientation instead of forcing upright.
        GameObject soup = Instantiate(recipe.resultPrefab, transform.position + Vector3.up * 0.35f, recipe.resultPrefab.transform.rotation);
        soup.name = CleanName(recipe.resultPrefab.name);

        Interactable itemInteractable = soup.GetComponent<Interactable>();
        if (itemInteractable == null) itemInteractable = soup.AddComponent<Interactable>();
        itemInteractable.Carryable = true;
        itemInteractable.Prompt = "Take " + DisplayName(soup.name);

        if (inventory != null && !inventory.TryAdd(soup.transform) && itemInteractable != null)
        {
            itemInteractable.Prompt = "Take " + DisplayName(soup.name);
        }

        if (audioSource != null) audioSource.Stop();
        Play(doneSound);
        ClearPot();
    }

    private void DumpPot()
    {
        ClearPot();
    }

    private void ClearPot()
    {
        contents.Clear();
        ClearVisuals();
        matchedRecipe = null;
        invalidMixture = false;
        warnedMissingPrefab = false;
        progress = 0f;
        wasStirring = false;
        if (audioSource != null) audioSource.Stop();
        RefreshPrompt(false);
    }

    private void RefreshPrompt(bool stirring)
    {
        if (interactable == null) return;

        string prompt;
        if (invalidMixture)
        {
            prompt = "[Q] Dump";
        }
        else if (matchedRecipe == null)
        {
            prompt = contents.Count > 0 ? "[E] Add Ingredients\n[Q] Dump" : "Add Ingredients";
        }
        else if (warnedMissingPrefab && progress >= 1f)
        {
            prompt = "Assign Result Prefab - " + matchedRecipe.recipeName + "\n[Q] Dump";
        }
        else
        {
            prompt = stirring
                ? "[E] Stirring " + matchedRecipe.recipeName + "\n[Q] Dump"
                : "[E] Hold E to Make " + matchedRecipe.recipeName + "\n[Q] Dump";
        }

        if (interactable.Prompt != prompt) interactable.Prompt = prompt;
    }

    private void Play(AudioClip clip)
    {
        if (clip != null && audioSource != null) audioSource.PlayOneShot(clip, 0.8f);
    }

    // ---- Ingredient visuals ----------------------------------------------

    private void SpawnVisual(string itemName)
    {
        GameObject prefab = Resources.Load<GameObject>(string.IsNullOrEmpty(resourceFolder)
            ? itemName
            : resourceFolder + "/" + itemName);
        if (prefab == null) return;

        Transform parent = contentsAnchor != null ? contentsAnchor : transform;
        GameObject visual = Instantiate(prefab, parent);
        visual.name = itemName + "_PotVisual";

        Interactable visualInteractable = visual.GetComponent<Interactable>();
        if (visualInteractable != null)
        {
            visualInteractable.enabled = false;
            Destroy(visualInteractable);
        }

        visual.transform.localPosition = new Vector3(
            UnityEngine.Random.Range(-0.12f, 0.12f),
            0.05f + contents.Count * 0.025f,
            UnityEngine.Random.Range(-0.12f, 0.12f));
        visual.transform.localRotation = prefab.transform.localRotation * Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
        visual.transform.localScale = Vector3.one * visualScale;

        contentVisuals.Add(visual);
    }

    private void ClearVisuals()
    {
        for (int i = 0; i < contentVisuals.Count; i++)
        {
            if (contentVisuals[i] != null) Destroy(contentVisuals[i]);
        }
        contentVisuals.Clear();
    }

    // ---- Recipe matching --------------------------------------------------

    private static Dictionary<string, int> CountNames(IEnumerable<string> names)
    {
        Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (names == null) return counts;

        foreach (string name in names)
        {
            if (string.IsNullOrEmpty(name)) continue;
            AddCount(counts, CleanName(name));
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

    public bool BlocksDrop(Vector3 playerPosition)
    {
        if (!isActiveAndEnabled) return false;
        Vector3 point = interactable != null ? interactable.DetectionPosition : transform.position;
        return Vector3.Distance(playerPosition, point) <= dumpRange;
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
    private sealed class PotRecipe
    {
        public string recipeName;
        public string[] ingredientNames;
        public GameObject resultPrefab;

        public PotRecipe(string recipeName, string[] ingredientNames)
        {
            this.recipeName = recipeName;
            this.ingredientNames = ingredientNames;
            resultPrefab = null;
        }
    }
}
