using UnityEngine.UI;
using System;
using System.Collections.Generic;
using UnityEngine;

public static class ControlLayoutSettings
{
    public const float JumpBaseSize = 280f;
    public const float AbilityBaseSize = 175f;
    public const string CancelControlId = "Cancel";
    public const float CancelBaseSize = 100f;
    public const float CancelHeightRatio = 0.56f;
    public const string CrosshairControlId = "Crosshair";
    public const float CrosshairBaseSize = 42f;
    public const float DefaultCameraSensitivity = 20f;
    public const float MinimumCameraSensitivity = 5f;
    public const float MaximumCameraSensitivity = 50f;
    public const float DefaultCameraFieldOfView = 80f;
    public const float MinimumCameraFieldOfView = 60f;
    public const float MaximumCameraFieldOfView = 110f;
    private const float DefaultAbilityScale = 1.10f;

    private const string PreferenceKey = "settings.mobileControlLayout.v1";
    private const string SensitivityPreferenceKey = "settings.cameraSensitivity";
    private const string FieldOfViewPreferenceKey = "settings.cameraFieldOfView";
    private const string CameraDepthTuningVersionKey = "settings.cameraDepthTuning.v1";
    private static float cachedCameraSensitivity = float.NaN;
    private static float cachedCameraFieldOfView = float.NaN;

    public static bool HasSavedLayout => PlayerPrefs.HasKey(PreferenceKey);

    private static float SafeAspect
    {
        get
        {
            Rect safe = SafeAreaFitter.SimulatedSafeArea ?? Screen.safeArea;
            return safe.width / Mathf.Max(1f, safe.height);
        }
    }

    // A compact landscape viewport needs extra room to the left of Move for Dash.
    private static float DefaultMoveX => SafeAspect < 1.55f ? .14f : .12f;

    [Serializable]
    public class ControlEntry
    {
        public string id;
        public float x;
        public float y;
        public float scale;

        public ControlEntry(string id, float x, float y, float scale = 1f)
        {
            this.id = id;
            this.x = x;
            this.y = y;
            this.scale = scale;
        }

        public ControlEntry Copy()
        {
            return new ControlEntry(id, x, y, scale);
        }
    }

    [Serializable]
    public class LayoutData
    {
        public float cameraSensitivity = DefaultCameraSensitivity;
        public float cameraFieldOfView = DefaultCameraFieldOfView;
        public List<ControlEntry> controls = new List<ControlEntry>();

        // Earlier layouts only stored joystick-relative previews for the base kit.
        internal bool UsesScreenPositions => Find("Dash") != null;

        public ControlEntry Find(string id)
        {
            return controls.Find(entry => entry.id == id);
        }

        public LayoutData Copy()
        {
            var copy = new LayoutData
            {
                cameraSensitivity = cameraSensitivity,
                cameraFieldOfView = cameraFieldOfView
            };
            foreach (ControlEntry entry in controls)
                copy.controls.Add(entry.Copy());
            return copy;
        }
    }

    public static LayoutData CreateDefault()
    {
        return new LayoutData
        {
            cameraSensitivity = DefaultCameraSensitivity,
            cameraFieldOfView = DefaultCameraFieldOfView,
            controls = new List<ControlEntry>
            {
                ColiseumMap.Selected ? new ControlEntry("Move", DefaultMoveX, .205f) : new ControlEntry("Move", .150f, .266f),
                ColiseumMap.Selected ? new ControlEntry("Jump", 0.89f, 0.55f, 0.66f) : new ControlEntry("Jump", 0.893f, 0.190f),
                ColiseumMap.Selected ? new ControlEntry("A1", 0.65f, 0.345f, DefaultAbilityScale) : new ControlEntry("A1", 0.906f, 0.491f),
                ColiseumMap.Selected ? new ControlEntry("A2", 0.77f, 0.345f, DefaultAbilityScale) : new ControlEntry("A2", 0.760f, 0.407f),
                ColiseumMap.Selected ? new ControlEntry("A3", 0.89f, 0.345f, DefaultAbilityScale) : new ControlEntry("A3", 0.724f, 0.167f),
                new ControlEntry(CancelControlId, 0.906f, 0.735f),
                new ControlEntry(CrosshairControlId, 0.5f, 0.5f)
            }
        };
    }

    public static LayoutData Load()
    {
        if (!PlayerPrefs.HasKey(PreferenceKey))
            return CreateDefault();

        try
        {
            LayoutData data = JsonUtility.FromJson<LayoutData>(PlayerPrefs.GetString(PreferenceKey));
            if (data == null || data.controls == null)
                return CreateDefault();

            MergeMissingDefaults(data);
            data.cameraSensitivity = Mathf.Clamp(
                data.cameraSensitivity,
                MinimumCameraSensitivity,
                MaximumCameraSensitivity);
            data.cameraFieldOfView = NormalizeCameraFieldOfView(data.cameraFieldOfView);
            return data;
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[ControlLayout] Could not load saved controls: {exception.Message}");
            return CreateDefault();
        }
    }

    public static void Save(LayoutData data)
    {
        if (data == null)
            return;

        MergeMissingDefaults(data);
        data.cameraSensitivity = Mathf.Clamp(
            data.cameraSensitivity,
            MinimumCameraSensitivity,
            MaximumCameraSensitivity);
        data.cameraFieldOfView = NormalizeCameraFieldOfView(data.cameraFieldOfView);
        cachedCameraSensitivity = data.cameraSensitivity;
        cachedCameraFieldOfView = data.cameraFieldOfView;
        PlayerPrefs.SetString(PreferenceKey, JsonUtility.ToJson(data));
        PlayerPrefs.SetFloat(SensitivityPreferenceKey, cachedCameraSensitivity);
        PlayerPrefs.SetFloat(FieldOfViewPreferenceKey, cachedCameraFieldOfView);
        PlayerPrefs.Save();
    }

    public static float LoadCameraSensitivity()
    {
        if (!float.IsNaN(cachedCameraSensitivity))
            return cachedCameraSensitivity;

        float savedValue = PlayerPrefs.HasKey(SensitivityPreferenceKey)
            ? PlayerPrefs.GetFloat(SensitivityPreferenceKey)
            : Load().cameraSensitivity;
        cachedCameraSensitivity = Mathf.Clamp(
            savedValue,
            MinimumCameraSensitivity,
            MaximumCameraSensitivity);
        return cachedCameraSensitivity;
    }

    public static float LoadCameraFieldOfView()
    {
        // The original 85-degree default made close hazards look deceptively
        // distant. Migrate only people who were still on that old default;
        // players who deliberately chose another FOV keep their preference.
        if (!PlayerPrefs.HasKey(CameraDepthTuningVersionKey))
        {
            LayoutData layout = Load();
            if (Mathf.Approximately(layout.cameraFieldOfView, 85f))
            {
                layout.cameraFieldOfView = DefaultCameraFieldOfView;
                Save(layout);
            }
            PlayerPrefs.SetInt(CameraDepthTuningVersionKey, 1);
            PlayerPrefs.Save();
        }

        if (!float.IsNaN(cachedCameraFieldOfView))
            return cachedCameraFieldOfView;

        float savedValue = PlayerPrefs.HasKey(FieldOfViewPreferenceKey)
            ? PlayerPrefs.GetFloat(FieldOfViewPreferenceKey)
            : Load().cameraFieldOfView;
        cachedCameraFieldOfView = NormalizeCameraFieldOfView(savedValue);
        return cachedCameraFieldOfView;
    }

    public static float NormalizeCameraFieldOfView(float value)
    {
        // Layout JSON saved before FOV existed deserializes the new float as
        // zero. Treat that as an old save and migrate it to the intended default.
        if (value <= 0f || float.IsNaN(value) || float.IsInfinity(value))
            return DefaultCameraFieldOfView;

        return Mathf.Clamp(value, MinimumCameraFieldOfView, MaximumCameraFieldOfView);
    }

    public static void ApplyToGameCanvas(Canvas canvas)
    {
        if (canvas == null)
            return;

        LayoutData layout = Load();
        Transform buttonRoot = canvas.transform.Find("ButtonBR");

        AdaptLegacyFanLayout(layout);
        ApplyControl(canvas.transform, FindDirectChild(canvas.transform, "Image"), layout.Find("Move"), 175f);
        ApplyControl(canvas.transform, FindRuntimeButton(canvas.transform, buttonRoot, "Button"), layout.Find("Jump"), JumpBaseSize);
        ApplyControl(canvas.transform, FindRuntimeButton(canvas.transform, buttonRoot, "A1"), layout.Find("A1"), AbilityBaseSize);
        ApplyControl(canvas.transform, FindRuntimeButton(canvas.transform, buttonRoot, "A2"), layout.Find("A2"), AbilityBaseSize);
        ApplyControl(canvas.transform, FindRuntimeButton(canvas.transform, buttonRoot, "A3"), layout.Find("A3"), AbilityBaseSize);
        ApplyControl(canvas.transform, canvas.transform.Find("AbilityCancelZone"), layout.Find(CancelControlId), CancelBaseSize);
        ApplyCrosshair(canvas, layout.Find(CrosshairControlId));
        if(ColiseumMap.Selected)
        {
            bool custom = layout.UsesScreenPositions;
            var viewport = ((RectTransform)canvas.transform).rect.size;
            if (custom)
            {
                var move = canvas.transform.Find("Image") as RectTransform;
                var cancel = canvas.transform.Find("AbilityCancelZone") as RectTransform;
                if (move) PlaceInViewport(move, layout.Find("Move"), viewport);
                if (cancel) PlaceInViewport(cancel, layout.Find(CancelControlId), viewport);
            }
            var safe=SafeAreaFitter.SimulatedSafeArea ?? Screen.safeArea;
            float unit = FanUnit(((RectTransform)canvas.transform).rect.height * safe.height / Mathf.Max(1, Screen.height));
            for(int slot=-1;slot<3;slot++)
            {
                var control=FindRuntimeButton(canvas.transform,buttonRoot,slot<0 ? "Button" : "A"+(slot+1)) as RectTransform;
                if(!control) continue;
                var entry = layout.Find(slot < 0 ? "Jump" : "A" + (slot + 1));
                var defaults = DefaultFanEntry(slot);
                var displacement = new Vector2(entry.x - defaults.x, entry.y - defaults.y);
                control.anchorMin = control.anchorMax = SafeScreenAnchor(new Vector2(1f, 0f) + displacement);
                ConfigureFanControl(control, slot, unit, entry.scale / defaults.scale);
                if (custom) PlaceInViewport(control, entry, viewport);
                if (control.GetComponent<Button>()?.targetGraphic is Image plate)
                    plate.enabled = false;
                var arc = control.GetComponentInChildren<ColiseumTouchArc>(true);
                foreach(var graphic in control.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                    graphic.raycastTarget=graphic==arc;
            }
        }
    }

    internal static ControlEntry DefaultFanEntry(int slot)
    {
        if (slot < 0) return new ControlEntry("Jump", .89f, .55f, .66f);
        return new ControlEntry("A" + (slot + 1), .65f + .12f * slot, .345f);
    }

    internal static float FanUnit(float height) => height * .112f;

    internal static Vector2 FanCenter(int slot, float unit, float scale = 1f)
    {
        float angle = (90f + slot * 45f) * Mathf.Deg2Rad;
        // Leave a narrow inset around Jump and keep each enlarged sector concentric.
        Vector2 center = new Vector2(-1.13f, 1.13f) * unit;
        return slot < 0 ? center : center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (1.87f * unit * scale);
    }

    internal static void ConfigureFanControl(RectTransform control, int slot, float unit, float scale)
    {
        control.anchoredPosition = FanCenter(slot, unit, scale);
        float size = unit * scale;
        control.sizeDelta = Vector2.one * size * (slot < 0 ? 1.40f : .95f);
        var arc = control.GetComponentInChildren<ColiseumTouchArc>(true);
        if (!arc)
        {
            var face = new GameObject("Touch surface", typeof(RectTransform), typeof(ColiseumTouchArc));
            face.layer = control.gameObject.layer;
            arc = face.GetComponent<ColiseumTouchArc>();
            face.transform.SetParent(control, false);
            face.transform.SetAsFirstSibling();
        }
        arc.rectTransform.sizeDelta = Vector2.one * size * 5.3f;
        arc.rectTransform.anchoredPosition = (FanCenter(-1, unit) - FanCenter(slot, unit)) * scale;
        arc.inner = slot < 0 ? 0f : 1.18f * size;
        arc.outer = (slot < 0 ? 1.01f : 2.56f) * size;
        arc.angle = 90f + slot * 45f;
        arc.span = slot < 0 ? 360f : 40f;
        arc.color = ColiseumTouchArc.DefaultColor;
        arc.SetVerticesDirty();
    }

    internal static float SafeHeight(float height) =>
        height * (SafeAreaFitter.SimulatedSafeArea ?? Screen.safeArea).height / Mathf.Max(1, Screen.height);

    internal static float ControlDiameter(string id, float height, float fallback)
    {
        float unit = SafeHeight(height) * .1f;
        return id switch
        {
            "Dash" or "Grapple" => BaseControlDiameter(0, unit),
            "Slice" => BaseControlDiameter(2, unit),
            "Grab / Throw" => 1.55f * unit,
            _ => fallback
        };
    }

    internal static void PlaceInViewport(RectTransform control, ControlEntry entry, Vector2 viewport)
    {
        var travel = Travel(control, viewport);
        var anchor = Rect.NormalizedToPoint(travel, new Vector2(entry.x, entry.y));
        control.anchorMin = control.anchorMax = anchor;
        control.anchoredPosition = Vector2.zero;
    }

    // The visible fan sector occupies only part of its large raycast rectangle.
    internal static Rect Travel(RectTransform control, Vector2 viewport)
    {
        Vector2 max = control.rect.size * .5f;
        Vector2 min = -max;
        var arc = control.GetComponentInChildren<ColiseumTouchArc>(true);
        if (arc)
        {
            min = Vector2.one * float.PositiveInfinity;
            max = Vector2.one * float.NegativeInfinity;
            for (int i = 0; i <= 48; i++)
            {
                float angle = (arc.angle + arc.span * (i / 48f - .5f)) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                min = Vector2.Min(min, Vector2.Min(dir * arc.inner, dir * arc.outer));
                max = Vector2.Max(max, Vector2.Max(dir * arc.inner, dir * arc.outer));
            }
            min += arc.rectTransform.anchoredPosition;
            max += arc.rectTransform.anchoredPosition;
        }
        Vector2 lower = -min / viewport;
        Vector2 upper = Vector2.Max(lower, Vector2.one - max / viewport);
        return Rect.MinMaxRect(lower.x, lower.y, upper.x, upper.y);
    }

    internal static Rect StarButtonRect(Rect safe, Vector2 abilityTop, float canvasScale)
    {
        float unit = safe.height * .1f;
        float dpi = Application.isMobilePlatform && Screen.dpi > 0f
            ? Screen.dpi : new Vector2(Screen.width, Screen.height).magnitude / 6f;
        float diameter = Mathf.Max(1.4f * unit, dpi * 9.6f / (25.4f * Mathf.Max(.1f, canvasScale)));
        float radius = diameter * .5f;
        Vector2 center = abilityTop + Vector2.up * (radius + .53f * unit);
        center.x = Mathf.Clamp(center.x, safe.xMin + radius, safe.xMax - radius);
        center.y = Mathf.Clamp(center.y, safe.yMin + radius, safe.yMax - radius);
        return new Rect(center - Vector2.one * radius, Vector2.one * diameter);
    }

    internal static Vector2 BaseControlOffset(int slot, float unit, float moveRadius)
    {
        if (slot < 2)
            return new Vector2((slot == 0 ? -.98f : .98f) * unit, moveRadius + 1.92f * unit);

        // The centered health readout extends beneath Slice on narrower phones.
        return new Vector2(-5.36f, SafeAspect < 1.85f ? 1.72f : 1.12f) * unit;
    }

    // Saved scales stay relative to the original diameters.
    internal static float DefaultBaseControlScale(int slot) => slot < 2 ? 1.15f : 1f;

    internal static float BaseControlDiameter(int slot, float unit) => (slot < 2 ? 1.32f : 1.62f) * unit;

    internal static void AdaptLegacyFanLayout(LayoutData layout)
    {
        if (ColiseumMap.Selected && !layout.UsesScreenPositions)
        {
            // Older installs saved these four default positions even if the player
            // only changed camera sensitivity. Adapt those positions in memory.
            AdaptOriginalControl(layout, "A1", 0.906f, 0.491f, 0.65f, 0.345f);
            AdaptOriginalControl(layout, "A2", 0.760f, 0.407f, 0.77f, 0.345f);
            AdaptOriginalControl(layout, "A3", 0.724f, 0.167f, 0.89f, 0.345f);
            AdaptOriginalControl(layout, "Jump", 0.893f, 0.190f, 0.89f, 0.55f, 0.66f);
            AdaptOriginalControl(layout, "Move", .15f, .266f, DefaultMoveX, .205f);
            for (int slot = 0; slot < 3; slot++)
            {
                var original = DefaultFanEntry(slot);
                var entry = layout.Find(original.id);
                if (entry != null && Mathf.Approximately(entry.scale, 1f) &&
                    Mathf.Approximately(entry.x, original.x) && Mathf.Approximately(entry.y, original.y))
                    entry.scale = DefaultAbilityScale;
            }
        }
    }

    private static void AdaptOriginalControl(LayoutData layout, string id, float oldX, float oldY,
        float x, float y, float scale = 1f)
    {
        var control = layout.Find(id);
        if (control == null || Mathf.Abs(control.x - oldX) > 0.002f ||
            Mathf.Abs(control.y - oldY) > 0.002f) return;
        control.x = x;
        control.y = y;
        control.scale *= scale;
    }

    private static Transform FindRuntimeButton(Transform canvas, Transform buttonRoot, string name)
    {
        // Applying a layout moves controls out of ButtonBR so they use full-
        // screen normalized anchors. Look in both locations so the saved
        // layout can be reapplied after startup systems finish initializing.
        Transform directChild = FindDirectChild(canvas, name);
        return directChild != null ? directChild : buttonRoot != null ? buttonRoot.Find(name) : null;
    }

    private static void ApplyCrosshair(Canvas canvas, ControlEntry entry)
    {
        Transform existing = canvas.transform.Find("Aim Crosshair");
        RectTransform root;
        if (existing != null)
        {
            root = existing as RectTransform;
        }
        else
        {
            GameObject crosshair = new GameObject("Aim Crosshair", typeof(RectTransform));
            crosshair.layer = 5;
            crosshair.transform.SetParent(canvas.transform, false);
            root = (RectTransform)crosshair.transform;
            CreateCrosshairBar(root, "Horizontal", true);
            CreateCrosshairBar(root, "Vertical", false);
        }

        if (root == null)
            return;

        float scale = Mathf.Clamp(entry != null ? entry.scale : 1f, 0.55f, 1.8f);
        float size = CrosshairBaseSize * scale;
        root.anchorMin = Vector2.one * 0.5f;
        root.anchorMax = Vector2.one * 0.5f;
        root.pivot = Vector2.one * 0.5f;
        root.anchoredPosition = Vector2.zero;
        root.localScale = Vector3.one;
        root.sizeDelta = Vector2.one * size;
        SetCrosshairBar(root.Find("Horizontal") as RectTransform, size * 0.72f, size * 0.12f);
        SetCrosshairBar(root.Find("Vertical") as RectTransform, size * 0.12f, size * 0.72f);
        root.SetAsLastSibling();
    }

    private static void CreateCrosshairBar(Transform parent, string name, bool horizontal)
    {
        GameObject bar = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
        bar.layer = 5;
        bar.transform.SetParent(parent, false);
        UnityEngine.UI.Image image = bar.GetComponent<UnityEngine.UI.Image>();
        image.color = Color.white;
        image.raycastTarget = false;
        SetCrosshairBar((RectTransform)bar.transform,
            horizontal ? CrosshairBaseSize * 0.72f : CrosshairBaseSize * 0.12f,
            horizontal ? CrosshairBaseSize * 0.12f : CrosshairBaseSize * 0.72f);
    }

    private static void SetCrosshairBar(RectTransform bar, float width, float height)
    {
        if (bar == null)
            return;
        bar.anchorMin = Vector2.one * 0.5f;
        bar.anchorMax = Vector2.one * 0.5f;
        bar.pivot = Vector2.one * 0.5f;
        bar.anchoredPosition = Vector2.zero;
        bar.sizeDelta = new Vector2(width, height);
    }

    private static Transform FindDirectChild(Transform parent, string childName)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child.name == childName)
                return child;
        }

        return null;
    }

    private static void ApplyControl(Transform canvasTransform, Transform control, ControlEntry entry, float baseSize)
    {
        if (control == null || entry == null || !(control is RectTransform rect))
            return;

        // A normalized anchor makes the saved layout independent of resolution,
        // aspect ratio and the CanvasScaler's current scale factor.
        rect.SetParent(canvasTransform, false);
        Vector2 anchor = new Vector2(Mathf.Clamp01(entry.x), Mathf.Clamp01(entry.y));
        if (ColiseumMap.Selected) anchor = SafeScreenAnchor(anchor);
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.localScale = Vector3.one;
        float size = baseSize * Mathf.Clamp(entry.scale, 0.55f, 1.8f);
        rect.sizeDelta = new Vector2(size, entry.id == CancelControlId ? size * CancelHeightRatio : size);
        rect.SetAsLastSibling();
    }

    internal static Vector2 SafeScreenAnchor(Vector2 anchor)
    {
        var safe = SafeAreaFitter.SimulatedSafeArea ?? Screen.safeArea;
        return new Vector2((safe.x + anchor.x * safe.width) / Mathf.Max(1,Screen.width),
            (safe.y + anchor.y * safe.height) / Mathf.Max(1,Screen.height));
    }

    private static void MergeMissingDefaults(LayoutData data)
    {
        LayoutData defaults = CreateDefault();
        foreach (ControlEntry defaultEntry in defaults.controls)
        {
            ControlEntry entry = data.Find(defaultEntry.id);
            if (entry == null)
            {
                data.controls.Add(defaultEntry.Copy());
                continue;
            }

            entry.x = Mathf.Clamp01(entry.x);
            entry.y = Mathf.Clamp01(entry.y);
            entry.scale = Mathf.Clamp(entry.scale, 0.55f, 1.8f);
            if (entry.id == CrosshairControlId)
            {
                entry.x = 0.5f;
                entry.y = 0.5f;
            }
        }
    }
}

[RequireComponent(typeof(CanvasRenderer))]
public sealed class ColiseumTouchArc : UnityEngine.UI.MaskableGraphic, ICanvasRaycastFilter
{
    private int pressedBy = int.MinValue;
    internal void Press(int pointer)
    {
        if (pressedBy != int.MinValue) return;
        pressedBy = pointer;
        SetVerticesDirty();
    }

    internal void Release(int pointer = int.MinValue)
    {
        if (pressedBy == int.MinValue || (pointer != int.MinValue && pointer != pressedBy)) return;
        pressedBy = int.MinValue;
        SetVerticesDirty();
    }

    protected override void OnDisable()
    {
        pressedBy = int.MinValue;
        base.OnDisable();
    }

    internal static readonly Color DefaultColor = new Color(.045f, .14f, .20f, .92f);
    public float inner,outer,angle,span;
    private Material rechargeMaterial;
    private Vector4 progress=new Vector4(-1,-1,0,0);
    public void SetRecovery(int half,float value)
    {
        if(!rechargeMaterial)
        {
            rechargeMaterial=new Material(Resources.Load<Shader>("Boundary/AbilitySector"));
            material=rechargeMaterial;
        }
        if(half<0) progress.x=progress.y=value;
        else progress[half]=value;
        rechargeMaterial.SetVector("_Progress",progress);
    }
    protected override void OnDestroy()
    {
        if(rechargeMaterial) Destroy(rechargeMaterial);
        base.OnDestroy();
    }
    public bool IsRaycastLocationValid(Vector2 point,Camera cam)
    {
        if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform,point,cam,out var p)) return false;
        float radius=p.magnitude;
        return radius>=inner && radius<=outer && Mathf.Abs(Mathf.DeltaAngle(angle,Mathf.Atan2(p.y,p.x)*Mathf.Rad2Deg))<=span*.5f;
    }
    protected override void OnPopulateMesh(UnityEngine.UI.VertexHelper vh)
    {
        vh.Clear();
        Color face = pressedBy == int.MinValue ? color : Color.Lerp(color, new Color(.10f,.75f,1f,1f), .62f);
        Vector2 min=new Vector2(float.PositiveInfinity,float.PositiveInfinity);
        Vector2 max=-min;
        for(int i=0;i<=48;i++)
        {
            float a=(angle+span*(i/48f-.5f))*Mathf.Deg2Rad;
            var dir=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            min=Vector2.Min(min,Vector2.Min(dir*inner,dir*outer));
            max=Vector2.Max(max,Vector2.Max(dir*inner,dir*outer));
            vh.AddVert(dir*inner,face,Vector2.zero); vh.AddVert(dir*outer,face,Vector2.one);
            if(i==0) continue;
            int n=2*i; vh.AddTriangle(n-2,n-1,n); vh.AddTriangle(n,n-1,n+1);
        }
        UIVertex vertex=default;
        for(int i=0;i<vh.currentVertCount;i++)
        {
            vh.PopulateUIVertex(ref vertex,i);
            vertex.uv0=new Vector2(Mathf.InverseLerp(min.x,max.x,vertex.position.x),
                Mathf.InverseLerp(min.y,max.y,vertex.position.y));
            vh.SetUIVertex(vertex,i);
        }
    }
}
