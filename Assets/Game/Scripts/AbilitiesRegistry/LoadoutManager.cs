using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class LoadoutManager : MonoBehaviour
{
    public static LoadoutManager I { get; private set; }

    [SerializeField] private int maxSlots = 3;

    public List<AbilityId> selectedAbilities = new List<AbilityId>();

    public event Action OnLoadoutChanged;

    private void Awake()
    {
        if (I != null && I != this)
        {
            Destroy(gameObject);
            return;
        }

        I = this;
        RemoveDisabledAbilities();
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDestroy()
    {
        if (I == this)
            SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void Start()
    {
        if (SceneManager.GetActiveScene().name == "Menu")
        {
            EnsureGrappleSelector();
            EnsureHollowSelector();
            EnsureVoidSelector();
            EnsureBullseyeSelector();
            EnsureChargeSelector();
            EnsureSliceSelector();
            EnsureBaseSelector();
            EnsureSpiderSelector();
            DisableUnavailableSelectors();
            EnsureAbilityInformationUI();
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "Menu")
            return;

        EnsureGrappleSelector();
        EnsureHollowSelector();
        EnsureVoidSelector();
        EnsureBullseyeSelector();
        EnsureChargeSelector();
        EnsureSliceSelector();
        EnsureBaseSelector();
        EnsureSpiderSelector();
        DisableUnavailableSelectors();
        EnsureAbilityInformationUI();
    }

    public static AbilityInformationUI EnsureAbilityInformationUI()
    {
        GameObject abilitiesMenu = GameObject.Find("AbilitiesMenu");
        if (abilitiesMenu == null)
        {
            Transform[] transforms = Resources.FindObjectsOfTypeAll<Transform>();
            foreach (Transform candidate in transforms)
            {
                if (candidate != null && candidate.name == "AbilitiesMenu" && candidate.gameObject.scene.IsValid())
                {
                    abilitiesMenu = candidate.gameObject;
                    break;
                }
            }
        }
        if (abilitiesMenu == null)
            return null;

#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
        if (Application.isPlaying && ColiseumMap.Selected)
        {
            ColiseumLoadoutMenu.Install(abilitiesMenu.transform);
            var oldGuide = abilitiesMenu.GetComponent<AbilityInformationUI>();
            if (oldGuide != null) oldGuide.HideForColiseum();
            return oldGuide;
        }
#endif
        AbilityInformationUI information = abilitiesMenu.GetComponent<AbilityInformationUI>();
        if (information == null)
            information = abilitiesMenu.AddComponent<AbilityInformationUI>();
        information.EnsureBuilt();
        return information;
    }

    public static AbilitiesSelectUI EnsureGrappleSelector()
    {
        AbilitiesSelectUI[] selectors = FindObjectsByType<AbilitiesSelectUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (AbilitiesSelectUI selector in selectors)
        {
            if (selector.AbilityId == AbilityId.Grapple)
                return selector;
        }
        AbilitiesSelectUI teleport = null;
        foreach (AbilitiesSelectUI selector in selectors)
        {
            if (selector.AbilityId == AbilityId.Teleport)
            {
                teleport = selector;
                break;
            }
        }
        if (teleport == null)
            return null;

        AbilitiesSelectUI grapple = Instantiate(teleport, teleport.transform.parent);
        grapple.gameObject.name = "Grapple";
        RectTransform rect = grapple.transform as RectTransform;
        RectTransform teleportRect = teleport.transform as RectTransform;
        if (rect != null && teleportRect != null)
        {
            // The panel has no third column: moving Teleport left overlaps Attract,
            // while moving Grapple right goes off-screen. Keep Teleport unchanged
            // and use the open space immediately above it for Grapple.
            const float verticalAbilitySpacing = 46f;
            Vector2 teleportPosition = teleportRect.anchoredPosition;
            rect.anchoredPosition = teleportPosition + new Vector2(0f, verticalAbilitySpacing);
        }

        grapple.transform.SetAsLastSibling();
        grapple.Configure(AbilityId.Grapple, "Grapple");
        return grapple;
    }

    public static AbilitiesSelectUI EnsureHollowSelector()
    {
        AbilitiesSelectUI[] selectors = FindObjectsByType<AbilitiesSelectUI>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (AbilitiesSelectUI selector in selectors)
        {
            if (selector.AbilityId == AbilityId.Hollow)
                return selector;
        }

        AbilitiesSelectUI template = EnsureGrappleSelector();
        if (template == null)
            return null;

        AbilitiesSelectUI hollow = Instantiate(template, template.transform.parent);
        hollow.gameObject.name = "Hollow";
        RectTransform rect = hollow.transform as RectTransform;
        RectTransform templateRect = template.transform as RectTransform;
        if (rect != null && templateRect != null)
            rect.anchoredPosition = templateRect.anchoredPosition + new Vector2(0f, 46f);

        hollow.transform.SetAsLastSibling();
        hollow.Configure(AbilityId.Hollow, "Hollow");
        return hollow;
    }

    public static AbilitiesSelectUI EnsureVoidSelector()
    {
        AbilitiesSelectUI[] selectors = FindObjectsByType<AbilitiesSelectUI>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (AbilitiesSelectUI selector in selectors)
        {
            if (selector.AbilityId == AbilityId.Void)
                return selector;
        }

        AbilitiesSelectUI template = EnsureHollowSelector();
        if (template == null)
            return null;

        AbilitiesSelectUI voidSelector = Instantiate(template, template.transform.parent);
        voidSelector.gameObject.name = "Void";
        RectTransform rect = voidSelector.transform as RectTransform;
        RectTransform templateRect = template.transform as RectTransform;
        if (rect != null && templateRect != null)
            rect.anchoredPosition = templateRect.anchoredPosition + new Vector2(0f, 46f);

        voidSelector.transform.SetAsLastSibling();
        voidSelector.Configure(AbilityId.Void, "Void");
        return voidSelector;
    }

    public static AbilitiesSelectUI EnsureBullseyeSelector()
    {
        AbilitiesSelectUI[] selectors = FindObjectsByType<AbilitiesSelectUI>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (AbilitiesSelectUI selector in selectors)
            if (selector.AbilityId == AbilityId.Bullseye)
                return selector;

        AbilitiesSelectUI template = EnsureVoidSelector();
        if (template == null)
            return null;
        AbilitiesSelectUI bullseye = Instantiate(template, template.transform.parent);
        bullseye.gameObject.name = "Bullseye";
        RectTransform rect = bullseye.transform as RectTransform;
        RectTransform templateRect = template.transform as RectTransform;
        if (rect != null && templateRect != null)
            rect.anchoredPosition = templateRect.anchoredPosition + new Vector2(0f, 46f);
        bullseye.transform.SetAsLastSibling();
        bullseye.Configure(AbilityId.Bullseye, "Bullseye");
        return bullseye;
    }

    public static AbilitiesSelectUI EnsureChargeSelector()
    {
        AbilitiesSelectUI[] selectors = FindObjectsByType<AbilitiesSelectUI>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (AbilitiesSelectUI selector in selectors)
            if (selector.AbilityId == AbilityId.Charge)
                return selector;

        AbilitiesSelectUI template = EnsureBullseyeSelector();
        if (template == null)
            return null;
        AbilitiesSelectUI charge = Instantiate(template, template.transform.parent);
        charge.gameObject.name = "Charge";
        RectTransform rect = charge.transform as RectTransform;
        RectTransform templateRect = template.transform as RectTransform;
        if (rect != null && templateRect != null)
            rect.anchoredPosition = templateRect.anchoredPosition + new Vector2(0f, 46f);
        charge.transform.SetAsLastSibling();
        charge.Configure(AbilityId.Charge, "Charge");
        return charge;
    }

    [ContextMenu("Ensure Charge Ability Button")]
    private void EnsureChargeAbilityButtonInEditor()
    {
        EnsureChargeSelector();
    }

    public static AbilitiesSelectUI EnsureSliceSelector()
    {
        AbilitiesSelectUI[] selectors = FindObjectsByType<AbilitiesSelectUI>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (AbilitiesSelectUI selector in selectors)
            if (selector.AbilityId == AbilityId.Slice)
                return selector;
        AbilitiesSelectUI template = EnsureChargeSelector();
        if (template == null) return null;
        AbilitiesSelectUI slice = Instantiate(template, template.transform.parent);
        slice.gameObject.name = "Slice";
        if (slice.transform is RectTransform rect)
            rect.anchoredPosition = new Vector2(-45f, 9.53674f);
        slice.transform.SetAsLastSibling();
        slice.Configure(AbilityId.Slice, "Slice");
        return slice;
    }

    [ContextMenu("Ensure Slice Ability Button")]
    private void EnsureSliceAbilityButtonInEditor()
    {
        EnsureSliceSelector();
    }

    public static AbilitiesSelectUI EnsureBaseSelector()
    {
        AbilitiesSelectUI[] selectors = FindObjectsByType<AbilitiesSelectUI>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (AbilitiesSelectUI selector in selectors)
            if (selector.AbilityId == AbilityId.Base)
                return selector;
        AbilitiesSelectUI template = EnsureSliceSelector();
        if (template == null) return null;
        AbilitiesSelectUI baseSelector = Instantiate(template, template.transform.parent);
        baseSelector.gameObject.name = "Base";
        RectTransform rect = baseSelector.transform as RectTransform;
        RectTransform templateRect = template.transform as RectTransform;
        if (rect != null && templateRect != null)
            rect.anchoredPosition = templateRect.anchoredPosition + new Vector2(0f, 46f);
        baseSelector.transform.SetAsLastSibling();
        // Display name is "BASE"; EZLayouts' grid re-flows every ability card by discovery,
        // so the anchored position above only matters before that first layout pass runs.
        baseSelector.Configure(AbilityId.Base, "Base");
        return baseSelector;
    }

    [ContextMenu("Ensure Base Ability Button")]
    private void EnsureBaseAbilityButtonInEditor()
    {
        EnsureBaseSelector();
    }

    public static AbilitiesSelectUI EnsureSpiderSelector()
    {
        AbilitiesSelectUI[] selectors = FindObjectsByType<AbilitiesSelectUI>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (AbilitiesSelectUI selector in selectors)
            if (selector.AbilityId == AbilityId.Spider)
                return selector;

        AbilitiesSelectUI template = EnsureBaseSelector();
        if (template == null)
            return null;

        AbilitiesSelectUI spider = Instantiate(template, template.transform.parent);
        spider.gameObject.name = "Spider";
        RectTransform rect = spider.transform as RectTransform;
        RectTransform templateRect = template.transform as RectTransform;
        if (rect != null && templateRect != null)
            rect.anchoredPosition = templateRect.anchoredPosition + new Vector2(0f, 46f);
        spider.transform.SetAsLastSibling();
        spider.Configure(AbilityId.Spider, "Spider");
        return spider;
    }

    [ContextMenu("Ensure Spider Ability Button")]
    private void EnsureSpiderAbilityButtonInEditor()
    {
        EnsureSpiderSelector();
    }

    private static void DisableUnavailableSelectors()
    {
        AbilitiesSelectUI[] selectors = FindObjectsByType<AbilitiesSelectUI>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (AbilitiesSelectUI selector in selectors)
        {
            if (selector != null && !IsSelectable(selector.AbilityId))
                selector.gameObject.SetActive(false);
        }
    }

    public static bool IsBaseMove(AbilityId id) =>
        id == AbilityId.Dash || id == AbilityId.Grapple || id == AbilityId.Slice;

    public static bool IsSelectable(AbilityId id) => IsAbilityEnabled(id) &&
        (!ColiseumMap.Selected || !IsBaseMove(id));

    public static bool IsAbilityEnabled(AbilityId id)
    {
        if (ColiseumMap.Selected)
        {
            if (id == AbilityId.Bullseye || id == AbilityId.Spider || id == AbilityId.RepelThrow) return false;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD || BOUNDARY_ALIEN_METROPOLIS) && !BOUNDARY_LEGACY_STADIUM && !BOUNDARY_LEGACY_METROPOLIS
            if (id == AbilityId.Echo || ColiseumCosmicAbility.IsField(id)) return true;
#endif
        }
        return (uint)id <= (uint)AbilityId.Spider && id != AbilityId.Slide;
    }

    public AbilityId[] GetSelectedAbilities()
    {
        if (ColiseumMap.Selected)
            return ColiseumSelection.ToArray();
        RemoveDisabledAbilities();
        return selectedAbilities.ToArray();
    }

    private List<AbilityId> coliseumSelection;
    private List<AbilityId> ColiseumSelection => coliseumSelection ??= selectedAbilities.FindAll(IsSelectable);
    private List<AbilityId> ActiveSelection => ColiseumMap.Selected ? ColiseumSelection : selectedAbilities;

    private void RemoveDisabledAbilities()
    {
        if (!ColiseumMap.Selected) selectedAbilities.RemoveAll(id => !IsAbilityEnabled(id));
    }

    public bool IsSelected(AbilityId id)
    {
        return IsSelectable(id) && ActiveSelection.Contains(id);
    }

    public void Toggle(AbilityId id)
    {
        if (!IsSelectable(id))
            return;

        var selected = ActiveSelection;
        if (selected.Contains(id))
        {
            selected.Remove(id);
            OnLoadoutChanged?.Invoke();
            return;
        }

        if (selected.Count >= maxSlots)
        {
            selected.RemoveAt(0); // FIFO remove oldest
        }

        selected.Add(id);
        OnLoadoutChanged?.Invoke();
    }

    public void Clear()
    {
        ActiveSelection.Clear();
        OnLoadoutChanged?.Invoke();
    }
}
