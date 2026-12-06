// Creature Forge — in-game creature editor (IMGUI, no extra packages; works with either input system).
// Add next to a CreatureForge component. Players pull the body, scroll to fatten, place parts, paint,
// randomize, save/load slots, then press Finish to freeze it into a plain skinned character.
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Events;
using Unity.Scripting.LifecycleManagement;

namespace UnityCoder.CreatureForge
{
    [AddComponentMenu("Creature Forge/Creature Runtime Customizer")]
    [NoAutoStaticsCleanup] // statics are immutable tables / caches / editor UI state — nothing to reset
    public class CreatureRuntimeCustomizer : MonoBehaviour
    {
        [Tooltip("Camera used for picking (default: Camera.main).")]
        public Camera cam;
        [Tooltip("Right-drag orbits around the creature, wheel zooms when not over the creature.")]
        public bool orbitCamera = true;
        public bool panelOpen = true;
        public bool showHandles = true;
        [Range(0.75f, 2.5f)] public float uiScale = 1f;
        [Tooltip("On Finish: keep mesh + bones as a plain skinned character and remove the editing components.")]
        public bool freezeOnFinish = true;
        [Range(0, 9)] public int saveSlots = 3;
        public UnityEvent onFinished = new UnityEvent();

        CreatureForge forge;
        CreatureProceduralAnimator anim;
        readonly List<HandleRef> handles = new List<HandleRef>();
        readonly List<string> undo = new List<string>(), redo = new List<string>();
        Grab grab, selection;
        Plane dragPlane;
        bool placingActive, orbiting, needFull, walkPreview;
        PartType placing;
        float lastChange, lastUndoPush = -10f;
        float yaw = 215f, pitch = 15f, dist = 4.5f;
        Vector3 orbitTarget;
        int paintTarget, seed = 1;
        string seedText = "1", status = "";
        Vector2 scroll;
        GUIStyle title, small;

        static readonly string[] PaintNames = { "Skin", "Belly", "Pattern", "Claws", "Iris" };
        static readonly string[] PatternNames = { "None", "Stripes", "Spots", "Tiger" };

        void Awake()
        {
            forge = GetComponent<CreatureForge>();
            anim = GetComponent<CreatureProceduralAnimator>();
            if (cam == null) cam = Camera.main;
            if (forge == null) { Debug.LogError("[CreatureForge] CreatureRuntimeCustomizer needs a CreatureForge component.", this); enabled = false; }
        }

        void Start() { Frame(); }

        void Update()
        {
            if (needFull && grab == null && Time.unscaledTime - lastChange > 0.3f) { needFull = false; forge.Rebuild(); }
            if (anim != null)
            {
                anim.enabled = walkPreview;
                anim.speedSource = CreatureProceduralAnimator.SpeedSource.Manual;
                anim.manualSpeed = walkPreview ? anim.fullWalkSpeed : 0f;
            }
        }

        void LateUpdate()
        {
            if (!orbitCamera || cam == null) return;
            cam.transform.position = orbitTarget + transform.rotation * Quaternion.Euler(pitch, yaw, 0f) * new Vector3(0f, 0f, -dist);
            cam.transform.LookAt(orbitTarget, Vector3.up);
        }

        public void Frame()
        {
            if (forge == null || forge.design.spine.Count == 0) return;
            Vector3 c = Vector3.zero; float len = 0f;
            var sp = forge.design.spine;
            for (int i = 0; i < sp.Count; i++) { c += sp[i].p; if (i > 0) len += Vector3.Distance(sp[i].p, sp[i - 1].p); }
            c /= sp.Count; c.y *= 0.8f;
            orbitTarget = transform.TransformPoint(c);
            dist = Mathf.Max(2.5f, len * 2.2f);
        }

        // ------------------------------------------------------------------ undo / change

        void PushUndo()
        {
            undo.Add(JsonUtility.ToJson(forge.design));
            if (undo.Count > 60) undo.RemoveAt(0);
            redo.Clear();
            lastUndoPush = Time.unscaledTime;
        }

        void RecordCoalesced() { if (Time.unscaledTime - lastUndoPush > 0.5f) PushUndo(); else lastUndoPush = Time.unscaledTime; }

        void Changed(bool preview)
        {
            if (preview) { forge.Rebuild(true); needFull = true; lastChange = Time.unscaledTime; }
            else { needFull = false; forge.Rebuild(); }
        }

        void Undo() { Swap(undo, redo); }
        void Redo() { Swap(redo, undo); }

        void Swap(List<string> from, List<string> to)
        {
            if (from.Count == 0) return;
            to.Add(JsonUtility.ToJson(forge.design));
            forge.design = JsonUtility.FromJson<CreatureDesign>(from[from.Count - 1]);
            from.RemoveAt(from.Count - 1);
            selection = null; grab = null;
            forge.Rebuild();
        }

        // ------------------------------------------------------------------ GUI

        void OnGUI()
        {
            if (forge == null) return;
            if (title == null)
            {
                title = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold };
                title.normal.textColor = new Color(0.65f, 0.89f, 0.18f);
                small = new GUIStyle(GUI.skin.label) { fontSize = 10, wordWrap = true };
                small.normal.textColor = new Color(0.65f, 0.68f, 0.63f);
            }
            var e = Event.current;
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1f));
            float sw = Screen.width / uiScale, sh = Screen.height / uiScale;
            Rect panel = new Rect(8f, 8f, 284f, sh - 16f);
            Rect toggle = new Rect(panelOpen ? 298f : 8f, 8f, 28f, 28f);
            CreatureEditOps.GetHandles(forge.design, handles);

            if (!(panelOpen && panel.Contains(e.mousePosition)) && !toggle.Contains(e.mousePosition)) SceneInput(e);
            if (e.type == EventType.Repaint && showHandles && !walkPreview) DrawHandles();

            if (GUI.Button(toggle, panelOpen ? "<" : ">")) panelOpen = !panelOpen;
            if (panelOpen)
            {
                GUILayout.BeginArea(panel, GUI.skin.box);
                scroll = GUILayout.BeginScrollView(scroll);
                Panel();
                GUILayout.EndScrollView();
                GUILayout.EndArea();
            }
            if (placingActive)
                GUI.Label(new Rect(sw * 0.5f - 170f, 10f, 340f, 24f), "Click the body to place " + placing + "   (Shift = several, Esc = cancel)", GUI.skin.box);
            GUI.matrix = old;
        }

        Vector2 ScreenPoint(Vector2 guiPos) { return new Vector2(guiPos.x * uiScale, Screen.height - guiPos.y * uiScale); }

        int PickHandle(Vector2 sp)
        {
            if (!showHandles || walkPreview) return -1;
            int best = -1; float bd = 12f * uiScale;
            for (int i = 0; i < handles.Count; i++)
            {
                Vector3 s = cam.WorldToScreenPoint(transform.TransformPoint(handles[i].pos));
                if (s.z < 0f) continue;
                float d = Vector2.Distance(new Vector2(s.x, s.y), sp);
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        Grab TargetAt(Vector2 sp, Vector3 lo, Vector3 ld)
        {
            int hi = PickHandle(sp);
            if (hi >= 0) return CreatureEditOps.FromHandle(forge.design, handles[hi]);
            SdfHit hit;
            return forge.Model.Raymarch(lo, ld, false, out hit) ? CreatureEditOps.FromHit(forge.design, forge.Model, hit) : null;
        }

        void SceneInput(Event e)
        {
            if (cam == null || forge.Model == null || forge.Model.IsEmpty) return;
            Vector2 sp = ScreenPoint(e.mousePosition);
            Ray wr = cam.ScreenPointToRay(sp);
            Vector3 lo = transform.InverseTransformPoint(wr.origin), ld = transform.InverseTransformDirection(wr.direction).normalized;
            var d = forge.design;

            switch (e.type)
            {
                case EventType.MouseDown:
                    if (e.button == 0 && !walkPreview)
                    {
                        if (placingActive)
                        {
                            PushUndo();
                            var p = CreatureEditOps.Place(d, forge.Model, placing, lo, ld);
                            if (p != null)
                            {
                                selection = new Grab { kind = HandleKind.Root, part = p };
                                if (!e.shift) placingActive = false;
                                Changed(false);
                            }
                            else undo.RemoveAt(undo.Count - 1);
                            e.Use();
                            return;
                        }
                        var g = TargetAt(sp, lo, ld);
                        selection = g;
                        if (g != null)
                        {
                            PushUndo();
                            grab = g; g.chain = e.shift;
                            dragPlane = new Plane(transform.InverseTransformDirection(cam.transform.forward), g.start);
                            e.Use();
                        }
                    }
                    else if (e.button == 1 && orbitCamera) { orbiting = true; e.Use(); }
                    break;

                case EventType.MouseDrag:
                    if (grab != null)
                    {
                        float enter;
                        if (grab.kind == HandleKind.Root) CreatureEditOps.SlideRoot(d, forge.Model, grab.part, grab.side, lo, ld);
                        else if (dragPlane.Raycast(new Ray(lo, ld), out enter)) CreatureEditOps.DragTo(d, grab, lo + ld * enter);
                        Changed(true);
                        e.Use();
                    }
                    else if (orbiting)
                    {
                        yaw += e.delta.x * 0.3f;
                        pitch = Mathf.Clamp(pitch + e.delta.y * 0.3f, -10f, 80f);
                        e.Use();
                    }
                    break;

                case EventType.MouseUp:
                    if (grab != null) { grab = null; needFull = true; lastChange = -1f; e.Use(); }
                    orbiting = false;
                    break;

                case EventType.ScrollWheel:
                {
                    var t = walkPreview ? null : TargetAt(sp, lo, ld);
                    if (t != null)
                    {
                        RecordCoalesced();
                        CreatureEditOps.Scale(t, e.delta.y < 0f ? 1.07f : 1f / 1.07f, e.shift);
                        selection = t;
                        Changed(true);
                        e.Use();
                    }
                    else if (orbitCamera) { dist = Mathf.Clamp(dist * (1f + e.delta.y * 0.04f), 0.5f, 40f); e.Use(); }
                    break;
                }

                case EventType.KeyDown:
                    if (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace) { DeleteSelected(); e.Use(); }
                    else if (e.keyCode == KeyCode.Escape) { placingActive = false; selection = null; e.Use(); }
                    else if ((e.control || e.command) && e.keyCode == KeyCode.Z) { if (e.shift) Redo(); else Undo(); e.Use(); }
                    else if ((e.control || e.command) && e.keyCode == KeyCode.Y) { Redo(); e.Use(); }
                    break;
            }
        }

        bool IsSelected(HandleRef h)
        {
            if (selection == null) return false;
            if (selection.node != null) return h.kind == HandleKind.Spine && h.nodeId == selection.node.id;
            return h.kind != HandleKind.Spine && selection.part != null && h.partId == selection.part.id;
        }

        void DrawHandles()
        {
            var tex = Texture2D.whiteTexture;
            Color prev = GUI.color;
            foreach (var h in handles)
            {
                Vector3 s = cam.WorldToScreenPoint(transform.TransformPoint(h.pos));
                if (s.z < 0f) continue;
                Vector2 g = new Vector2(s.x / uiScale, (Screen.height - s.y) / uiScale);
                Color c = IsSelected(h) ? Color.white : h.kind == HandleKind.Spine ? new Color(1f, 0.82f, 0.25f) : h.kind == HandleKind.Root ? new Color(1f, 0.37f, 0.64f) : new Color(0.23f, 0.82f, 0.77f);
                GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(g.x - 6f, g.y - 6f, 12f, 12f), tex);
                GUI.color = c; GUI.DrawTexture(new Rect(g.x - 4f, g.y - 4f, 8f, 8f), tex);
            }
            GUI.color = prev;
        }

        void Section(string label) { GUILayout.Space(6f); GUILayout.Label(label, small); }

        float Slider(string label, float v, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(64f));
            float r = GUILayout.HorizontalSlider(v, min, max);
            GUILayout.Label(r.ToString("0.00"), GUILayout.Width(34f));
            GUILayout.EndHorizontal();
            return r;
        }

        Color GetPaint(int i)
        {
            var p = forge.design.paint;
            switch (i) { case 0: return p.skin; case 1: return p.belly; case 2: return p.pattern; case 3: return p.accent; default: return p.iris; }
        }

        void SetPaint(int i, Color c)
        {
            var p = forge.design.paint;
            switch (i) { case 0: p.skin = c; break; case 1: p.belly = c; break; case 2: p.pattern = c; break; case 3: p.accent = c; break; default: p.iris = c; break; }
        }

        void Panel()
        {
            var d = forge.design;
            GUILayout.Label("CREATURE FORGE", title);
            GUILayout.Label(forge.VertexCount + " verts · " + forge.TriangleCount + " tris · " + forge.BuildMilliseconds.ToString("0") + " ms", small);

            Section("PARTS — pick one, then click the body");
            GUILayout.BeginHorizontal();
            for (int i = 0; i < 6; i++)
            {
                if (i == 3) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                var t = (PartType)i;
                bool on = placingActive && placing == t;
                if (GUILayout.Toggle(on, t.ToString(), "Button") != on) { placingActive = !on; placing = t; }
            }
            GUILayout.EndHorizontal();

            Section("SPINE — drag body, scroll = thickness");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Head")) { PushUndo(); CreatureEditOps.AddEnd(d, true); Changed(false); }
            if (GUILayout.Button("+ Tail")) { PushUndo(); CreatureEditOps.AddEnd(d, false); Changed(false); }
            GUI.enabled = selection != null && selection.node != null;
            if (GUILayout.Button("Split")) { PushUndo(); var n = CreatureEditOps.Split(d, selection.node.id); selection = n != null ? new Grab { kind = HandleKind.Spine, node = n } : null; Changed(false); }
            if (GUILayout.Button("Remove")) { PushUndo(); CreatureEditOps.RemoveNode(d, selection.node.id); selection = null; Changed(false); }
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            Section("SELECTION");
            GUILayout.Label(CreatureEditOps.Describe(d, selection));
            if (selection != null && selection.part != null)
            {
                bool m = GUILayout.Toggle(selection.part.mirror, " Mirror (symmetric pair)");
                if (m != selection.part.mirror) { PushUndo(); selection.part.mirror = m; Changed(false); }
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Duplicate")) { PushUndo(); var c = CreatureEditOps.DuplicatePart(d, selection.part.id); selection = new Grab { kind = HandleKind.Root, part = c }; Changed(false); }
                if (GUILayout.Button("Delete")) DeleteSelected();
                GUILayout.EndHorizontal();
            }

            Section("SHAPE");
            float bl = Slider("Blend", d.blend, 0.01f, 0.25f);
            if (bl != d.blend) { RecordCoalesced(); d.blend = bl; Changed(true); }

            Section("PAINT");
            paintTarget = GUILayout.Toolbar(paintTarget, PaintNames);
            Color pc = GetPaint(paintTarget);
            float H, S, V;
            Color.RGBToHSV(pc, out H, out S, out V);
            float h2 = Slider("Hue", H, 0f, 1f), s2 = Slider("Saturation", S, 0f, 1f), v2 = Slider("Value", V, 0f, 1f);
            Rect sw = GUILayoutUtility.GetRect(10f, 10f, GUILayout.ExpandWidth(true));
            Color prev = GUI.color; GUI.color = pc; GUI.DrawTexture(sw, Texture2D.whiteTexture); GUI.color = prev;
            if (h2 != H || s2 != S || v2 != V) { RecordCoalesced(); SetPaint(paintTarget, Color.HSVToRGB(h2, s2, v2)); Changed(true); }
            int pat = GUILayout.Toolbar((int)d.paint.patternType, PatternNames);
            if (pat != (int)d.paint.patternType) { PushUndo(); d.paint.patternType = (PatternType)pat; Changed(false); }
            float ps = Slider("Scale", d.paint.patternScale, 0.4f, 3f);
            if (ps != d.paint.patternScale) { RecordCoalesced(); d.paint.patternScale = ps; Changed(true); }

            Section("GENERATE");
            GUILayout.BeginHorizontal();
            seedText = GUILayout.TextField(seedText, GUILayout.Width(70f));
            if (GUILayout.Button("Random"))
            {
                int.TryParse(seedText, out seed); seed++; seedText = seed.ToString();
                PushUndo(); forge.design = CreatureGenerator.Random(seed); selection = null; forge.Rebuild(); Frame();
            }
            if (GUILayout.Button("New blob")) { PushUndo(); forge.design = CreatureGenerator.Blob(); selection = null; forge.Rebuild(); Frame(); }
            GUILayout.EndHorizontal();

            Section("PREVIEW");
            if (anim != null) walkPreview = GUILayout.Toggle(walkPreview, " Walk in place");
            else GUILayout.Label("Add CreatureProceduralAnimator to preview the walk.", small);

            if (saveSlots > 0)
            {
                Section("SAVE / LOAD");
                for (int i = 1; i <= saveSlots; i++)
                {
                    string path = SlotPath(i);
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("Slot " + i, GUILayout.Width(48f));
                    if (GUILayout.Button("Save")) { File.WriteAllText(path, forge.ToJson()); status = "Saved slot " + i; }
                    GUI.enabled = File.Exists(path);
                    if (GUILayout.Button("Load"))
                    {
                        try { PushUndo(); forge.LoadJson(File.ReadAllText(path)); selection = null; Frame(); status = "Loaded slot " + i; }
                        catch (System.Exception ex) { status = ex.Message; }
                    }
                    GUI.enabled = true;
                    GUILayout.EndHorizontal();
                }
                if (status.Length > 0) GUILayout.Label(status, small);
            }

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            GUI.enabled = undo.Count > 0; if (GUILayout.Button("Undo")) Undo();
            GUI.enabled = redo.Count > 0; if (GUILayout.Button("Redo")) Redo();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.Space(8f);
            if (GUILayout.Button("FINISH", GUILayout.Height(34f))) Finish();
            GUILayout.Label("Drag body = pull · Shift+drag joint = move chain · Wheel = fatten (Shift: whole part) · Right-drag = orbit · Del = delete", small);
        }

        string SlotPath(int i) { return Path.Combine(Application.persistentDataPath, "creature_slot" + i + ".json"); }

        void DeleteSelected()
        {
            if (selection == null) return;
            PushUndo();
            if (selection.part != null) CreatureEditOps.DeletePart(forge.design, selection.part.id);
            else if (!CreatureEditOps.RemoveNode(forge.design, selection.node.id)) undo.RemoveAt(undo.Count - 1);
            selection = null;
            Changed(false);
        }

        /// <summary>Ends customizing. With freezeOnFinish the creature becomes a plain skinned character.</summary>
        public void Finish()
        {
            walkPreview = false; placingActive = false; selection = null; grab = null;
            if (needFull) forge.Rebuild();
            if (anim != null) { anim.enabled = true; anim.speedSource = CreatureProceduralAnimator.SpeedSource.MeasureMovement; }
            onFinished.Invoke();
            if (freezeOnFinish) { Destroy(this); forge.Freeze(); }
            else enabled = false;
        }
    }
}
