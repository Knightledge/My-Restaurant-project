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

        [Tooltip("Button that opens this page. Can sit on the right side of the screen.")]
        public Button button;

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
    private UnityAction[] pageListeners;

    /// <summary>True while the recipe panel is visible.</summary>
    public static bool IsOpen { get; private set; }

    /// <summary>Index of the visible page, or -1 when closed / empty root shown.</summary>
    public int CurrentPageIndex { get { return currentPageIndex; } }

    private void Awake()
    {
        lastPageIndex = -1;

        if (toggleButton != null) toggleButton.onClick.AddListener(Toggle);

        pageListeners = new UnityAction[PageCount];
        for (int i = 0; i < PageCount; i++)
        {
            if (pages[i] != null && pages[i].button != null)
            {
                int index = i;
                pageListeners[i] = () => OnCategoryClicked(index);
                pages[i].button.onClick.AddListener(pageListeners[i]);
            }
        }

        if (panelRoot != null) panelRoot.SetActive(false);
        SetAllPagesActive(false);
    }

    private void OnDestroy()
    {
        if (toggleButton != null) toggleButton.onClick.RemoveListener(Toggle);

        if (pageListeners != null)
        {
            for (int i = 0; i < pageListeners.Length; i++)
            {
                if (pages[i] != null && pages[i].button != null && pageListeners[i] != null)
                {
                    pages[i].button.onClick.RemoveListener(pageListeners[i]);
                }
            }
        }

        if (IsOpen) IsOpen = false;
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

    /// <summary>Shows the panel with no category page selected.</summary>
    public void OpenPanelRootOnly()
    {
        if (panelRoot == null)
        {
            Debug.LogWarning("RecipeBookUI: assign Panel Root before opening the recipe book.", this);
            return;
        }

        lastPageIndex = -1;
        IsOpen = true;
        currentPageIndex = -1;

        SetAllPagesActive(false);
        if (!panelRoot.activeSelf) panelRoot.SetActive(true);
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
    }

    public void Close()
    {
        IsOpen = false;
        currentPageIndex = -1;

        SetAllPagesActive(false);
        if (panelRoot != null && panelRoot.activeSelf) panelRoot.SetActive(false);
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

    private int PageCount { get { return pages == null ? 0 : pages.Length; } }
}
