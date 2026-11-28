using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Timing-bar cooking QTE for a frying pan.
///
/// Attach alongside an Interactable on the pan. Keep Carryable OFF.
/// Press E with a raw item selected to put it in the pan. A marker then sweeps
/// left/right along a track with a target square in the middle. Left click
/// anywhere on screen while the marker is inside the target to add a hit.
/// Filling the required
/// hits cooks the item; a miss at zero hits burns it immediately, and a miss
/// with progress removes one hit.
///
/// Results are assigned directly in the Inspector so prefabs outside Resources
/// (e.g. KloWorks French Fries) work without path strings.
/// </summary>
[RequireComponent(typeof(Interactable))]
public class FryingPanStation : MonoBehaviour, IProgressPrompt
{
    private const float TrackWidth = 360f;

    [Header("Recipes")]
    [SerializeField] private PanRecipe[] recipes =
    {
        new PanRecipe("food_ingredient_burger_uncooked", "food_ingredient_burger_cooked", "food_ingredient_burger_trash", 3),
        new PanRecipe("food_ingredient_fries", "food_ingredient_french_fries", "food_ingredient_burnt_fries", 3),
    };

    [Tooltip("Resources folder used when a recipe has no direct prefab assigned.")]
    [SerializeField] private string resourceFolder = "KayKitRestaurant";

    [Header("Timing")]
    [Tooltip("How fast the marker travels across the track, in track widths per second.")]
    [SerializeField, Range(0.2f, 4f)] private float markerSpeed = 1.1f;

    [Tooltip("Half-width of the target square, as a fraction of the track. 0.09 = 18% total width.")]
    [SerializeField, Range(0.02f, 0.4f)] private float targetHalfWidth = 0.09f;

    [Header("Audio")]
    [SerializeField] private AudioClip startSound;
    [SerializeField] private AudioClip successSound;
    [SerializeField] private AudioClip burnSound;

    private Interactable interactable;
    private PlayerInventory inventory;
    private AudioSource audioSource;

    private PanRecipe activeRecipe;
    private bool cooking;
    private int hits;
    private float marker;
    private int direction = 1;

    private GameObject uiRoot;
    private RectTransform markerRect;
    private Sprite uiSprite;
    private Texture2D uiTexture;

    public bool ShowProgress { get { return cooking; } }

    public float Progress01
    {
        get
        {
            int required = Mathf.Max(1, activeRecipe.requiredHits);
            return Mathf.Clamp01(hits / (float)required);
        }
    }

    private void Awake()
    {
        interactable = GetComponent<Interactable>();
        interactable.Carryable = false;
        interactable.Interacted += OnInteract;

        if (startSound == null) startSound = Resources.Load<AudioClip>("Audio_SFX/OvenCooking");
        if (successSound == null) successSound = Resources.Load<AudioClip>("Audio_SFX/OvenDoneCooking");
        if (burnSound == null) burnSound = Resources.Load<AudioClip>("Audio_SFX/BurntMeat");

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null && (startSound != null || successSound != null || burnSound != null))
        {
            audioSource = gameObject.AddComponent<AudioSource>();
        }
        if (audioSource != null)
        {
            audioSource.playOnAwake = false;
            audioSource.loop = false;
            audioSource.spatialBlend = 0f;
        }

        markerSpeed = Mathf.Max(0.2f, markerSpeed);
        targetHalfWidth = Mathf.Clamp(targetHalfWidth, 0.02f, 0.4f);
    }

    private void OnDestroy()
    {
        if (interactable != null) interactable.Interacted -= OnInteract;
        if (audioSource != null) audioSource.Stop();
        DestroyUi();
    }

    private void Update()
    {
        if (GameSession.Ended) return;

        if (inventory == null) inventory = FindAnyObjectByType<PlayerInventory>();

        if (!cooking)
        {
            Transform selected = inventory != null ? inventory.SelectedItem : null;
            PanRecipe match = FindRecipe(selected);
            SetPrompt(!string.IsNullOrEmpty(match.sourceName)
                ? "Fry " + DisplayName(match.sourceName)
                : "Nothing to Fry");
            return;
        }

        // Move the marker and bounce at both ends of the track.
        marker += direction * markerSpeed * Time.deltaTime;
        if (marker >= 1f)
        {
            marker = 1f;
            direction = -1;
        }
        else if (marker <= 0f)
        {
            marker = 0f;
            direction = 1;
        }

        // The QTE stays visible for its whole duration, and clicks are accepted
        // anywhere - only the marker's position decides a hit or a miss.
        if (uiRoot != null && !uiRoot.activeSelf) uiRoot.SetActive(true);
        if (markerRect != null)
        {
            markerRect.anchoredPosition = new Vector2((marker - 0.5f) * TrackWidth, 0f);
        }

        SetPrompt("Fry " + DisplayName(activeRecipe.sourceName) + " (" + hits + "/" +
                  Mathf.Max(1, activeRecipe.requiredHits) + ") - CLICK!");

        // Clicking the recipe button/cards must not count as a QTE click.
        if (RecipeBookUI.IsOpen) return;

        Mouse mouse = Mouse.current;
        if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;

        EvaluateClick();
    }

    private void OnInteract(GameObject interactorObject)
    {
        if (cooking) return;

        PlayerInventory playerInventory = interactorObject != null
            ? interactorObject.GetComponent<PlayerInventory>()
            : null;
        if (playerInventory == null) return;

        Transform selected = playerInventory.SelectedItem;
        PanRecipe match = FindRecipe(selected);
        if (string.IsNullOrEmpty(match.sourceName)) return;

        inventory = playerInventory;
        activeRecipe = match;
        cooking = true;
        hits = 0;
        marker = 0f;
        direction = 1;

        playerInventory.DestroySelected();
        BuildUi();
        Play(startSound);
    }

    private void EvaluateClick()
    {
        bool inTarget = Mathf.Abs(marker - 0.5f) <= targetHalfWidth;

        if (inTarget)
        {
            int required = Mathf.Max(1, activeRecipe.requiredHits);
            hits = Mathf.Min(required, hits + 1);
            if (hits >= required)
            {
                Finish(false);
            }
            return;
        }

        // A miss with no progress burns immediately; otherwise lose one hit.
        if (hits == 0)
        {
            Finish(true);
        }
        else
        {
            hits--;
        }
    }

    private void Finish(bool burnt)
    {
        GameObject prefab = burnt
            ? ResolvePrefab(activeRecipe.burntPrefab, activeRecipe.burntName)
            : ResolvePrefab(activeRecipe.resultPrefab, activeRecipe.resultName);

        if (prefab == null)
        {
            Debug.LogWarning("FryingPanStation: no " + (burnt ? "burnt" : "cooked") +
                             " prefab assigned for this recipe.", this);
        }
        else
        {
            // Preserve the prefab's authored orientation (e.g. pizza lies flat).
            GameObject result = Instantiate(prefab, transform.position + Vector3.up * 0.25f, prefab.transform.rotation);
            string resultName = burnt ? activeRecipe.burntName : activeRecipe.resultName;
            if (string.IsNullOrEmpty(resultName)) resultName = CleanName(prefab.name);
            result.name = CleanName(resultName);

            Interactable itemInteractable = result.GetComponent<Interactable>();
            if (itemInteractable == null) itemInteractable = result.AddComponent<Interactable>();
            itemInteractable.Carryable = true;
            itemInteractable.Prompt = "Take " + DisplayName(resultName);

            if (inventory != null && !inventory.ReplaceSelected(result.transform))
            {
                Destroy(result);
            }
        }

        // OvenCooking is a long sizzle clip played with PlayOneShot, so it must
        // be stopped explicitly when the QTE ends or it keeps playing.
        if (audioSource != null) audioSource.Stop();
        Play(burnt ? burnSound : successSound);
        cooking = false;
        hits = 0;
        activeRecipe = default(PanRecipe);
        DestroyUi();
    }

    private PanRecipe FindRecipe(Transform item)
    {
        if (item == null) return default(PanRecipe);

        string source = CleanName(item.name);
        for (int i = 0; i < recipes.Length; i++)
        {
            PanRecipe recipe = recipes[i];
            if (string.IsNullOrEmpty(recipe.sourceName)) continue;
            if (string.Equals(CleanName(recipe.sourceName), source, StringComparison.OrdinalIgnoreCase))
            {
                return recipe;
            }
        }
        return default(PanRecipe);
    }

    private GameObject ResolvePrefab(GameObject direct, string resourceName)
    {
        if (direct != null) return direct;
        if (string.IsNullOrEmpty(resourceName)) return null;
        return Resources.Load<GameObject>(string.IsNullOrEmpty(resourceFolder)
            ? resourceName
            : resourceFolder + "/" + resourceName);
    }

    private void SetPrompt(string text)
    {
        if (interactable != null && interactable.Prompt != text) interactable.Prompt = text;
    }

    private void Play(AudioClip clip)
    {
        if (clip != null && audioSource != null) audioSource.PlayOneShot(clip, 0.8f);
    }

    // ---- QTE UI ----------------------------------------------------------

    private void BuildUi()
    {
        DestroyUi();

        uiRoot = new GameObject("FryingPanQte");
        Canvas canvas = uiRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1002;

        CanvasScaler scaler = uiRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        uiTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        uiTexture.SetPixel(0, 0, Color.white);
        uiTexture.Apply();
        uiSprite = Sprite.Create(uiTexture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f));

        GameObject trackObject = new GameObject("Track");
        trackObject.transform.SetParent(uiRoot.transform, false);
        RectTransform trackRect = trackObject.AddComponent<RectTransform>();
        trackRect.anchorMin = new Vector2(0.5f, 0f);
        trackRect.anchorMax = new Vector2(0.5f, 0f);
        trackRect.pivot = new Vector2(0.5f, 0.5f);
        trackRect.anchoredPosition = new Vector2(0f, 268f);
        trackRect.sizeDelta = new Vector2(TrackWidth, 8f);
        Image track = trackObject.AddComponent<Image>();
        track.sprite = uiSprite;
        track.color = new Color(0f, 0f, 0f, 0.8f);
        track.raycastTarget = false;

        GameObject targetObject = new GameObject("Target");
        targetObject.transform.SetParent(trackObject.transform, false);
        RectTransform targetRect = targetObject.AddComponent<RectTransform>();
        targetRect.anchorMin = new Vector2(0.5f, 0.5f);
        targetRect.anchorMax = new Vector2(0.5f, 0.5f);
        targetRect.pivot = new Vector2(0.5f, 0.5f);
        targetRect.anchoredPosition = Vector2.zero;
        targetRect.sizeDelta = new Vector2(targetHalfWidth * 2f * TrackWidth, 30f);
        Image target = targetObject.AddComponent<Image>();
        target.sprite = uiSprite;
        target.color = new Color(0.25f, 0.9f, 0.35f, 0.55f);
        target.raycastTarget = false;

        GameObject markerObject = new GameObject("Marker");
        markerObject.transform.SetParent(trackObject.transform, false);
        markerRect = markerObject.AddComponent<RectTransform>();
        markerRect.anchorMin = new Vector2(0.5f, 0.5f);
        markerRect.anchorMax = new Vector2(0.5f, 0.5f);
        markerRect.pivot = new Vector2(0.5f, 0.5f);
        markerRect.anchoredPosition = new Vector2(-TrackWidth * 0.5f, 0f);
        markerRect.sizeDelta = new Vector2(5f, 36f);
        Image markerImage = markerObject.AddComponent<Image>();
        markerImage.sprite = uiSprite;
        markerImage.color = new Color(1f, 0.75f, 0.2f, 1f);
        markerImage.raycastTarget = false;

        uiRoot.SetActive(true);
    }

    private void DestroyUi()
    {
        if (uiRoot != null)
        {
            Destroy(uiRoot);
            uiRoot = null;
        }
        markerRect = null;
        if (uiSprite != null)
        {
            Destroy(uiSprite);
            uiSprite = null;
        }
        if (uiTexture != null)
        {
            Destroy(uiTexture);
            uiTexture = null;
        }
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
    private struct PanRecipe
    {
        public string sourceName;
        public string resultName;
        public GameObject resultPrefab;
        public string burntName;
        public GameObject burntPrefab;
        [Min(1)] public int requiredHits;

        public PanRecipe(string sourceName, string resultName, string burntName, int requiredHits)
        {
            this.sourceName = sourceName;
            this.resultName = resultName;
            this.burntName = burntName;
            this.requiredHits = Mathf.Max(1, requiredHits);
            this.resultPrefab = null;
            this.burntPrefab = null;
        }
    }
}
