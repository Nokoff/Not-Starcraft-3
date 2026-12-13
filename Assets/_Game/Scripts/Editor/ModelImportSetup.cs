using System.IO;
using UnityEditor;
using UnityEngine;

namespace OpenSC3.EditorTools
{
    /// <summary>
    /// Turns generated model folders (Assets/_Game/Art/Units/&lt;Name&gt;/ and Art/Buildings/&lt;Name&gt;/) into prefabs.
    /// Each folder holds &lt;Name&gt;.fbx plus &lt;Name&gt;_BaseColor/_Normal/_MetallicSmoothness/_Occlusion.png.
    /// Models are exported from Blender facing +Z, pivot at the feet, real size in metres.
    /// </summary>
    public static class ModelImportSetup
    {
        static readonly string[] Roots = { "Assets/_Game/Art/Units", "Assets/_Game/Art/Buildings", "Assets/_Game/Art/Environment" };
        const int MaxTextureSize = 2048;

        [MenuItem("OpenSC3/Art/Set Up Generated Models")]
        public static void SetUpAll()
        {
            foreach (var root in Roots)
            {
                if (!AssetDatabase.IsValidFolder(root)) continue;
                foreach (var dir in AssetDatabase.GetSubFolders(root))
                    SetUp(dir);
            }
            AssetDatabase.SaveAssets();
        }

        public static GameObject SetUp(string dir)
        {
            string name = Path.GetFileName(dir);
            string fbx = $"{dir}/{name}.fbx";
            if (!File.Exists(fbx)) { Debug.LogWarning($"[ModelImportSetup] No {fbx}"); return null; }

            var mi = (ModelImporter)AssetImporter.GetAtPath(fbx);
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.bakeAxisConversion = true;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importAnimation = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.importCameras = false;
            mi.importLights = false;
            mi.addCollider = false;
            mi.SaveAndReimport();

            Texture2D Tex(string suffix, bool srgb, bool normal = false)
            {
                string p = $"{dir}/{name}_{suffix}.png";
                if (!(AssetImporter.GetAtPath(p) is TextureImporter ti)) return null;
                ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.sRGBTexture = srgb;
                ti.maxTextureSize = MaxTextureSize;
                ti.alphaSource = suffix == "MetallicSmoothness" ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                ti.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            }

            string matPath = $"{dir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (!mat)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, matPath);
            }
            var baseColor = Tex("BaseColor", true);
            var normalMap = Tex("Normal", false, true);
            var ms = Tex("MetallicSmoothness", false);
            var ao = Tex("Occlusion", false);
            mat.SetTexture("_BaseMap", baseColor);
            mat.SetColor("_BaseColor", Color.white);
            if (normalMap) { mat.SetTexture("_BumpMap", normalMap); mat.EnableKeyword("_NORMALMAP"); }
            if (ms)
            {
                mat.SetTexture("_MetallicGlossMap", ms);
                mat.SetFloat("_Smoothness", 1f);
                mat.SetFloat("_SmoothnessTextureChannel", 0f); // metallic map alpha
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            if (ao) { mat.SetTexture("_OcclusionMap", ao); mat.EnableKeyword("_OCCLUSIONMAP"); }
            EditorUtility.SetDirty(mat);

            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            foreach (var r in inst.GetComponentsInChildren<Renderer>())
                r.sharedMaterial = mat;
            string prefabPath = $"{dir}/{name}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(inst, prefabPath);
            Object.DestroyImmediate(inst);
            Debug.Log($"[ModelImportSetup] {prefabPath}");
            return prefab;
        }
    }
}
