using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One-click fix for the "Low poly Food" pack in this project.
///
/// Every FBX in Assets/Resources/Low poly Food/Low poly Food/FBX contains embedded
/// Built-in/Phong materials whose textures point at the original artist's hard drive.
/// In a URP project that renders bright pink.
///
/// The pack uses five embedded material names:
///   Master, Master_glass, Master_Metal, Master_Plastic, Master_Ceramic.001
///
/// This tool:
///   1. Creates (or updates) one external URP/Lit material for each embedded name.
///   2. Assigns the pack's Pal.png to every material.
///   3. Explicitly remaps every FBX material name to the matching external material.
///
/// Run from: Tools > Fix Low Poly Food Materials
/// Editor-only: no runtime code or build impact.
/// </summary>
public static class LowPolyFoodMaterialFixer
{
    private const string FoodRoot = "Assets/Resources/Low poly Food/Low poly Food";
    private const string FbxFolder = FoodRoot + "/FBX";
    private const string MaterialFolder = FoodRoot + "/Materials";
    private const string PalettePath = FoodRoot + "/Pal.png";

    private static readonly MaterialDefinition[] Definitions =
    {
        new MaterialDefinition("Master", 0f, 0f, false),
        new MaterialDefinition("Master_glass", 0f, 0.5f, true),
        new MaterialDefinition("Master_Metal", 0.25f, 0.55f, false),
        new MaterialDefinition("Master_Plastic", 0f, 0.28f, false),
        new MaterialDefinition("Master_Ceramic.001", 0f, 0.61f, false),
    };

    [MenuItem("Tools/Fix Low Poly Food Materials")]
    public static void Run()
    {
        Texture2D palette = AssetDatabase.LoadAssetAtPath<Texture2D>(PalettePath);
        if (palette == null)
        {
            Debug.LogError("[LowPolyFoodFixer] Palette texture not found at " + PalettePath + ".", null);
            return;
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogError("[LowPolyFoodFixer] URP/Lit shader not found. Is the Universal Render Pipeline installed?", null);
            return;
        }

        if (!AssetDatabase.IsValidFolder(MaterialFolder))
        {
            AssetDatabase.CreateFolder(FoodRoot, "Materials");
        }

        Material[] sharedMaterials = new Material[Definitions.Length];
        for (int i = 0; i < Definitions.Length; i++)
        {
            sharedMaterials[i] = EnsureMaterial(Definitions[i], palette, urpLit);
        }

        // Write the new material assets before importers try to reference them.
        AssetDatabase.SaveAssets();

        string[] guids = AssetDatabase.FindAssets("t:Model", new[] { FbxFolder });
        int remapped = 0;
        int failed = 0;

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null)
            {
                failed++;
                continue;
            }

            try
            {
                // Explicit remaps are more reliable than name-only searching because
                // names like Master_glass could otherwise be matched as "Master".
                for (int i = 0; i < Definitions.Length; i++)
                {
                    var source = new AssetImporter.SourceAssetIdentifier(typeof(Material), Definitions[i].Name);
                    importer.AddRemap(source, sharedMaterials[i]);
                }

                importer.SaveAndReimport();
                remapped++;
            }
            catch (Exception e)
            {
                failed++;
                Debug.LogError("[LowPolyFoodFixer] Failed to remap " + path + ": " + e.Message, null);
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[LowPolyFoodFixer] Done. Created/updated " + Definitions.Length +
                  " URP materials. Remapped " + remapped + " model(s), failed " + failed + ".");

        if (remapped == 0)
        {
            Debug.LogWarning("[LowPolyFoodFixer] No models were remapped. Check that the FBX folder is correct: " + FbxFolder, null);
        }
    }

    private static Material EnsureMaterial(MaterialDefinition definition, Texture2D palette, Shader urpLit)
    {
        string path = MaterialFolder + "/" + definition.Name + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);

        if (mat == null)
        {
            mat = new Material(urpLit);
            mat.name = definition.Name;
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = urpLit;
            mat.name = definition.Name;
        }

        mat.SetTexture("_BaseMap", palette);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Metallic", definition.Metallic);
        mat.SetFloat("_Smoothness", definition.Smoothness);

        // Keep the palette's alpha channel: the glass pieces rely on it.
        mat.SetFloat("_Surface", definition.Transparent ? 1f : 0f);
        mat.SetFloat("_Blend", 0f); // Alpha blending, not premultiply/additive.
        mat.SetFloat("_AlphaClip", 0f);
        mat.SetFloat("_Cull", (float)CullMode.Back);
        mat.SetFloat("_SrcBlend", definition.Transparent ? (float)BlendMode.SrcAlpha : (float)BlendMode.One);
        mat.SetFloat("_DstBlend", definition.Transparent ? (float)BlendMode.OneMinusSrcAlpha : (float)BlendMode.Zero);
        mat.SetFloat("_ZWrite", definition.Transparent ? 0f : 1f);

        if (definition.Transparent)
        {
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
        }
        else
        {
            mat.SetOverrideTag("RenderType", "Opaque");
            mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = -1;
        }

        mat.DisableKeyword("_ALPHATEST_ON");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");

        // Smooth materials should keep specular highlights enabled in URP.
        mat.SetFloat("_SpecularHighlights", 1f);
        mat.EnableKeyword("_SPECULARHIGHLIGHTS_ON");

        EditorUtility.SetDirty(mat);
        return mat;
    }

    private struct MaterialDefinition
    {
        public readonly string Name;
        public readonly float Metallic;
        public readonly float Smoothness;
        public readonly bool Transparent;

        public MaterialDefinition(string name, float metallic, float smoothness, bool transparent)
        {
            Name = name;
            Metallic = metallic;
            Smoothness = smoothness;
            Transparent = transparent;
        }
    }
}
