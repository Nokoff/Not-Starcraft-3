using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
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
            mi.importCameras = false;
            mi.importLights = false;
            mi.addCollider = false;
            // Rigged exports (Tools/bl_export_anim.py) carry one take per animation.
            mi.importAnimation = true;
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.SaveAndReimport();
            bool animated = mi.importedTakeInfos != null && mi.importedTakeInfos.Length > 0;
            if (animated)
            {
                var clips = new List<ModelImporterClipAnimation>();
                foreach (var take in mi.importedTakeInfos)
                {
                    string clipName = take.name.Contains("|") ? take.name.Substring(take.name.LastIndexOf('|') + 1) : take.name;
                    clips.Add(new ModelImporterClipAnimation
                    {
                        takeName = take.name,
                        name = clipName,
                        firstFrame = take.startTime * take.sampleRate,
                        lastFrame = take.stopTime * take.sampleRate,
                        loopTime = clipName == "idle" || clipName == "walk" || clipName == "run",
                        lockRootHeightY = true,
                        lockRootPositionXZ = true,
                        lockRootRotation = true,
                        keepOriginalPositionY = true,
                        keepOriginalPositionXZ = true,
                        keepOriginalOrientation = true,
                    });
                }
                mi.clipAnimations = clips.ToArray();
            }
            else
            {
                mi.importAnimation = false;
                mi.animationType = ModelImporterAnimationType.None;
            }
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
            if (animated)
            {
                var animator = inst.GetComponent<Animator>();
                if (!animator) animator = inst.AddComponent<Animator>();
                animator.runtimeAnimatorController = BuildController(dir, name, fbx);
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.updateWhenOffscreen = false;
            }
            string prefabPath = $"{dir}/{name}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(inst, prefabPath);
            Object.DestroyImmediate(inst);
            Debug.Log($"[ModelImportSetup] {prefabPath}");
            return prefab;
        }

        /// <summary>Idle / Walk / Work / Attack. Parameters: Speed, WalkSpeed (playback rate), Work (bool), Attack (trigger).</summary>
        static AnimatorController BuildController(string dir, string name, string fbx)
        {
            var clips = new Dictionary<string, AnimationClip>();
            foreach (var a in AssetDatabase.LoadAllAssetRepresentationsAtPath(fbx))
                if (a is AnimationClip c && !c.name.StartsWith("__preview")) clips[c.name] = c;
            AnimationClip Clip(params string[] names)
            {
                foreach (var n in names) if (clips.TryGetValue(n, out var c)) return c;
                return null;
            }
            var idle = Clip("idle");
            var walk = Clip("walk", "run") ?? idle;
            var attack = Clip("shoot", "slash") ?? idle;

            string path = $"{dir}/{name}.controller";
            AssetDatabase.DeleteAsset(path);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("WalkSpeed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Work", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            var sm = ctrl.layers[0].stateMachine;

            var sIdle = sm.AddState("Idle"); sIdle.motion = idle;
            var sWalk = sm.AddState("Walk"); sWalk.motion = walk;
            sWalk.speedParameterActive = true; sWalk.speedParameter = "WalkSpeed";
            var sWork = sm.AddState("Work"); sWork.motion = Clip("slash") ?? attack; sWork.speed = 1.4f;
            var sAttack = sm.AddState("Attack"); sAttack.motion = attack; sAttack.speed = 1.6f;
            sm.defaultState = sIdle;

            void To(AnimatorState from, AnimatorState to, float fade, System.Action<AnimatorStateTransition> cond)
            {
                var t = from.AddTransition(to);
                t.hasExitTime = false; t.duration = fade;
                cond(t);
            }
            To(sIdle, sWalk, 0.15f, t => t.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed"));
            To(sWalk, sIdle, 0.2f, t => t.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed"));
            To(sIdle, sWork, 0.15f, t => t.AddCondition(AnimatorConditionMode.If, 0, "Work"));
            To(sWork, sIdle, 0.15f, t => t.AddCondition(AnimatorConditionMode.IfNot, 0, "Work"));
            To(sWork, sWalk, 0.15f, t => t.AddCondition(AnimatorConditionMode.Greater, 0.15f, "Speed"));
            var any = sm.AddAnyStateTransition(sAttack);
            any.hasExitTime = false; any.duration = 0.08f; any.canTransitionToSelf = true;
            any.AddCondition(AnimatorConditionMode.If, 0, "Attack");
            var back = sAttack.AddTransition(sIdle);
            back.hasExitTime = true; back.exitTime = 0.9f; back.duration = 0.15f;
            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }
    }
}
