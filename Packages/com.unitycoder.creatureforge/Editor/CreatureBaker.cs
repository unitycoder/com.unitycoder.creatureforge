// Creature Forge — bakes a design into a standalone prefab: mesh + material + (optionally) Idle/Walk clips and an
// Animator Controller. Baked assets don't reference the Creature Forge folder (the shader is copied out).
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnityCoder.CreatureForge.EditorTools
{
    public enum BakeAnimation { BakedClips, ProceduralScripts, None }

    [Serializable]
    public class BakeSettings
    {
        public string name = "Creature";
        public string folder = "Assets/CreatureForgeBaked";
        public int resolution = 72;
        public BakeAnimation animation = BakeAnimation.BakedClips;
        public bool addLook = true;
        public bool saveJson = true;
    }

    public static class CreatureBaker
    {
        const string BakedShaderName = "CreatureForgeBaked/Vertex Color Lit";

        public static string SafeName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "Creature";
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Replace(' ', '_');
        }

        public static GameObject Bake(CreatureDesign source, BakeSettings s)
        {
            string name = SafeName(s.name), root = s.folder.TrimEnd('/'), dir = root + "/" + name;
            EnsureFolder(dir);
            EnsureFolder(root + "/Shaders");
            Shader shader = EnsureShader(root + "/Shaders/CreatureBakedVertexColor.shader");

            var design = source.Clone();
            design.Validate();
            var go = new GameObject(name);
            try
            {
                EditorUtility.DisplayProgressBar("Creature Forge", "Meshing…", 0.2f);
                var model = CreatureModel.Build(design);
                if (model.IsEmpty) throw new InvalidOperationException("The design has no spine.");
                var md = CreatureMesher.Generate(model, design.paint, s.resolution);
                var mesh = new Mesh { name = name + "_Mesh" };
                var mat = new Material(shader) { name = name + "_Mat" };
                var built = CreatureBuilder.Build(go.transform, model, md, design.paint, mesh, mat, new List<string>());

                EditorUtility.DisplayProgressBar("Creature Forge", "Saving assets…", 0.5f);
                mesh = SaveOrReplace(mesh, dir + "/" + name + "_Mesh.asset");
                mat = SaveOrReplace(mat, dir + "/" + name + "_Mat.mat");
                built.renderer.sharedMesh = mesh;
                built.renderer.sharedMaterial = mat;

                if (s.animation == BakeAnimation.BakedClips)
                {
                    EditorUtility.DisplayProgressBar("Creature Forge", "Baking clips…", 0.7f);
                    var sampler = go.AddComponent<CreatureProceduralAnimator>();
                    sampler.Build();
                    var idle = SaveOrReplace(Sample(go, sampler, built.bones, false, name + "_Idle"), dir + "/" + name + "_Idle.anim");
                    var walk = SaveOrReplace(Sample(go, sampler, built.bones, true, name + "_Walk"), dir + "/" + name + "_Walk.anim");
                    Object.DestroyImmediate(sampler); // restores the rest pose
                    var ctrl = MakeController(dir + "/" + name + ".controller", idle, walk);
                    var animator = go.AddComponent<Animator>();
                    animator.runtimeAnimatorController = ctrl;
                    animator.applyRootMotion = false;
                }
                else if (s.animation == BakeAnimation.ProceduralScripts)
                {
                    go.AddComponent<CreatureProceduralAnimator>();
                    if (s.addLook) go.AddComponent<CreatureLook>();
                }

                if (s.saveJson)
                {
                    File.WriteAllText(dir + "/" + name + ".creature.json", design.ToWebJson(name));
                    AssetDatabase.ImportAsset(dir + "/" + name + ".creature.json");
                }
                var prefab = PrefabUtility.SaveAsPrefabAsset(go, dir + "/" + name + ".prefab");
                AssetDatabase.SaveAssets();
                return prefab;
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorUtility.DisplayDialog("Creature Forge", "Bake failed:\n" + ex.Message, "OK");
                return null;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                Object.DestroyImmediate(go);
            }
        }

        static AnimationClip Sample(GameObject go, CreatureProceduralAnimator a, Transform[] bones, bool walk, string clipName)
        {
            float dur = walk ? a.strideLength / Mathf.Max(0.05f, a.fullWalkSpeed) : a.idleCycle;
            int frames = Mathf.Max(2, Mathf.RoundToInt(dur * 30f)) + 1;
            var rot = new Keyframe[bones.Length][][];
            for (int b = 0; b < bones.Length; b++) { rot[b] = new Keyframe[4][]; for (int c = 0; c < 4; c++) rot[b][c] = new Keyframe[frames]; }
            var rootPos = new Keyframe[3][];
            for (int c = 0; c < 3; c++) rootPos[c] = new Keyframe[frames];
            var moved = new bool[bones.Length];
            var rest = new Quaternion[bones.Length];
            for (int b = 0; b < bones.Length; b++) rest[b] = bones[b].localRotation;

            for (int f = 0; f < frames; f++)
            {
                float u = f / (float)(frames - 1), t = u * dur;
                a.Evaluate(walk ? 1f : 0f, walk ? u : 0f, walk ? 0f : u);
                for (int b = 0; b < bones.Length; b++)
                {
                    Quaternion q = bones[b].localRotation;
                    if (Quaternion.Angle(q, rest[b]) > 0.01f) moved[b] = true;
                    rot[b][0][f] = new Keyframe(t, q.x); rot[b][1][f] = new Keyframe(t, q.y);
                    rot[b][2][f] = new Keyframe(t, q.z); rot[b][3][f] = new Keyframe(t, q.w);
                }
                Vector3 p = bones[0].localPosition;
                rootPos[0][f] = new Keyframe(t, p.x); rootPos[1][f] = new Keyframe(t, p.y); rootPos[2][f] = new Keyframe(t, p.z);
            }
            a.ResetPose();

            var clip = new AnimationClip { name = clipName, frameRate = 30f };
            string[] comp = { "x", "y", "z", "w" };
            for (int b = 0; b < bones.Length; b++)
            {
                if (!moved[b]) continue;
                string path = AnimationUtility.CalculateTransformPath(bones[b], go.transform);
                for (int c = 0; c < 4; c++)
                    AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(Transform), "m_LocalRotation." + comp[c]), new AnimationCurve(rot[b][c]));
            }
            string rp = AnimationUtility.CalculateTransformPath(bones[0], go.transform);
            for (int c = 0; c < 3; c++)
                AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(rp, typeof(Transform), "m_LocalPosition." + comp[c]), new AnimationCurve(rootPos[c]));
            clip.EnsureQuaternionContinuity();
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            return clip;
        }

        static AnimatorController MakeController(string path, AnimationClip idle, AnimationClip walk)
        {
            AssetDatabase.DeleteAsset(path);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(path);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            BlendTree tree;
            ctrl.CreateBlendTreeInController("Locomotion", out tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(idle, 0f);
            tree.AddChild(walk, 1f);
            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        /// <summary>Creates the asset, or overwrites an existing one in place (keeps its GUID so references survive re-bakes).</summary>
        static T SaveOrReplace<T>(T obj, string path) where T : Object
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(obj, existing);
                existing.name = Path.GetFileNameWithoutExtension(path);
                Object.DestroyImmediate(obj);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(obj, path);
            return obj;
        }

        static Shader EnsureShader(string path)
        {
            var src = Resources.Load<Shader>("CreatureForgeVertexColor");
            string srcPath = src != null ? AssetDatabase.GetAssetPath(src) : null;
            if (!string.IsNullOrEmpty(srcPath))
            {
                string text = File.ReadAllText(Path.GetFullPath(srcPath)).Replace("Shader \"CreatureForge/Vertex Color Lit\"", "Shader \"" + BakedShaderName + "\"");
                if (!File.Exists(path) || File.ReadAllText(path) != text)
                {
                    File.WriteAllText(path, text);
                    AssetDatabase.ImportAsset(path);
                }
            }
            var sh = AssetDatabase.LoadAssetAtPath<Shader>(path);
            return sh != null ? sh : Shader.Find("Universal Render Pipeline/Lit");
        }

        static void EnsureFolder(string path)
        {
            path = path.Replace('\\', '/').TrimEnd('/');
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash), leaf = path.Substring(slash + 1);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
