using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Fixes the raw NewLua Studios food FBX in Assets/Resources.
///
/// The FBX embeds a material called "M_Gradient_Food" that points to the original
/// artist's hard drive, so it imports pink. This tool remaps that embedded material
/// to the already-converted URP/Lit material used by the NewLua food prefabs.
///
/// Run from: Tools > Fix NewLua Studio Food FBX Material
/// Editor-only: no runtime code or build impact.
/// </summary>
public static class NewLuaFoodPackMaterialFixer
{
    private const string FbxPath =
        "Assets/Resources/NewLuaStudios_FoodPack_FBX/NewLuaStudios_FoodPack_FBX/NewLuaStudios_FoodPack_FBX.fbx";

    private const string MaterialPath =
        "Assets/NewLua Studios/Stylized Food Free/Material/M_Gradient_Food.mat";

    private const string EmbeddedMaterialName = "M_Gradient_Food";

    [MenuItem("Tools/Fix NewLua Studio Food FBX Material")]
    public static void Run()
    {
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (model == null)
        {
            Debug.LogError("[NewLuaFoodFixer] FBX not found at " + FbxPath + ".", null);
            return;
        }

        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            Debug.LogError("[NewLuaFoodFixer] URP material not found at " + MaterialPath + ".", null);
            return;
        }

        if (material.shader == null || material.shader.name != "Universal Render Pipeline/Lit")
        {
            Debug.LogError("[NewLuaFoodFixer] Material is not using URP/Lit: " + MaterialPath + ".", null);
            return;
        }

        ModelImporter importer = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
        if (importer == null)
        {
            Debug.LogError("[NewLuaFoodFixer] Could not get ModelImporter for " + FbxPath + ".", null);
            return;
        }

        try
        {
            var source = new AssetImporter.SourceAssetIdentifier(typeof(Material), EmbeddedMaterialName);
            importer.AddRemap(source, material);

            importer.SaveAndReimport();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[NewLuaFoodFixer] Done. Remapped embedded material '" + EmbeddedMaterialName +
                      "' to " + MaterialPath + ".", material);
        }
        catch (Exception e)
        {
            Debug.LogError("[NewLuaFoodFixer] Failed to remap " + FbxPath + ": " + e.Message, null);
        }
    }
}
