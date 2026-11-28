using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Renders a small 3D "snapshot" of an ingredient for the hotbar, Minecraft
/// style. The item is cloned far above the real scene, photographed with a
/// temporary URP camera into a transparent texture, and the result is cached
/// by item type - each prefab is only rendered once.
/// </summary>
public static class ItemIconCache
{
    private const float IconIslandY = 10000f; // far above the real scene: nothing else can enter the shot
    private const int TextureSize = 128;

    private static readonly Dictionary<string, Texture> cache = new Dictionary<string, Texture>();
    private static Shader unlitShader;
    private static bool shaderSearched;

    /// <summary>Transparent RenderTexture showing the item's 3D model, or null
    /// if it has nothing renderable. The item must be active when called.</summary>
    public static Texture GetIcon(Transform item)
    {
        if (item == null) return null;

        string key = item.name.Replace("(Clone)", string.Empty).Trim();
        Texture cached;
        if (cache.TryGetValue(key, out cached) && cached != null) return cached;

        Texture icon = Render(item, key);
        cache[key] = icon;
        return icon;
    }

    private static Texture Render(Transform item, string key)
    {
        // Instantiate while the source is INACTIVE so no gameplay script on the
        // clone (e.g. Interactable) fires OnEnable and registers itself.
        bool wasActive = item.gameObject.activeSelf;
        item.gameObject.SetActive(false);
        GameObject clone = Object.Instantiate(item.gameObject);
        item.gameObject.SetActive(wasActive);
        if (clone == null) return null;

        // This clone exists only to be photographed - strip every gameplay
        // script so none of them run Awake/OnEnable when the clone is activated.
        // Unity refuses to remove Interactable while a component that declares
        // [RequireComponent(typeof(Interactable))] still exists, so destroy all
        // other scripts first and Interactable last.
        MonoBehaviour[] behaviours = clone.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            if (behaviours[i] is Interactable) continue;
            Object.DestroyImmediate(behaviours[i]);
        }
        foreach (Interactable interactable in clone.GetComponentsInChildren<Interactable>(true))
        {
            Object.DestroyImmediate(interactable);
        }
        foreach (Animator animator in clone.GetComponentsInChildren<Animator>(true))
        {
            Object.DestroyImmediate(animator);
        }

        clone.SetActive(true);
        clone.transform.position = new Vector3(0f, IconIslandY, 0f);
        // Keep the prefab's authored rotation. Dishes such as the pizza are
        // authored lying flat using a -90 X rotation; resetting it here made the
        // icon render the model standing upright.

        Renderer[] renderers = clone.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            Object.DestroyImmediate(clone);
            return null;
        }

        // Frame the model automatically, whatever size the prefab was authored at.
        Bounds bounds = new Bounds(clone.transform.position, Vector3.zero);
        foreach (Renderer renderer in renderers)
        {
            if (renderer.enabled) bounds.Encapsulate(renderer.bounds);
        }
        float extent = Mathf.Max(0.05f, Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)) * 0.5f);

        // Flat, unlit materials guarantee a visible icon even when the icon
        // camera can't see scene lights. Texture + colour are copied from the
        // original materials, so KayKit atlases still look like the real item.
        ApplyUnlitMaterials(renderers);

        RenderTexture rt = new RenderTexture(TextureSize, TextureSize, 24, RenderTextureFormat.ARGB32);
        rt.name = "ItemIcon_" + key;
        rt.filterMode = FilterMode.Bilinear;
        rt.wrapMode = TextureWrapMode.Clamp;
        rt.Create();

        GameObject cameraObject = new GameObject("ItemIconCamera");
        Camera cam = cameraObject.AddComponent<Camera>();

        // URP ignores a manually rendered camera unless it has this component.
        UniversalAdditionalCameraData cameraData = cameraObject.GetComponent<UniversalAdditionalCameraData>();
        if (cameraData == null) cameraData = cameraObject.AddComponent<UniversalAdditionalCameraData>();
        cameraData.renderShadows = false;
        cameraData.renderPostProcessing = false;
        cameraData.antialiasing = AntialiasingMode.None;

        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.clear; // transparent slot background
        cam.orthographic = true;
        cam.orthographicSize = extent * 1.25f;
        cam.nearClipPlane = 0.01f;
        cam.farClipPlane = extent * 10f + 10f;
        cam.allowHDR = false;
        cam.allowMSAA = false;
        cam.targetTexture = rt;

        Vector3 viewDir = new Vector3(1f, 0.65f, 1f).normalized; // three-quarter view, like Minecraft
        cam.transform.position = bounds.center + viewDir * (extent * 4f + 2f);
        cam.transform.LookAt(bounds.center);

        GameObject lightObject = new GameObject("ItemIconLight");
        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.6f;
        light.transform.rotation = Quaternion.Euler(50f, -35f, 0f);

        RenderTexture previousActive = RenderTexture.active;
        cam.Render();

        // Copy the RenderTexture into a normal Texture2D. Some UI/material
        // combinations don't display a transient RenderTexture reliably, and
        // the pixel count tells us whether the render itself was empty.
        Texture2D iconTexture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false, false);
        iconTexture.name = rt.name;
        iconTexture.filterMode = FilterMode.Bilinear;
        iconTexture.wrapMode = TextureWrapMode.Clamp;

        RenderTexture.active = rt;
        iconTexture.ReadPixels(new Rect(0f, 0f, TextureSize, TextureSize), 0, 0, false);
        iconTexture.Apply(false, false);
        RenderTexture.active = previousActive;

        int visiblePixels = 0;
        Color32[] pixels = iconTexture.GetPixels32();
        for (int i = 0; i < pixels.Length; i++)
        {
            if (pixels[i].a > 8) visiblePixels++;
        }

        Debug.Log("[ItemIconCache] Rendered icon for '" + key + "' (" + TextureSize + "x" + TextureSize + "), visible pixels: " + visiblePixels + ".");

        Object.DestroyImmediate(lightObject);
        Object.DestroyImmediate(cameraObject);
        DestroyUnlitMaterials(renderers);
        Object.DestroyImmediate(clone);
        rt.Release();
        Object.DestroyImmediate(rt);
        return iconTexture;
    }

    private static void ApplyUnlitMaterials(Renderer[] renderers)
    {
        if (!shaderSearched)
        {
            shaderSearched = true;
            unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlitShader == null) unlitShader = Shader.Find("Unlit/Texture");
            if (unlitShader == null)
            {
                Debug.LogWarning("ItemIconCache: no unlit shader found - hotbar icons may render dark.");
            }
        }
        if (unlitShader == null) return;

        foreach (Renderer renderer in renderers)
        {
            Material[] source = renderer.sharedMaterials;
            if (source == null || source.Length == 0) continue;

            Material[] replacement = new Material[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                Material original = source[i];
                Material unlit = new Material(unlitShader);
                unlit.name = "IconUnlit_" + (original != null ? original.name : "Empty");

                if (original != null)
                {
                    if (original.HasProperty("_BaseMap"))
                    {
                        unlit.SetTexture("_BaseMap", original.GetTexture("_BaseMap"));
                    }
                    else if (original.HasProperty("_MainTex"))
                    {
                        unlit.SetTexture("_MainTex", original.GetTexture("_MainTex"));
                    }

                    Color color = Color.white;
                    if (original.HasProperty("_BaseColor")) color = original.GetColor("_BaseColor");
                    else if (original.HasProperty("_Color")) color = original.GetColor("_Color");
                    if (unlit.HasProperty("_BaseColor")) unlit.SetColor("_BaseColor", color);
                    if (unlit.HasProperty("_Color")) unlit.SetColor("_Color", color);

                    if (original.HasProperty("_BaseMap") && unlit.HasProperty("_BaseMap"))
                    {
                        unlit.SetTextureScale("_BaseMap", original.GetTextureScale("_BaseMap"));
                        unlit.SetTextureOffset("_BaseMap", original.GetTextureOffset("_BaseMap"));
                    }
                    else if (original.HasProperty("_MainTex") && unlit.HasProperty("_MainTex"))
                    {
                        unlit.SetTextureScale("_MainTex", original.GetTextureScale("_MainTex"));
                        unlit.SetTextureOffset("_MainTex", original.GetTextureOffset("_MainTex"));
                    }
                }

                replacement[i] = unlit;
            }
            renderer.sharedMaterials = replacement;
        }
    }

    private static void DestroyUnlitMaterials(Renderer[] renderers)
    {
        foreach (Renderer renderer in renderers)
        {
            Material[] materials = renderer.sharedMaterials;
            if (materials == null) continue;
            foreach (Material material in materials)
            {
                if (material != null) Object.DestroyImmediate(material);
            }
        }
    }
}
