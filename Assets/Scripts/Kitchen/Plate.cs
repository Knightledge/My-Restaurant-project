using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Minimal plate assembly component.
///
/// Keep Interactable Carryable ON. The plate can be carried, dropped on a
/// counter, then looked at:
///   LMB - add the selected hotbar item to the plate
///   RMB - assemble a matching recipe, or remove the last ingredient
///
/// Burger assembles immediately on RMB. Cooking dishes such as Pizza and Meat
/// Pie are not assembled here - the oven reads Plate.Ingredients directly.
/// </summary>
[RequireComponent(typeof(Interactable))]
public class Plate : MonoBehaviour, IProgressPrompt
{
    [Header("Assembly Recipes")]
    [SerializeField] private AssemblyRecipe[] recipes =
    {
        // Only Burger is assembled here. Pizza and Meat Pie are handled by
        // OvenStation, which reads this plate's Ingredients directly.
        new AssemblyRecipe("Burger", new[]
        {
            "food_ingredient_bun",
            "food_ingredient_burger_cooked",
            "food_ingredient_cheese_chopped",
            "food_ingredient_lettuce_chopped",
        }, "food_burger", false),
    };

    [Tooltip("Resources folder for ingredient visuals and Resources-based result prefabs.")]
    [SerializeField] private string resourceFolder = "KayKitRestaurant";

    [Tooltip("Where ingredient visuals are parented. Leave empty to use the plate itself.")]
    [SerializeField] private Transform contentsAnchor;

    [SerializeField, Range(0.05f, 1f)] private float visualScale = 0.4f;

    [Header("Hold-F Assembly")]
    [Tooltip("Seconds F must be held to assemble a matching Burger.")]
    [SerializeField, Range(0.5f, 5f)] private float assembleHoldSeconds = 1.5f;

    [Tooltip("Progress lost per second when F is released.")]
    [SerializeField, Range(0f, 2f)] private float assembleDrainRate = 0.5f;

    private Interactable interactable;
    private PlayerInventory inventory;
    private PlayerInteractor interactor;

    private readonly List<string> ingredients = new List<string>();
    private readonly List<GameObject> visuals = new List<GameObject>();

    private AssemblyRecipe matchedAssembly;
    private float assembleProgress;
    private bool holdingF;

    public IReadOnlyList<string> Ingredients { get { return ingredients; } }

    public bool ShowProgress { get { return matchedAssembly != null && (assembleProgress > 0f || holdingF); } }
    public float Progress01 { get { return Mathf.Clamp01(assembleProgress); } }

    private void Awake()
    {
        interactable = GetComponent<Interactable>();

        // Icon rendering clones the plate after stripping Interactable, so the
        // clone's Plate.Awake can run with no Interactable present. Do nothing in
        // that case instead of throwing and aborting Play Mode.
        if (interactable == null) return;

        interactable.Carryable = true;
        interactable.ShowInteractionKey = false; // prompt contains its own controls
        RefreshPrompt();
    }

    private void OnEnable()
    {
        // The plate is disabled while carried in a non-selected hotbar slot.
        // Refresh when it becomes active again so a dropped/selected plate shows
        // the LMB/RMB controls instead of the dispenser's "Take Plate" prompt.
        if (interactable != null) RefreshPrompt();
    }

    private void Update()
    {
        if (GameSession.Ended) return;

        if (inventory == null) inventory = FindAnyObjectByType<PlayerInventory>();
        if (interactor == null) interactor = FindAnyObjectByType<PlayerInteractor>();

        // PlayerInteractor skips carryable objects when the hotbar is full. A
        // plate in the world still needs its LMB/RMB actions in that state, so
        // temporarily make it non-carryable until adding an ingredient frees a
        // slot. E pickup is already unavailable while the hotbar is full.
        if (inventory != null && interactable != null)
        {
            bool canPickUp = !inventory.IsFull;
            if (interactable.Carryable != canPickUp) interactable.Carryable = canPickUp;
        }

        // The plate has to be in the world and looked at - while carried it is
        // a child of the player, so PlayerInteractor never targets it.
        bool targeted = interactor != null
            && ReferenceEquals(interactor.CurrentTarget, interactable)
            && !PointerOverUi();

        matchedAssembly = targeted ? FindAssemblyRecipe() : null;
        if (matchedAssembly == null) assembleProgress = 0f;

        Keyboard kb = Keyboard.current;
        holdingF = targeted && !RecipeBookUI.IsOpen && matchedAssembly != null && kb != null && kb.fKey.isPressed;

        if (holdingF)
        {
            assembleProgress = Mathf.Min(1f,
                assembleProgress + Time.deltaTime / Mathf.Max(0.1f, assembleHoldSeconds));

            if (assembleProgress >= 1f)
            {
                AssemblyRecipe recipe = matchedAssembly;
                matchedAssembly = null;
                assembleProgress = 0f;
                holdingF = false;
                SpawnResult(recipe);
                return;
            }
        }
        else if (assembleProgress > 0f)
        {
            assembleProgress = Mathf.Max(0f, assembleProgress - assembleDrainRate * Time.deltaTime);
        }

        // Refreshed every frame so the prompt stays in sync with the contents.
        RefreshPrompt();

        if (!targeted || RecipeBookUI.IsOpen) return;

        Mouse mouse = Mouse.current;
        if (mouse == null) return;

        if (mouse.leftButton.wasPressedThisFrame)
        {
            AddIngredient();
        }
        else if (mouse.rightButton.wasPressedThisFrame)
        {
            RemoveLastIngredient();
        }
    }

    private void OnDestroy()
    {
        ClearVisuals();
    }

    private void AddIngredient()
    {
        if (inventory == null) return;

        Transform selected = inventory.SelectedItem;
        if (selected == null) return;

        string itemName = CleanName(selected.name);
        if (string.IsNullOrEmpty(itemName)) return;

        ingredients.Add(itemName);
        SpawnVisual(itemName);
        inventory.DestroySelected();
        RefreshPrompt();
    }

    /// <summary>RMB only takes the last ingredient back off now. Burger
    /// assembly is the hold-F action handled in Update().</summary>
    private void RemoveLastIngredient()
    {
        if (ingredients.Count > 0)
        {
            ingredients.RemoveAt(ingredients.Count - 1);
            RemoveLastVisual();
        }
        RefreshPrompt();
    }

    /// <summary>Returns the non-cooking recipe whose ingredients exactly match
    /// what is currently on the plate.</summary>
    private AssemblyRecipe FindAssemblyRecipe()
    {
        if (recipes == null) return null;

        Dictionary<string, int> counts = CountNames(ingredients);
        for (int i = 0; i < recipes.Length; i++)
        {
            AssemblyRecipe recipe = recipes[i];

            // Cooking dishes are never assembled here. OvenStation reads
            // Ingredients directly, so old serialized entries are skipped.
            if (recipe.requiresCooking) continue;

            if (SameCounts(counts, CountNames(recipe.ingredientNames))) return recipe;
        }
        return null;
    }

    private void SpawnResult(AssemblyRecipe recipe)
    {
        GameObject prefab = recipe.resultPrefab != null
            ? recipe.resultPrefab
            : Resources.Load<GameObject>(string.IsNullOrEmpty(resourceFolder)
                ? recipe.resultResourceName
                : resourceFolder + "/" + recipe.resultResourceName);

        Vector3 position = transform.position + Vector3.up * 0.25f;
        if (prefab != null)
        {
            // Preserve the prefab's authored orientation (e.g. pizza lies flat).
            GameObject result = Instantiate(prefab, position, prefab.transform.rotation);
            result.name = CleanName(prefab.name);

            Interactable itemInteractable = result.GetComponent<Interactable>();
            if (itemInteractable == null) itemInteractable = result.AddComponent<Interactable>();
            itemInteractable.Carryable = true;
            itemInteractable.Prompt = "Take " + DisplayName(result.name);
        }
        else
        {
            Debug.LogWarning("Plate: could not load result prefab '" + recipe.resultResourceName +
                             "' from Resources/" + resourceFolder + ".", this);
        }

        // The plate is consumed; the finished dish is left in its place.
        Destroy(gameObject);
    }

    private void SpawnVisual(string itemName)
    {
        GameObject prefab = Resources.Load<GameObject>(string.IsNullOrEmpty(resourceFolder)
            ? itemName
            : resourceFolder + "/" + itemName);
        if (prefab == null) return;

        Transform parent = contentsAnchor != null ? contentsAnchor : transform;
        GameObject visual = Instantiate(prefab, parent);
        visual.name = itemName + "_PlateVisual";

        Interactable visualInteractable = visual.GetComponent<Interactable>();
        if (visualInteractable != null)
        {
            visualInteractable.enabled = false;
            Destroy(visualInteractable);
        }

        visual.transform.localPosition = new Vector3(
            UnityEngine.Random.Range(-0.1f, 0.1f),
            0.08f + ingredients.Count * 0.025f,
            UnityEngine.Random.Range(-0.1f, 0.1f));
        visual.transform.localRotation = prefab.transform.localRotation * Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
        visual.transform.localScale = Vector3.one * visualScale;

        visuals.Add(visual);
    }

    private void RemoveLastVisual()
    {
        if (visuals.Count == 0) return;
        int last = visuals.Count - 1;
        if (visuals[last] != null) Destroy(visuals[last]);
        visuals.RemoveAt(last);
    }

    private void ClearVisuals()
    {
        for (int i = 0; i < visuals.Count; i++)
        {
            if (visuals[i] != null) Destroy(visuals[i]);
        }
        visuals.Clear();
    }

    private void RefreshPrompt()
    {
        if (interactable == null) return;

        string bottom = ingredients.Count > 0
            ? "LMB Add / RMB Remove (" + ingredients.Count + ")"
            : "LMB Add Ingredient";

        // Top line only appears when the plate exactly matches the Burger
        // recipe. PlayerInteractor lays out multi-line prompts with the first
        // line above the second.
        string prompt = matchedAssembly != null
            ? "Hold F to Assemble Burger\n" + bottom
            : bottom;

        if (interactable.Prompt != prompt) interactable.Prompt = prompt;
    }

    private static bool PointerOverUi()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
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
    private sealed class AssemblyRecipe
    {
        public string displayName;
        public string[] ingredientNames;
        public string resultResourceName;
        public GameObject resultPrefab;
        public bool requiresCooking;

        public AssemblyRecipe(string displayName, string[] ingredientNames, string resultResourceName, bool requiresCooking)
        {
            this.displayName = displayName;
            this.ingredientNames = ingredientNames;
            this.resultResourceName = resultResourceName;
            this.resultPrefab = null;
            this.requiresCooking = requiresCooking;
        }
    }
}
