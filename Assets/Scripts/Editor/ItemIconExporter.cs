using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor-only utility that saves the same 3D-rendered icons used by the hotbar
/// as PNG sprite files. Run Tools > Restaurant > Export Item Icons (PNG).
///
/// Exports:
/// - KayKit food models: ingredients, chopped ingredients, steak/steak pieces,
///   burger patty, bun, mashed potato, etc.
/// - Dish prefabs assigned in the scene dish catalogue.
/// - Result prefabs assigned on kitchen stations.
/// </summary>
public static class ItemIconExporter
{
    private const string OutputFolder = "Assets/UI/Icons";
    private const BindingFlags InstanceFlags =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [MenuItem("Tools/Restaurant/Export Item Icons (PNG)")]
    public static void ExportIcons()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("Exit Play Mode before exporting item icons.");
            return;
        }

        EnsureOutputFolder();

        List<GameObject> prefabs = GatherPrefabs();
        if (prefabs.Count == 0)
        {
            Debug.LogWarning("ItemIconExporter: no item prefabs found to export.");
            return;
        }

        int exported = 0;
        int skipped = 0;

        for (int i = 0; i < prefabs.Count; i++)
        {
            GameObject prefab = prefabs[i];
            if (prefab == null) continue;

            // GetIcon makes its own inactive clone, so pass the prefab directly.
            // This also avoids spawning gameplay scripts into the open scene.
            Texture icon = ItemIconCache.GetIcon(prefab.transform);
            Texture2D iconTexture = icon as Texture2D;
            if (iconTexture == null)
            {
                skipped++;
                continue;
            }

            byte[] png = iconTexture.EncodeToPNG();
            string path = OutputFolder + "/" + SafeFileName(prefab.name) + ".png";
            File.WriteAllBytes(path, png);

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            ConfigureAsSprite(path);

            exported++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("ItemIconExporter: exported " + exported + " PNG icon(s) to " + OutputFolder +
                  (skipped > 0 ? ", skipped " + skipped + " with no renderable model." : "."));
    }

    [MenuItem("Tools/Restaurant/Export Item Icons (PNG)", true)]
    private static bool ExportIconsValidation()
    {
        return !EditorApplication.isPlaying;
    }

    private static List<GameObject> GatherPrefabs()
    {
        List<GameObject> prefabs = new List<GameObject>();
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // KayKit food models. This covers raw/chopped ingredients, steak,
        // steak pieces, patty, bun, mashed potato, trash, etc. FBX models are
        // imported as Model assets, so query both prefabs and models.
        List<string> guids = new List<string>();
        guids.AddRange(AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Resources/KayKitRestaurant" }));
        guids.AddRange(AssetDatabase.FindAssets("t:Model", new[] { "Assets/Resources/KayKitRestaurant" }));
        for (int i = 0; i < guids.Count; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null || !prefab.name.StartsWith("food_", StringComparison.OrdinalIgnoreCase)) continue;
            AddPrefab(prefabs, seen, prefab);
        }

        // Station models used by the scene (none of these start with food_*).
        // These are the exact assets the kitchen stations are built from.
        string[] stationModels =
        {
            "Assets/Resources/KayKitRestaurant/knife.fbx",
            "Assets/Resources/KayKitRestaurant/pan_B.fbx",
            "Assets/Resources/KayKitRestaurant/pot_B_stew.fbx",
            "Assets/Resources/KayKitRestaurant/oven.fbx",
            "Assets/Resources/KayKitRestaurant/plate.fbx",
        };
        for (int i = 0; i < stationModels.Length; i++)
        {
            AddPrefab(prefabs, seen, AssetDatabase.LoadAssetAtPath<GameObject>(stationModels[i]));
        }

        // Finished dishes assigned in the diner dish catalogue.
        DinerManager[] managers = UnityEngine.Object.FindObjectsByType<DinerManager>(FindObjectsInactive.Include);
        for (int i = 0; i < managers.Length; i++)
        {
            object[] entries = ReadRecipeArray(managers[i], "dishes");
            for (int e = 0; e < entries.Length; e++)
            {
                AddPrefab(prefabs, seen, ReadPrefab(entries[e], "iconPrefab"));
            }
        }

        // Any result prefab assigned directly on a kitchen station.
        Plate[] plates = UnityEngine.Object.FindObjectsByType<Plate>(FindObjectsInactive.Include);
        for (int i = 0; i < plates.Length; i++) AddResultPrefabs(prefabs, seen, plates[i], "recipes", "resultPrefab");

        OvenStation[] ovens = UnityEngine.Object.FindObjectsByType<OvenStation>(FindObjectsInactive.Include);
        for (int i = 0; i < ovens.Length; i++) AddResultPrefabs(prefabs, seen, ovens[i], "recipes", "resultPrefab");

        StewPotStation[] pots = UnityEngine.Object.FindObjectsByType<StewPotStation>(FindObjectsInactive.Include);
        for (int i = 0; i < pots.Length; i++) AddResultPrefabs(prefabs, seen, pots[i], "recipes", "resultPrefab");

        FryingPanStation[] pans = UnityEngine.Object.FindObjectsByType<FryingPanStation>(FindObjectsInactive.Include);
        for (int i = 0; i < pans.Length; i++) AddResultPrefabs(prefabs, seen, pans[i], "recipes", "resultPrefab");

        ChoppingStation[] boards = UnityEngine.Object.FindObjectsByType<ChoppingStation>(FindObjectsInactive.Include);
        for (int i = 0; i < boards.Length; i++) AddResultPrefabs(prefabs, seen, boards[i], "overrides", "resultPrefab");

        return prefabs;
    }

    private static void AddResultPrefabs(List<GameObject> prefabs, HashSet<string> seen,
        MonoBehaviour station, string arrayField, string prefabField)
    {
        object[] entries = ReadRecipeArray(station, arrayField);
        for (int i = 0; i < entries.Length; i++)
        {
            AddPrefab(prefabs, seen, ReadPrefab(entries[i], prefabField));
        }
    }

    private static void AddPrefab(List<GameObject> prefabs, HashSet<string> seen, GameObject prefab)
    {
        if (prefab == null) return;

        string name = prefab.name.Replace("(Clone)", string.Empty).Trim();
        if (name.Length == 0 || !seen.Add(name)) return;

        prefabs.Add(prefab);
    }

    private static void EnsureOutputFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/UI")) AssetDatabase.CreateFolder("Assets", "UI");
        if (!AssetDatabase.IsValidFolder(OutputFolder)) AssetDatabase.CreateFolder("Assets/UI", "Icons");
    }

    private static void ConfigureAsSprite(string path)
    {
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) return;

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.maxTextureSize = 128;
        importer.SaveAndReimport();
    }

    private static string SafeFileName(string name)
    {
        if (string.IsNullOrEmpty(name)) return "Icon";

        char[] invalid = Path.GetInvalidFileNameChars();
        char[] chars = name.Replace("(Clone)", string.Empty).Trim().ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (Array.IndexOf(invalid, chars[i]) >= 0 || chars[i] == ' ' || chars[i] == '/')
            {
                chars[i] = '_';
            }
        }
        return new string(chars);
    }

    private static object[] ReadRecipeArray(object target, string fieldName)
    {
        Array array = ReadField(target, fieldName) as Array;
        if (array == null || array.Length == 0) return Array.Empty<object>();

        object[] result = new object[array.Length];
        for (int i = 0; i < array.Length; i++) result[i] = array.GetValue(i);
        return result;
    }

    private static object ReadField(object target, string fieldName)
    {
        if (target == null || string.IsNullOrEmpty(fieldName)) return null;

        FieldInfo field = target.GetType().GetField(fieldName, InstanceFlags);
        return field != null ? field.GetValue(target) : null;
    }

    private static GameObject ReadPrefab(object target, string fieldName)
    {
        return ReadField(target, fieldName) as GameObject;
    }
}
