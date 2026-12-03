using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Minimal controller for a manually designed recipe panel with category pages.
///
/// Put this on an always-active object, assign the recipe panel, then add one
/// Recipe Page per category button/page: Chopping, Frying, Burger, Oven, Stew.
/// Clicking a category button opens that page; clicking the already-open
/// category keeps it visible. The first open shows the empty panel root, and
/// that empty state counts as the last page until a category is chosen. Tab
/// and the recipe button both reopen whatever was last shown.
/// </summary>
public class RecipeBookUI : MonoBehaviour
{
    [Serializable]
    public sealed class RecipePage
    {
        [Tooltip("Editor-only label, e.g. 'Chopping'.")]
        public string label;

        [Tooltip("Right-side button that opens this page.")]
        public Button button;

        [Tooltip("Left-side button shown while this page is active. Leave empty to keep only the right button.")]
        public Button activeButton;

        [Tooltip("Child page GameObject inside the recipe panel.")]
        public GameObject pageRoot;
    }

    [Tooltip("Recipe panel GameObject to show/hide.")]
    [SerializeField] private GameObject panelRoot;

    [Tooltip("Category buttons/pages, in any order.")]
    [SerializeField] private RecipePage[] pages = Array.Empty<RecipePage>();

    [Tooltip("Optional master button that opens/closes the last used page.")]
    [SerializeField] private Button toggleButton;

    [Tooltip("Keyboard key used to toggle the recipe panel.")]
    [SerializeField] private Key toggleKey = Key.Tab;

    // -1 means the empty panel root is the last shown state.
    private int currentPageIndex = -1;
    private int lastPageIndex = -1;
    private UnityAction[] buttonListeners;
    private UnityAction[] activeButtonListeners;

    // The instruction page is added at runtime and uses the same right/left
    // button swap as every other category.
    private int instructionPageIndex = -1;

    // Runtime layer that keeps the right-side buttons outside the instruction
    // panel and above the category pages. Without this, the active page panel
    // can cover the Instruction object that currently contains those buttons.
    private GameObject categoryButtonLayer;

    /// <summary>True while the recipe panel is visible.</summary>
    public static bool IsOpen { get; private set; }

    /// <summary>Index of the visible page, or -1 when closed / empty root shown.</summary>
    public int CurrentPageIndex { get { return currentPageIndex; } }

    private void Awake()
    {
        // Find duplicated "(1)" buttons before wiring listeners so those
        // buttons also work when clicked on an open page.
        ResolveActiveButtons();
        EnsureInstructionPage();

        // First open lands on the instruction page, like any other category.
        lastPageIndex = instructionPageIndex;

        if (toggleButton != null) toggleButton.onClick.AddListener(Toggle);

        buttonListeners = new UnityAction[PageCount];
        activeButtonListeners = new UnityAction[PageCount];
        for (int i = 0; i < PageCount; i++)
        {
            RecipePage page = pages[i];
            if (page == null) continue;

            int index = i;
            if (page.button != null)
            {
                buttonListeners[i] = () => OnCategoryClicked(index);
                page.button.onClick.AddListener(buttonListeners[i]);
            }

            if (page.activeButton != null)
            {
                activeButtonListeners[i] = () => OnCategoryClicked(index);
                page.activeButton.onClick.AddListener(activeButtonListeners[i]);
            }
        }

        EnsureCategoryButtonLayer();

        if (panelRoot != null) panelRoot.SetActive(false);
        SetAllPagesActive(false);
        RefreshCategoryButtons();
    }

    private void OnDestroy()
    {
        if (toggleButton != null) toggleButton.onClick.RemoveListener(Toggle);

        if (buttonListeners != null)
        {
            for (int i = 0; i < buttonListeners.Length; i++)
            {
                if (pages[i] != null && pages[i].button != null && buttonListeners[i] != null)
                {
                    pages[i].button.onClick.RemoveListener(buttonListeners[i]);
                }
            }
        }

        if (activeButtonListeners != null)
        {
            for (int i = 0; i < activeButtonListeners.Length; i++)
            {
                if (pages[i] != null && pages[i].activeButton != null && activeButtonListeners[i] != null)
                {
                    pages[i].activeButton.onClick.RemoveListener(activeButtonListeners[i]);
                }
            }
        }

        if (IsOpen) IsOpen = false;
        if (categoryButtonLayer != null) Destroy(categoryButtonLayer);
    }

    private void Update()
    {
        if (GameSession.Ended)
        {
            if (IsOpen) Close();
            return;
        }

        Keyboard kb = Keyboard.current;
        if (kb != null && kb[toggleKey].wasPressedThisFrame) Toggle();
    }

    /// <summary>Tab/recipe button behavior: close if open, otherwise reopen the
    /// last shown state (empty root or a category page).</summary>
    public void Toggle()
    {
        if (IsOpen)
        {
            Close();
            return;
        }

        if (lastPageIndex < 0) OpenPanelRootOnly();
        else OpenPage(lastPageIndex);
    }

    /// <summary>Shows the instruction page, or the bare panel root when no
    /// instruction buttons were found.</summary>
    public void OpenPanelRootOnly()
    {
        if (panelRoot == null)
        {
            Debug.LogWarning("RecipeBookUI: assign Panel Root before opening the recipe book.", this);
            return;
        }

        if (instructionPageIndex >= 0 && instructionPageIndex < PageCount)
        {
            OpenPage(instructionPageIndex);
            return;
        }

        lastPageIndex = -1;
        IsOpen = true;
        currentPageIndex = -1;

        SetAllPagesActive(false);
        if (!panelRoot.activeSelf) panelRoot.SetActive(true);
        RefreshCategoryButtons();
    }

    /// <summary>Opens a category page. Clicking the already-open category just
    /// keeps that page visible; Tab or the master button closes the panel.</summary>
    public void OpenCategory(int index)
    {
        if (IsOpen && currentPageIndex == index) return;
        OpenPage(index);
    }

    /// <summary>Opens the panel on the requested page and hides the others.</summary>
    public void OpenPage(int index)
    {
        if (panelRoot == null)
        {
            Debug.LogWarning("RecipeBookUI: assign Panel Root before opening the recipe book.", this);
            return;
        }

        if (PageCount == 0)
        {
            Debug.LogWarning("RecipeBookUI: add at least one Recipe Page.", this);
            return;
        }

        index = Mathf.Clamp(index, 0, PageCount - 1);

        IsOpen = true;
        currentPageIndex = index;
        lastPageIndex = index;

        if (!panelRoot.activeSelf) panelRoot.SetActive(true);

        for (int i = 0; i < PageCount; i++)
        {
            RecipePage page = pages[i];
            if (page == null || page.pageRoot == null) continue;
            page.pageRoot.SetActive(i == index);
        }

        RefreshCategoryButtons();
    }

    public void Close()
    {
        IsOpen = false;
        currentPageIndex = -1;

        SetAllPagesActive(false);
        if (panelRoot != null && panelRoot.activeSelf) panelRoot.SetActive(false);
        RefreshCategoryButtons();
    }

    private void SetAllPagesActive(bool active)
    {
        if (pages == null) return;

        for (int i = 0; i < pages.Length; i++)
        {
            if (pages[i] != null && pages[i].pageRoot != null)
            {
                pages[i].pageRoot.SetActive(active);
            }
        }
    }

    private void OnCategoryClicked(int index)
    {
        OpenCategory(index);
    }

    /// <summary>
    /// Falls back to the matching "(1)" button inside each page when Active Button
    /// was not assigned, e.g. BurgerBttn -> BurgerBttn (1).
    /// </summary>
    private void ResolveActiveButtons()
    {
        if (pages == null) return;

        for (int i = 0; i < pages.Length; i++)
        {
            RecipePage page = pages[i];
            if (page == null || page.activeButton != null) continue;
            if (page.button == null || page.pageRoot == null) continue;

            string rightName = page.button.gameObject.name;
            Button[] candidates = page.pageRoot.GetComponentsInChildren<Button>(true);
            for (int j = 0; j < candidates.Length; j++)
            {
                Button candidate = candidates[j];
                string candidateName = candidate.gameObject.name;

                if (string.Equals(candidateName, rightName + " (1)", StringComparison.Ordinal)
                    || string.Equals(candidateName, rightName, StringComparison.Ordinal)
                    || candidateName.StartsWith(rightName, StringComparison.Ordinal))
                {
                    page.activeButton = candidate;
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Adds the instruction panel as a normal runtime page using the two
    /// instruction buttons found by name. After this, it uses the exact same
    /// right-button/left-button swap as every other page.
    /// </summary>
    private void EnsureInstructionPage()
    {
        if (panelRoot == null) return;

        for (int i = 0; i < PageCount; i++)
        {
            RecipePage existing = pages[i];
            if (existing != null && existing.pageRoot == panelRoot
                && string.Equals(existing.label, "Instruction", StringComparison.OrdinalIgnoreCase))
            {
                instructionPageIndex = i;
                return;
            }
        }

        Button right = null;
        Button left = null;

        Canvas canvas = panelRoot.GetComponentInParent<Canvas>();
        Button[] buttons = canvas != null
            ? canvas.GetComponentsInChildren<Button>(true)
            : FindObjectsByType<Button>(FindObjectsInactive.Include);

        for (int i = 0; i < buttons.Length; i++)
        {
            Button button = buttons[i];
            if (button == null) continue;

            string name = button.gameObject.name;
            bool isInstructionName = name.StartsWith("Intruct", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("Instruction", StringComparison.OrdinalIgnoreCase);
            if (!isInstructionName) continue;

            bool isLeft = name.Contains("(1)");
            if (isLeft && left == null) left = button;
            if (!isLeft && right == null) right = button;
        }

        if (right == null && left == null) return;

        RecipePage[] expanded = new RecipePage[PageCount + 1];
        Array.Copy(pages, expanded, PageCount);
        expanded[PageCount] = new RecipePage
        {
            label = "Instruction",
            button = right,
            activeButton = left,
            pageRoot = panelRoot,
        };
        pages = expanded;
        instructionPageIndex = expanded.Length - 1;
    }

    /// <summary>
    /// Moves right-side category/instruction buttons into a top Canvas layer so
    /// they are not covered by category page panels. Left buttons stay inside
    /// their page roots, so they are hidden on the instruction page by default.
    /// </summary>
    private void EnsureCategoryButtonLayer()
    {
        if (pages == null || panelRoot == null) return;

        Canvas canvas = panelRoot.GetComponentInParent<Canvas>();
        Transform parent = canvas != null ? canvas.transform : panelRoot.transform.parent;
        if (parent == null) return;

        if (categoryButtonLayer == null)
        {
            categoryButtonLayer = new GameObject("Recipe Category Buttons", typeof(RectTransform));
            RectTransform layerRect = categoryButtonLayer.GetComponent<RectTransform>();
            layerRect.SetParent(parent, false);
            layerRect.anchorMin = Vector2.zero;
            layerRect.anchorMax = Vector2.one;
            layerRect.offsetMin = Vector2.zero;
            layerRect.offsetMax = Vector2.zero;
        }

        RectTransform layer = categoryButtonLayer.GetComponent<RectTransform>();
        layer.SetAsLastSibling();

        for (int i = 0; i < pages.Length; i++)
        {
            RecipePage page = pages[i];
            if (page == null) continue;

            if (page.button != null && page.button.transform.IsChildOf(panelRoot.transform))
            {
                page.button.transform.SetParent(layer, true);
            }
        }

    }

    /// <summary>
    /// Every page, including Instruction, uses the same swap: the active page's
    /// right button hides and its left button shows; other right buttons stay.
    /// Closed: all buttons hidden.
    /// </summary>
    private void RefreshCategoryButtons()
    {
        bool showLayer = IsOpen && panelRoot != null;
        if (categoryButtonLayer != null && categoryButtonLayer.activeSelf != showLayer)
        {
            categoryButtonLayer.SetActive(showLayer);
        }

        if (pages == null) return;

        for (int i = 0; i < pages.Length; i++)
        {
            RecipePage page = pages[i];
            if (page == null) continue;

            bool isActivePage = IsOpen && currentPageIndex == i;
            bool hasActiveButton = page.activeButton != null;

            bool showLeft = isActivePage;
            bool showRight = IsOpen && (!isActivePage || !hasActiveButton);

            SetButtonVisible(page.button, showRight);
            SetButtonVisible(page.activeButton, showLeft);
        }

    }

    private static void SetButtonVisible(Button button, bool visible)
    {
        if (button == null) return;

        GameObject buttonObject = button.gameObject;
        if (buttonObject != null && buttonObject.activeSelf != visible)
        {
            buttonObject.SetActive(visible);
        }
    }

    private int PageCount { get { return pages == null ? 0 : pages.Length; } }
}
