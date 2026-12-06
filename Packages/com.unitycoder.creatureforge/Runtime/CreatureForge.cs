// Creature Forge — the live creature component. Holds a design and (re)builds the skinned mesh + bones from it,
// in the editor (Scene view tools in CreatureForgeEditor) and at runtime (CreatureRuntimeCustomizer, or your code).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace UnityCoder.CreatureForge
{
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("Creature Forge/Creature Forge")]
    [NoAutoStaticsCleanup] // statics are immutable tables / caches / editor UI state — nothing to reset
    public class CreatureForge : MonoBehaviour
    {
        public CreatureDesign design = new CreatureDesign();

        [Tooltip("Mesh resolution (cells across the longest side).")]
        [Range(24, 200)] public int resolution = 72;
        [Tooltip("Resolution used while dragging / scrolling.")]
        [Range(16, 64)] public int previewResolution = 36;
        [Tooltip("Leave empty to use the bundled vertex-colour URP shader.")]
        public Material material;

        [SerializeField, HideInInspector] List<string> generatedBones = new List<string>();

        public CreatureModel Model { get; private set; }
        public Mesh Mesh { get { return mesh; } }
        public SkinnedMeshRenderer Renderer { get; private set; }
        public Transform[] Bones { get; private set; }
        public int VertexCount { get; private set; }
        public int TriangleCount { get; private set; }
        public float BuildMilliseconds { get; private set; }

        /// <summary>Raised after every rebuild (bones may have been recreated).</summary>
        public event Action Rebuilt;

        Mesh mesh;
        bool needsBuild, frozen;
#if UNITY_EDITOR
        bool queued;
#endif
        static Material defaultMaterial;

        public static Material DefaultMaterial
        {
            get
            {
                if (defaultMaterial == null)
                {
                    var sh = Resources.Load<Shader>("CreatureForgeVertexColor");
                    if (sh == null || !sh.isSupported) sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                    defaultMaterial = new Material(sh) { name = "CreatureForge (default)", hideFlags = HideFlags.DontSave };
                }
                return defaultMaterial;
            }
        }

        void Reset()
        {
            design = CreatureGenerator.Random(UnityEngine.Random.Range(1, 100000));
            QueueRebuild();
        }

        void OnEnable()
        {
            if (design == null || design.spine.Count < 2) design = CreatureGenerator.Blob();
            needsBuild = true;
            // Changing the hierarchy while this object is being activated is not allowed → build a moment later.
            QueueRebuild();
        }

        void Update()
        {
            if (needsBuild) Rebuild();
        }

        void OnValidate() { QueueRebuild(); }

        void QueueRebuild()
        {
            needsBuild = true;
#if UNITY_EDITOR
            if (!Application.isPlaying && !queued)
            {
                queued = true;
                UnityEditor.EditorApplication.delayCall += () => { queued = false; if (this != null && isActiveAndEnabled && needsBuild) Rebuild(); };
            }
#endif
        }

        void OnDestroy()
        {
            if (mesh != null && !frozen) CreatureBuilder.DestroySafe(mesh);
        }

        /// <summary>Rebuilds the SDF model only (fast) — used for picking while dragging.</summary>
        public void RefreshModel()
        {
            design.Validate();
            Model = CreatureModel.Build(design);
        }

        /// <summary>Rebuilds mesh, skin and bones. preview = use previewResolution.</summary>
        public void Rebuild(bool preview = false)
        {
            if (frozen) return;
            needsBuild = false;
            if (design == null) design = CreatureGenerator.Blob();
            RefreshModel();
            if (Model.IsEmpty) return;
            var sw = Stopwatch.StartNew();
            var md = CreatureMesher.Generate(Model, design.paint, preview ? previewResolution : resolution);
            if (mesh == null)
            {
                mesh = new Mesh { name = name + " (Creature Forge)", hideFlags = HideFlags.DontSave };
                mesh.MarkDynamic();
            }
            var r = CreatureBuilder.Build(transform, Model, md, design.paint, mesh, material != null ? material : DefaultMaterial, generatedBones);
            Renderer = r.renderer; Bones = r.bones; VertexCount = r.vertices; TriangleCount = r.triangles;
            BuildMilliseconds = (float)sw.Elapsed.TotalMilliseconds;
            if (Rebuilt != null) Rebuilt();
        }

        // ------------------------------------------------------------------ runtime helpers

        public void Randomize(int seed) { design = CreatureGenerator.Random(seed); Rebuild(); }

        public string ToJson() { return design.ToWebJson(name); }

        public void LoadJson(string json) { design = CreatureDesign.FromWebJson(json); Rebuild(); }

        public void LoadPreset(CreatureDesignAsset preset) { design = preset.design.Clone(); Rebuild(); }

        /// <summary>
        /// Runtime "finish": keeps the current mesh, bones and renderer as a plain skinned character and removes
        /// this component. (In the editor use Bake Prefab instead — it also saves assets.)
        /// </summary>
        public void Freeze()
        {
            if (needsBuild) Rebuild();
            frozen = true;
            if (mesh != null) mesh.hideFlags = HideFlags.None;
            if (Application.isPlaying) Destroy(this); else DestroyImmediate(this);
        }
    }
}
