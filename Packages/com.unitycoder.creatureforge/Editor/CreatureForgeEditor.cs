// Creature Forge — inspector + Scene-view sculpting for CreatureForge.
// Scene view (with "Sculpt" on): drag the body to pull the spine, drag handles, wheel over the body/handles to fatten
// (Shift = whole part), pick a part button then click the body to place it. Shift-drag a joint moves the rest of the chain.
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace UnityCoder.CreatureForge.EditorTools
{
    [CustomEditor(typeof(CreatureForge))]
    [NoAutoStaticsCleanup] // statics are immutable tables / caches / editor UI state — nothing to reset
    public class CreatureForgeEditor : Editor
    {
        static bool sculpt = true, placingActive, foldPaint = true, foldPresets, foldBake = true, foldRaw;
        static PartType placing;
        static int selNode = -1, selPart = -1, seed = 1;
        static readonly BakeSettings bake = new BakeSettings();

        static readonly Color SpineCol = new Color(1f, 0.82f, 0.25f), RootCol = new Color(1f, 0.37f, 0.64f), JointCol = new Color(0.23f, 0.82f, 0.77f);

        readonly List<HandleRef> handles = new List<HandleRef>();
        Grab grab;
        Plane grabPlane;
        bool pendingFull;
        double lastChange;
        CreatureDesignAsset preset;

        CreatureForge F { get { return (CreatureForge)target; } }

        void OnEnable()
        {
            EditorApplication.update += Tick;
            Undo.undoRedoPerformed += OnUndoRedo;
            if (target != null && (string.IsNullOrEmpty(bake.name) || bake.name == "Creature")) bake.name = F.name;
        }

        void OnDisable()
        {
            EditorApplication.update -= Tick;
            Undo.undoRedoPerformed -= OnUndoRedo;
            placingActive = false;
        }

        void OnUndoRedo()
        {
            if (F == null) return;
            F.Rebuild();
            Repaint();
            SceneView.RepaintAll();
        }

        void Tick()
        {
            if (!pendingFull || GUIUtility.hotControl != 0 || EditorApplication.timeSinceStartup - lastChange < 0.25) return;
            pendingFull = false;
            if (F != null) { F.Rebuild(); SceneView.RepaintAll(); Repaint(); }
        }

        void Record(string label) { Undo.RecordObject(F, label); }

        void Changed(bool preview)
        {
            EditorUtility.SetDirty(F);
            F.Rebuild(preview);
            pendingFull = preview;
            lastChange = EditorApplication.timeSinceStartup;
            SceneView.RepaintAll();
            Repaint();
        }

        Grab SelectedGrab()
        {
            var d = F.design;
            if (selNode >= 0) { var n = d.Node(selNode); if (n != null) return new Grab { kind = HandleKind.Spine, node = n }; }
            if (selPart >= 0) { var p = d.Part(selPart); if (p != null) return new Grab { kind = HandleKind.Root, part = p }; }
            return null;
        }

        static void Select(Grab g)
        {
            selNode = g != null && g.node != null ? g.node.id : -1;
            selPart = g != null && g.part != null ? g.part.id : -1;
        }

        static void Header(string label)
        {
            EditorGUILayout.Space(6f);
            EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
        }

        // ================================================================== inspector

        public override void OnInspectorGUI()
        {
            var f = F; var d = f.design;
            EditorGUILayout.LabelField(f.VertexCount.ToString("N0") + " verts · " + f.TriangleCount.ToString("N0") + " tris · " +
                (f.Bones != null ? f.Bones.Length : 0) + " bones · " + f.BuildMilliseconds.ToString("0") + " ms", EditorStyles.miniLabel);

            EditorGUILayout.BeginHorizontal();
            bool sc = GUILayout.Toggle(sculpt, new GUIContent(" Sculpt in Scene View", "Scene-view clicks edit the creature (pull body, place parts). Turn off to select other objects."), "Button", GUILayout.Height(24f));
            if (sc != sculpt) { sculpt = sc; SceneView.RepaintAll(); }
            if (GUILayout.Button("Frame", GUILayout.Width(64f), GUILayout.Height(24f)) && f.Renderer != null && SceneView.lastActiveSceneView != null)
                SceneView.lastActiveSceneView.Frame(f.Renderer.bounds, false);
            EditorGUILayout.EndHorizontal();

            Header("Parts — click one, then click the body (Shift = place several)");
            for (int row = 0; row < 2; row++)
            {
                EditorGUILayout.BeginHorizontal();
                for (int c = 0; c < 3; c++)
                {
                    var t = (PartType)(row * 3 + c);
                    bool on = placingActive && placing == t;
                    if (GUILayout.Toggle(on, t.ToString(), "Button", GUILayout.Height(22f)) != on)
                    {
                        placingActive = !on; placing = t;
                        SceneView.RepaintAll();
                    }
                }
                EditorGUILayout.EndHorizontal();
            }

            Header("Spine");
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Head end")) { Record("Add head node"); var n = CreatureEditOps.AddEnd(d, true); if (n != null) selNode = n.id; Changed(false); }
            if (GUILayout.Button("+ Tail end")) { Record("Add tail node"); var n = CreatureEditOps.AddEnd(d, false); if (n != null) selNode = n.id; Changed(false); }
            GUI.enabled = selNode >= 0 && d.Node(selNode) != null;
            if (GUILayout.Button("Split")) { Record("Split node"); var n = CreatureEditOps.Split(d, selNode); if (n != null) selNode = n.id; Changed(false); }
            if (GUILayout.Button("Remove")) { Record("Remove node"); if (CreatureEditOps.RemoveNode(d, selNode)) selNode = -1; Changed(false); }
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();

            Header("Selection");
            var sg = SelectedGrab();
            EditorGUILayout.LabelField(CreatureEditOps.Describe(d, sg));
            if (sg != null && sg.part != null)
            {
                bool m = EditorGUILayout.Toggle("Mirror (symmetric pair)", sg.part.mirror);
                if (m != sg.part.mirror) { Record("Mirror"); sg.part.mirror = m; Changed(false); }
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Duplicate")) { Record("Duplicate part"); var c = CreatureEditOps.DuplicatePart(d, sg.part.id); if (c != null) selPart = c.id; Changed(false); }
                if (GUILayout.Button("Delete")) DeleteSelected();
                EditorGUILayout.EndHorizontal();
            }
            else if (sg != null && GUILayout.Button("Delete node")) DeleteSelected();

            Header("Shape");
            EditorGUI.BeginChangeCheck();
            float blend = EditorGUILayout.Slider("Blend", d.blend, 0.01f, 0.25f);
            int res = EditorGUILayout.IntSlider("Resolution", f.resolution, 24, 200);
            int pres = EditorGUILayout.IntSlider("Preview Resolution", f.previewResolution, 16, 64);
            var mat = (Material)EditorGUILayout.ObjectField(new GUIContent("Material", "Empty = bundled vertex-colour URP shader"), f.material, typeof(Material), false);
            if (EditorGUI.EndChangeCheck()) { Record("Shape"); d.blend = blend; f.resolution = res; f.previewResolution = pres; f.material = mat; Changed(true); }

            foldPaint = EditorGUILayout.Foldout(foldPaint, "Paint", true);
            if (foldPaint)
            {
                var p = d.paint;
                EditorGUI.BeginChangeCheck();
                var skin = EditorGUILayout.ColorField("Skin", p.skin);
                var belly = EditorGUILayout.ColorField("Belly", p.belly);
                var pat = EditorGUILayout.ColorField("Pattern", p.pattern);
                var acc = EditorGUILayout.ColorField("Claws / Horns", p.accent);
                var iris = EditorGUILayout.ColorField("Iris", p.iris);
                var pt = (PatternType)EditorGUILayout.EnumPopup("Pattern Type", p.patternType);
                float ps = EditorGUILayout.Slider("Pattern Scale", p.patternScale, 0.4f, 3f);
                if (EditorGUI.EndChangeCheck())
                {
                    Record("Paint");
                    p.skin = skin; p.belly = belly; p.pattern = pat; p.accent = acc; p.iris = iris; p.patternType = pt; p.patternScale = ps;
                    Changed(true);
                }
            }

            Header("Generate");
            EditorGUILayout.BeginHorizontal();
            seed = EditorGUILayout.IntField("Seed", seed);
            if (GUILayout.Button("Random", GUILayout.Width(70f))) { seed++; Record("Random creature"); f.design = CreatureGenerator.Random(seed); Select(null); Changed(false); }
            if (GUILayout.Button("Blob", GUILayout.Width(50f))) { Record("New blob"); f.design = CreatureGenerator.Blob(); Select(null); Changed(false); }
            EditorGUILayout.EndHorizontal();

            foldPresets = EditorGUILayout.Foldout(foldPresets, "Presets & JSON", true);
            if (foldPresets) PresetsGUI(f);

            foldBake = EditorGUILayout.Foldout(foldBake, "Bake Prefab (standalone)", true);
            if (foldBake) BakeGUI(f);

            foldRaw = EditorGUILayout.Foldout(foldRaw, "Raw design data", true);
            if (foldRaw)
            {
                serializedObject.Update();
                EditorGUILayout.PropertyField(serializedObject.FindProperty("design"), true);
                if (serializedObject.ApplyModifiedProperties()) f.Rebuild();
            }
        }

        void PresetsGUI(CreatureForge f)
        {
            EditorGUILayout.BeginHorizontal();
            preset = (CreatureDesignAsset)EditorGUILayout.ObjectField(preset, typeof(CreatureDesignAsset), false);
            GUI.enabled = preset != null;
            if (GUILayout.Button("Load", GUILayout.Width(50f))) { Record("Load preset"); f.design = preset.design.Clone(); Select(null); Changed(false); }
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Save Preset…"))
            {
                string path = EditorUtility.SaveFilePanelInProject("Save creature preset", f.name, "asset", "Save the design as a CreatureDesignAsset");
                if (!string.IsNullOrEmpty(path))
                {
                    var a = AssetDatabase.LoadAssetAtPath<CreatureDesignAsset>(path);
                    if (a == null) { a = CreateInstance<CreatureDesignAsset>(); a.design = f.design.Clone(); AssetDatabase.CreateAsset(a, path); }
                    else { Undo.RecordObject(a, "Overwrite preset"); a.design = f.design.Clone(); EditorUtility.SetDirty(a); }
                    AssetDatabase.SaveAssets();
                    preset = a;
                    EditorGUIUtility.PingObject(a);
                }
            }
            if (GUILayout.Button("Import .json…"))
            {
                string path = EditorUtility.OpenFilePanel("Import Creature Forge design", "", "json");
                if (!string.IsNullOrEmpty(path))
                {
                    try { var nd = CreatureDesign.FromWebJson(File.ReadAllText(path)); Record("Import json"); f.design = nd; Select(null); Changed(false); }
                    catch (System.Exception ex) { EditorUtility.DisplayDialog("Creature Forge", "Could not import:\n" + ex.Message, "OK"); }
                }
            }
            if (GUILayout.Button("Export .json…"))
            {
                string path = EditorUtility.SaveFilePanel("Export Creature Forge design", "", f.name + ".json", "json");
                if (!string.IsNullOrEmpty(path)) File.WriteAllText(path, f.ToJson());
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.HelpBox("The .json format is shared with the Creature Forge web tool, so designs move both ways.", MessageType.None);
        }

        void BakeGUI(CreatureForge f)
        {
            bake.name = EditorGUILayout.TextField("Name", bake.name);
            EditorGUILayout.BeginHorizontal();
            bake.folder = EditorGUILayout.TextField("Output Folder", bake.folder);
            if (GUILayout.Button("…", GUILayout.Width(24f)))
            {
                string abs = EditorUtility.OpenFolderPanel("Bake output folder", Application.dataPath, "");
                if (!string.IsNullOrEmpty(abs) && abs.Replace('\\', '/').StartsWith(Application.dataPath.Replace('\\', '/')))
                    bake.folder = "Assets" + abs.Replace('\\', '/').Substring(Application.dataPath.Length);
            }
            EditorGUILayout.EndHorizontal();
            bake.resolution = EditorGUILayout.IntSlider("Resolution", bake.resolution, 24, 200);
            bake.animation = (BakeAnimation)EditorGUILayout.EnumPopup(new GUIContent("Animation",
                "Baked Clips: Idle + Walk AnimationClips and an Animator Controller (float 'Speed' 0..1) — no Creature Forge scripts.\n" +
                "Procedural Scripts: adds CreatureProceduralAnimator (+ Look) from this package.\nNone: rig only."), bake.animation);
            if (bake.animation == BakeAnimation.ProceduralScripts) bake.addLook = EditorGUILayout.Toggle("Add Look-At", bake.addLook);
            bake.saveJson = EditorGUILayout.Toggle(new GUIContent("Save design .json", "Keeps the design next to the prefab so you can edit and re-bake later."), bake.saveJson);
            if (GUILayout.Button("BAKE PREFAB", GUILayout.Height(30f)))
            {
                var prefab = CreatureBaker.Bake(f.design, bake);
                if (prefab != null) { EditorGUIUtility.PingObject(prefab); Debug.Log("[CreatureForge] Baked " + AssetDatabase.GetAssetPath(prefab), prefab); }
            }
            EditorGUILayout.HelpBox(bake.animation == BakeAnimation.ProceduralScripts
                ? "The prefab references CreatureProceduralAnimator / CreatureLook from this package."
                : "Mesh, material, clips, controller and prefab go into " + bake.folder + "/" + CreatureBaker.SafeName(bake.name) +
                  ", the shader into " + bake.folder + "/Shaders — nothing references the Creature Forge folder.", MessageType.None);
        }

        void DeleteSelected()
        {
            var d = F.design;
            if (selPart >= 0) { Record("Delete part"); CreatureEditOps.DeletePart(d, selPart); selPart = -1; Changed(false); }
            else if (selNode >= 0) { Record("Remove node"); if (CreatureEditOps.RemoveNode(d, selNode)) selNode = -1; Changed(false); }
        }

        // ================================================================== scene view

        int NearestHandle(Vector2 mouse, Transform tf)
        {
            int best = -1; float bd = 10f;
            for (int i = 0; i < handles.Count; i++)
            {
                float dd = Vector2.Distance(HandleUtility.WorldToGUIPoint(tf.TransformPoint(handles[i].pos)), mouse);
                if (dd < bd) { bd = dd; best = i; }
            }
            return best;
        }

        void OnSceneGUI()
        {
            var f = F;
            if (f == null || f.Model == null || f.Model.IsEmpty) return;
            var e = Event.current; var tf = f.transform; var d = f.design;
            int ctrl = GUIUtility.GetControlID("CreatureForgeSculpt".GetHashCode(), FocusType.Passive);
            bool active = sculpt || placingActive;
            if (active && e.type == EventType.Layout) HandleUtility.AddDefaultControl(ctrl);

            CreatureEditOps.GetHandles(d, handles);
            Ray wr = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            Vector3 lo = tf.InverseTransformPoint(wr.origin), ld = tf.InverseTransformDirection(wr.direction).normalized;

            if (e.type == EventType.MouseDown && e.button == 0 && !e.alt)
            {
                int hi = NearestHandle(e.mousePosition, tf);
                if (hi >= 0) { Select(CreatureEditOps.FromHandle(d, handles[hi])); Repaint(); }
            }

            if (e.type == EventType.ScrollWheel && !e.alt)
            {
                Grab t = null;
                int hi = NearestHandle(e.mousePosition, tf);
                SdfHit hit;
                if (hi >= 0) t = CreatureEditOps.FromHandle(d, handles[hi]);
                else if (active && f.Model.Raymarch(lo, ld, false, out hit)) t = CreatureEditOps.FromHit(d, f.Model, hit);
                if (t != null)
                {
                    Record("Resize");
                    CreatureEditOps.Scale(t, e.delta.y < 0f ? 1.07f : 1f / 1.07f, e.shift);
                    Select(t);
                    Changed(true);
                    e.Use();
                }
            }

            if (e.type == EventType.KeyDown && active)
            {
                if (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace) { DeleteSelected(); e.Use(); }
                else if (e.keyCode == KeyCode.Escape) { placingActive = false; Select(null); Repaint(); e.Use(); }
            }

            DrawLines(tf, d);
            foreach (var h in handles) DoHandle(h, tf, lo, ld, e);

            switch (e.GetTypeForControl(ctrl))
            {
                case EventType.MouseDown:
                    if (!active || HandleUtility.nearestControl != ctrl || e.button != 0 || e.alt) break;
                    if (placingActive)
                    {
                        Record("Place " + placing);
                        var p = CreatureEditOps.Place(d, f.Model, placing, lo, ld);
                        if (p != null) { selPart = p.id; selNode = -1; if (!e.shift) placingActive = false; Changed(false); }
                        e.Use();
                        break;
                    }
                    SdfHit bodyHit;
                    if (f.Model.Raymarch(lo, ld, false, out bodyHit))
                    {
                        grab = CreatureEditOps.FromHit(d, f.Model, bodyHit);
                        if (grab != null)
                        {
                            Record("Pull body");
                            Select(grab);
                            grab.chain = e.shift;
                            var cam = SceneView.currentDrawingSceneView != null ? SceneView.currentDrawingSceneView.camera : Camera.current;
                            grabPlane = new Plane(tf.InverseTransformDirection(cam.transform.forward), grab.start);
                            GUIUtility.hotControl = ctrl;
                            e.Use();
                        }
                    }
                    else { Select(null); Repaint(); }
                    break;

                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != ctrl || grab == null) break;
                    Record("Pull body");
                    float enter;
                    if (grab.kind == HandleKind.Root) CreatureEditOps.SlideRoot(d, f.Model, grab.part, grab.side, lo, ld);
                    else if (grabPlane.Raycast(new Ray(lo, ld), out enter)) CreatureEditOps.DragTo(d, grab, lo + ld * enter);
                    Changed(true);
                    e.Use();
                    break;

                case EventType.MouseUp:
                    if (GUIUtility.hotControl != ctrl) break;
                    GUIUtility.hotControl = 0;
                    grab = null;
                    pendingFull = true; lastChange = 0;
                    e.Use();
                    break;
            }

            if (placingActive)
            {
                Handles.BeginGUI();
                GUI.Label(new Rect(10f, 10f, 360f, 22f), "Click the body to place " + placing + "   (Shift = several, Esc = cancel)", EditorStyles.helpBox);
                Handles.EndGUI();
            }
        }

        void DrawLines(Transform tf, CreatureDesign d)
        {
            Handles.color = new Color(1f, 1f, 1f, 0.45f);
            var pts = new Vector3[d.spine.Count];
            for (int i = 0; i < pts.Length; i++) pts[i] = tf.TransformPoint(d.spine[i].p);
            if (pts.Length > 1) Handles.DrawAAPolyLine(2.5f, pts);
            foreach (var p in d.parts)
            {
                if (p.joints.Count < 2 || d.Node(p.node) == null) continue;
                for (int s = 0; s < (d.IsMirrored(p) ? 2 : 1); s++)
                {
                    var jp = new Vector3[p.joints.Count];
                    for (int j = 0; j < jp.Length; j++) jp[j] = tf.TransformPoint(d.JointPos(p, j, s == 0 ? 1f : -1f));
                    Handles.DrawAAPolyLine(2f, jp);
                }
            }
        }

        void DoHandle(HandleRef h, Transform tf, Vector3 lo, Vector3 ld, Event e)
        {
            Vector3 wp = tf.TransformPoint(h.pos);
            float size = HandleUtility.GetHandleSize(wp) * (h.kind == HandleKind.Spine ? 0.075f : 0.06f);
            bool sel = h.kind == HandleKind.Spine ? h.nodeId == selNode : h.partId == selPart;
            Handles.color = sel ? Color.white : h.kind == HandleKind.Spine ? SpineCol : h.kind == HandleKind.Root ? RootCol : JointCol;
            EditorGUI.BeginChangeCheck();
            Vector3 nw = Handles.FreeMoveHandle(wp, size, Vector3.zero, Handles.SphereHandleCap);
            if (!EditorGUI.EndChangeCheck()) return;

            Record("Move " + h.kind);
            var d = F.design;
            Vector3 delta = tf.InverseTransformPoint(nw) - h.pos;
            if (h.kind == HandleKind.Spine)
            {
                var n = d.Node(h.nodeId);
                if (n != null) n.p = new Vector3(n.p.x, n.p.y + delta.y, n.p.z + delta.z);
            }
            else
            {
                var p = d.Part(h.partId);
                if (p == null) return;
                delta.x *= h.side;
                if (h.kind == HandleKind.Root)
                {
                    if (!CreatureEditOps.SlideRoot(d, F.Model, p, h.side, lo, ld))
                        foreach (var j in p.joints) j.o += delta;
                }
                else
                    for (int j = h.joint; j < (e.shift ? p.joints.Count : h.joint + 1); j++) p.joints[j].o += delta;
            }
            Changed(true);
        }
    }

    static class CreatureForgeMenu
    {
        [MenuItem("GameObject/3D Object/Creature Forge Creature", false, 10)]
        static void Create(MenuCommand cmd)
        {
            var go = new GameObject("Creature");
            GameObjectUtility.SetParentAndAlign(go, cmd.context as GameObject);
            if (cmd.context == null && SceneView.lastActiveSceneView != null)
            {
                var piv = SceneView.lastActiveSceneView.pivot;
                go.transform.position = new Vector3(piv.x, 0f, piv.z);
            }
            var f = go.AddComponent<CreatureForge>();
            f.design = CreatureGenerator.Random(Random.Range(1, 100000));
            Undo.RegisterCreatedObjectUndo(go, "Create creature");
            Selection.activeGameObject = go;
        }
    }
}
