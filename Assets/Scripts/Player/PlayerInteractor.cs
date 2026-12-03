using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Interaction prompt for the player: while the closest Interactable is within
/// Interaction Range AND the player is facing it (within Facing Angle), a small
/// dark bar at the bottom center of the screen shows its prompt
/// ("[E] Take Ingredient"); pressing the key runs it.
///
/// Attach to the player (the dog - same GameObject as MovementController).
/// The prompt UI builds itself at runtime, so there is nothing to set up in
/// the scene; it is a screen-space overlay, so it also stays visible through
/// camera switching. Assign your own UI Text to Custom Prompt Text instead if
/// you would rather design the prompt yourself.
/// </summary>
public class PlayerInteractor : MonoBehaviour
{
    [Tooltip("Key pressed to interact.")]
    [SerializeField] private Key interactionKey = Key.E;

    [Tooltip("How close the player must be to an Interactable (metres).")]
    [SerializeField] private float interactionRange = 2.5f;

    [Tooltip("How directly the player must FACE an interactable for the prompt to show: max angle between the dog's forward direction and the item, left/right only. 0 = dead ahead only, 90 = anything in front of the dog, 180 = any direction. Tunable during Play.")]
    [SerializeField] private float facingAngle = 60f;

    [Tooltip("Optional: write the prompt into your own UI Text. Leave empty to auto-build a simple bottom-bar prompt.")]
    [SerializeField] private Text customPromptText;

    private Text promptText;
    private GameObject promptObject;    // what gets shown/hidden
    private GameObject builtPromptRoot; // set only when we built the UI ourselves
    private GameObject builtProgressRoot;
    private GameObject progressBarObject;
    private Image progressFill;
    private Sprite progressSprite;
    private Texture2D progressSpriteTexture;
    private Interactable target;
    private PlayerInventory inventory;  // optional - the carry system

    /// <summary>Interactable currently shown to the player, or null. Used by
    /// station QTEs that need to know when the player is looking at them.</summary>
    public Interactable CurrentTarget { get { return target; } }

    private void Awake()
    {
        if (customPromptText != null)
        {
            promptText = customPromptText;
            promptObject = customPromptText.gameObject;
        }
        else
        {
            BuildPromptUi();
        }

        inventory = GetComponent<PlayerInventory>();
        if (inventory == null)
        {
            Debug.LogWarning("PlayerInteractor: No PlayerInventory on the player - carryable items are consumed on pickup instead of carried. Add a PlayerInventory component to carry up to 3 items.", this);
        }

        // Built even when Custom Prompt Text is assigned: progress is a separate
        // overlay so it works with both built-in and custom prompt bars.
        BuildProgressUi();
    }

    private void Update()
    {
        if (GameSession.Ended || RecipeBookUI.IsOpen)
        {
            target = null;
            if (promptObject != null && promptObject.activeSelf) promptObject.SetActive(false);
            if (progressBarObject != null && progressBarObject.activeSelf) progressBarObject.SetActive(false);
            return;
        }

        // Track the closest interactable in range; toggle the bar only when
        // the target changes. ReferenceEquals (not Unity's !=) on purpose:
        // Unity's operators treat a DESTROYED object as equal to null, so after
        // taking an item its dead reference would compare "equal" to the empty
        // search result and the prompt would never hide.
        Interactable newTarget = FindTarget();
        if (!ReferenceEquals(newTarget, target))
        {
            target = newTarget;
        }

        // Hide the prompt entirely when a station has nothing to say. Otherwise
        // show the station's text; the key prefix is decided below.
        bool showPrompt = target != null && !string.IsNullOrEmpty(target.Prompt);
        if (promptObject != null && promptObject.activeSelf != showPrompt)
        {
            promptObject.SetActive(showPrompt);
        }

        // The text is rebuilt every frame while visible, so it can react to
        // the inventory filling up without the target changing.
        bool pickup = showPrompt && target != null && target.Carryable && inventory != null;
        if (showPrompt && promptText != null)
        {
            if (pickup && inventory.IsFull)
            {
                promptText.text = "Inventory Full (" + inventory.Count + "/" + inventory.Capacity + ")";
            }
            else if (!target.ShowInteractionKey || target.Prompt.IndexOf('\n') >= 0 || HasKeyTag(target.Prompt))
            {
                // Multi-line prompts, objects that opt out (e.g. a plate), and
                // prompts that already name their own key (e.g. "[Q] Dump")
                // carry their own controls, so don't prefix them with [E].
                promptText.text = target.Prompt;
            }
            else
            {
                promptText.text = "[" + interactionKey + "] " + target.Prompt;
            }
        }

        IProgressPrompt progress = FindProgressProvider(target);
        bool showProgress = progress != null && progress.ShowProgress;
        if (progressBarObject != null && progressBarObject.activeSelf != showProgress)
        {
            progressBarObject.SetActive(showProgress);
        }
        if (showProgress && progressFill != null)
        {
            progressFill.fillAmount = Mathf.Clamp01(progress.Progress01);
        }

        Keyboard kb = Keyboard.current;
        if (target == null || kb == null) return;

        if (kb[interactionKey].wasPressedThisFrame)
        {
            if (pickup)
            {
                if (inventory.IsFull) return;         // the prompt already says so

                target.Interact(gameObject);          // e.g. the belt releases the item
                                                      // A carryable can consume the press by
                                                      // turning Carryable off (e.g. loading a tray).
                if (target != null && target.Carryable)
                {
                    inventory.TryAdd(target.transform); // ...and onto the carry stack it goes
                }
            }
            else
            {
                target.Interact(gameObject);          // fixed objects (stove, door, ...)
                if (target.Carryable)
                {
                    Destroy(target.gameObject);       // no inventory: consumed on pickup
                }
            }
        }
    }

    /// <summary>Best interactable within range that the player is facing.
    /// Higher Priority wins; ties keep the old carryable-first, then closest
    /// behaviour. When the inventory is full, fixed stations can still be used.</summary>
    private Interactable FindTarget()
    {
        Interactable best = null;
        float bestSqr = interactionRange * interactionRange;
        int bestPriority = int.MinValue;
        bool bestCarryable = false;
        Vector3 playerPosition = transform.position;

        bool preferCarryable = inventory == null || !inventory.IsFull;

        // Facing is a left/right check only - height differences (belt items
        // below the dog's pivot) don't count against it. Computed per frame so
        // Facing Angle tweaks in the Inspector apply live during Play.
        float facingCos = Mathf.Cos(Mathf.Clamp(facingAngle, 0f, 180f) * Mathf.Deg2Rad);
        Vector3 facing = transform.forward;
        facing.y = 0f;
        facing.Normalize();

        IReadOnlyList<Interactable> registry = Interactable.Registry;
        for (int i = 0; i < registry.Count; i++)
        {
            Interactable candidate = registry[i];
            if (candidate == null) continue; // destroyed since registering

            // Never target things this player is carrying (they ride as
            // children of the player, e.g. the inventory stack).
            if (candidate.transform.IsChildOf(transform)) continue;

            Vector3 toCandidate = candidate.DetectionPosition - playerPosition;
            float sqrDistance = toCandidate.sqrMagnitude;
            if (sqrDistance > interactionRange * interactionRange) continue;

            // Skip anything the player isn't facing.
            Vector3 flat = new Vector3(toCandidate.x, 0f, toCandidate.z);
            if (flat.sqrMagnitude > 0.0001f
                && Vector3.Dot(facing, flat.normalized) < facingCos)
            {
                continue;
            }
            // (flat ~ zero means the item is directly under the player - can't
            // be "not facing" it, so it passes.)

            bool carryable = candidate.Carryable;
            if (carryable && !preferCarryable) continue;

            int priority = candidate.Priority;
            bool better = false;

            if (best == null)
            {
                better = true;
            }
            else if (priority > bestPriority)
            {
                better = true;
            }
            else if (priority == bestPriority)
            {
                if (preferCarryable && carryable != bestCarryable)
                {
                    better = carryable;
                }
                else if (carryable == bestCarryable && sqrDistance < bestSqr)
                {
                    better = true;
                }
            }

            if (better)
            {
                best = candidate;
                bestSqr = sqrDistance;
                bestPriority = priority;
                bestCarryable = carryable;
            }
        }

        return best;
    }

    /// <summary>Returns the first component on the targeted interactable that
    /// wants a progress bar, or null. Interfaces are checked through MonoBehaviour
    /// so this works regardless of which component implements them.</summary>
    private static IProgressPrompt FindProgressProvider(Interactable target)
    {
        if (target == null) return null;

        MonoBehaviour[] behaviours = target.GetComponents<MonoBehaviour>();
        for (int i = 0; i < behaviours.Length; i++)
        {
            IProgressPrompt progress = behaviours[i] as IProgressPrompt;
            if (progress != null) return progress;
        }
        return null;
    }

    /// <summary>True when the prompt already names its own control key, e.g.
    /// "[Q] Dump". Those prompts must not get the automatic "[E] " prefix.
    /// </summary>
    private static bool HasKeyTag(string prompt)
    {
        if (string.IsNullOrEmpty(prompt)) return false;

        int open = prompt.IndexOf('[');
        while (open >= 0)
        {
            if (prompt.IndexOf(']', open + 1) > open) return true;
            open = prompt.IndexOf('[', open + 1);
        }
        return false;
    }

    private void BuildProgressUi()
    {
        builtProgressRoot = new GameObject("InteractionProgress");
        Canvas canvas = builtProgressRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1001;

        CanvasScaler scaler = builtProgressRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // A Filled Image needs an actual Sprite. Without one Unity draws a full
        // rect and ignores fillAmount, which makes the bar look stuck.
        progressSpriteTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        progressSpriteTexture.SetPixel(0, 0, Color.white);
        progressSpriteTexture.Apply();
        progressSprite = Sprite.Create(progressSpriteTexture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f));

        progressBarObject = new GameObject("ProgressBar");
        progressBarObject.transform.SetParent(builtProgressRoot.transform, false);

        RectTransform barRect = progressBarObject.AddComponent<RectTransform>();
        barRect.anchorMin = new Vector2(0.5f, 0f);
        barRect.anchorMax = new Vector2(0.5f, 0f);
        barRect.pivot = new Vector2(0.5f, 0f);
        barRect.anchoredPosition = new Vector2(0f, 202f); // just above the prompt bar
        barRect.sizeDelta = new Vector2(300f, 18f);

        Image background = progressBarObject.AddComponent<Image>();
        background.sprite = progressSprite;
        background.color = new Color(0f, 0f, 0f, 0.75f);
        background.raycastTarget = false;

        GameObject fillObject = new GameObject("Fill");
        fillObject.transform.SetParent(progressBarObject.transform, false);

        RectTransform fillRect = fillObject.AddComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = new Vector2(4f, 4f);
        fillRect.offsetMax = new Vector2(-4f, -4f);

        progressFill = fillObject.AddComponent<Image>();
        progressFill.sprite = progressSprite;
        progressFill.color = new Color(1f, 0.72f, 0.2f, 1f);
        progressFill.raycastTarget = false;
        progressFill.type = Image.Type.Filled;
        progressFill.fillMethod = Image.FillMethod.Horizontal;
        progressFill.fillOrigin = (int)Image.OriginHorizontal.Left;
        progressFill.fillAmount = 0f;

        progressBarObject.SetActive(false);
    }

    private void BuildPromptUi()
    {
        // Screen-space overlay canvas above everything else.
        builtPromptRoot = new GameObject("InteractionPrompt");
        Canvas canvas = builtPromptRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;

        CanvasScaler scaler = builtPromptRoot.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // Dark bar anchored bottom-center; the layout group sizes it to the text.
        GameObject panelObject = new GameObject("Panel");
        panelObject.transform.SetParent(builtPromptRoot.transform, false);
        Image panel = panelObject.AddComponent<Image>();
        panel.color = new Color(0f, 0f, 0f, 0.55f);
        panel.raycastTarget = false;

        RectTransform panelRect = panelObject.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 0f);
        panelRect.anchorMax = new Vector2(0.5f, 0f);
        panelRect.pivot = new Vector2(0.5f, 0f);
        panelRect.anchoredPosition = new Vector2(0f, 136f); // above the hotbar

        HorizontalLayoutGroup layout = panelObject.AddComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.padding = new RectOffset(28, 28, 14, 14);
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = panelObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        GameObject textObject = new GameObject("Text");
        textObject.transform.SetParent(panelObject.transform, false);
        promptText = textObject.AddComponent<Text>();
        promptText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        promptText.fontSize = 30;
        promptText.color = Color.white;
        promptText.alignment = TextAnchor.MiddleCenter;
        promptText.horizontalOverflow = HorizontalWrapMode.Overflow;
        promptText.verticalOverflow = VerticalWrapMode.Overflow;
        promptText.raycastTarget = false;

        promptObject = builtPromptRoot;
        promptObject.SetActive(false); // hidden until a target is in range
    }

    private void OnDestroy()
    {
        // Only clean up what we created; a custom prompt belongs to the scene.
        if (builtPromptRoot != null)
        {
            Destroy(builtPromptRoot);
        }
        if (builtProgressRoot != null)
        {
            Destroy(builtProgressRoot);
        }
        if (progressSprite != null)
        {
            Destroy(progressSprite);
        }
        if (progressSpriteTexture != null)
        {
            Destroy(progressSpriteTexture);
        }
    }
}
