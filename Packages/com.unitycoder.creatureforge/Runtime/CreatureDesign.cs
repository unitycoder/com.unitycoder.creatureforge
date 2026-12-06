// Creature Forge — design data (spine, parts, paint). Plain serializable data: lives inside the
// CreatureForge component, in CreatureDesignAsset presets, and as .json (same format as the web tool).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace UnityCoder.CreatureForge
{
    public enum PartType { Leg, Arm, Eye, Horn, Beak, Spike }
    public enum PatternType { None, Stripes, Spots, Tiger }

    [Serializable]
    public class SpineNode
    {
        public int id;
        public Vector3 p;
        public float r = 0.3f;
    }

    [Serializable]
    public class PartJoint
    {
        [Tooltip("Offset from the spine node the part is attached to (creature space).")]
        public Vector3 o;
        public float r = 0.1f;
    }

    [Serializable]
    public class CreaturePart
    {
        public int id;
        public PartType type;
        [Tooltip("Id of the spine node this part is attached to.")]
        public int node;
        public bool mirror = true;
        public List<PartJoint> joints = new List<PartJoint>();
        [Tooltip("Eyes: gaze direction.")]
        public Vector3 dir = Vector3.forward;
    }

    [Serializable]
    public class CreaturePaint
    {
        public Color skin = new Color(0.37f, 0.56f, 0.23f);
        public Color belly = new Color(0.85f, 0.81f, 0.6f);
        public Color pattern = new Color(0.17f, 0.29f, 0.13f);
        public Color accent = new Color(0.94f, 0.9f, 0.81f);
        public Color iris = new Color(0.95f, 0.65f, 0.09f);
        public PatternType patternType = PatternType.Spots;
        [Range(0.4f, 3f)] public float patternScale = 1.2f;
    }

    /// <summary>
    /// Creature space: +Z forward, +Y up, the creature's left is -X. The spine lives in the x = 0 plane,
    /// ordered tail (index 0) → head (last). Parts hang off spine nodes; mirrored parts get an x-flipped twin.
    /// </summary>
    [Serializable]
    [NoAutoStaticsCleanup] // statics are immutable tables / caches / editor UI state — nothing to reset
    public class CreatureDesign
    {
        public List<SpineNode> spine = new List<SpineNode>();
        public List<CreaturePart> parts = new List<CreaturePart>();
        public CreaturePaint paint = new CreaturePaint();
        [Range(0.01f, 0.25f)] public float blend = 0.08f;
        public int nextId = 1;

        static readonly string[] LegJ = { "UpperLeg", "LowerLeg", "Foot", "Toe" };
        static readonly string[] ArmJ = { "UpperArm", "ForeArm", "Hand", "Palm" };
        static readonly string[] EyeJ = { "Eye" };
        static readonly string[] HornJ = { "Horn", "HornMid", "HornTip" };
        static readonly string[] BeakJ = { "Beak", "BeakTip" };
        static readonly string[] SpikeJ = { "Spike", "SpikeTip" };

        public static string JointName(PartType t, int j)
        {
            string[] a;
            switch (t)
            {
                case PartType.Leg: a = LegJ; break;
                case PartType.Arm: a = ArmJ; break;
                case PartType.Eye: a = EyeJ; break;
                case PartType.Horn: a = HornJ; break;
                case PartType.Beak: a = BeakJ; break;
                default: a = SpikeJ; break;
            }
            return j < a.Length ? a[j] : "J" + j;
        }

        public int NewId() { return nextId++; }

        public SpineNode Node(int id)
        {
            for (int i = 0; i < spine.Count; i++) if (spine[i].id == id) return spine[i];
            return null;
        }

        public int NodeIndex(int id)
        {
            for (int i = 0; i < spine.Count; i++) if (spine[i].id == id) return i;
            return -1;
        }

        public CreaturePart Part(int id)
        {
            for (int i = 0; i < parts.Count; i++) if (parts[i].id == id) return parts[i];
            return null;
        }

        public bool IsMirrored(CreaturePart p)
        {
            var n = Node(p.node);
            return p.mirror && n != null && p.joints.Count > 0 && Mathf.Abs(n.p.x + p.joints[0].o.x) > 0.025f;
        }

        /// <summary>Joint position in creature space. side = -1 gives the mirrored twin.</summary>
        public Vector3 JointPos(CreaturePart p, int j, float side = 1f)
        {
            var w = Node(p.node).p + p.joints[j].o;
            w.x *= side;
            return w;
        }

        public void SetJointPos(CreaturePart p, int j, Vector3 pos) { p.joints[j].o = pos - Node(p.node).p; }

        /// <summary>Re-attach a part to the spine node closest to its root joint, keeping joint positions.</summary>
        public void Reattach(CreaturePart p, Vector3[] keepPositions = null)
        {
            var W = keepPositions ?? AllJointPos(p);
            SpineNode best = null; float bd = float.MaxValue;
            foreach (var n in spine)
            {
                float d = Vector3.Distance(n.p, W[0]) - n.r;
                if (d < bd) { bd = d; best = n; }
            }
            if (best == null) return;
            p.node = best.id;
            for (int j = 0; j < W.Length; j++) SetJointPos(p, j, W[j]);
        }

        public Vector3[] AllJointPos(CreaturePart p)
        {
            var W = new Vector3[p.joints.Count];
            for (int j = 0; j < W.Length; j++) W[j] = JointPos(p, j);
            return W;
        }

        /// <summary>Repairs ids and references after loading or hand-editing.</summary>
        public void Validate()
        {
            if (paint == null) paint = new CreaturePaint();
            int max = 0;
            var seen = new HashSet<int>();
            foreach (var n in spine) { if (n.id <= 0 || !seen.Add(n.id)) n.id = 0; max = Mathf.Max(max, n.id); }
            foreach (var p in parts) { if (p.id <= 0 || !seen.Add(p.id)) p.id = 0; max = Mathf.Max(max, p.id); }
            if (nextId <= max) nextId = max + 1;
            foreach (var n in spine) { if (n.id == 0) n.id = nextId++; n.p.x = 0f; n.r = Mathf.Max(0.01f, n.r); }
            foreach (var p in parts) if (p.id == 0) p.id = nextId++;
            parts.RemoveAll(p => p.joints == null || p.joints.Count == 0);
            if (spine.Count == 0) return;
            foreach (var p in parts)
            {
                if (Node(p.node) == null) p.node = spine[spine.Count / 2].id;
                foreach (var j in p.joints) j.r = Mathf.Max(0.003f, j.r);
                if (p.dir.sqrMagnitude < 1e-6f) p.dir = Vector3.forward;
            }
        }

        public CreatureDesign Clone() { return JsonUtility.FromJson<CreatureDesign>(JsonUtility.ToJson(this)); }

        // ------------------------------------------------------------------ web tool .json
        // The web tool works in glTF space (+X = creature's left); Unity's left is -X, so x is negated.

        public string ToWebJson(string name)
        {
            var sb = new StringBuilder(4096);
            sb.Append("{\"format\":\"creature-forge\",\"version\":1,\"name\":").Append(Json.Quote(name ?? "Creature"));
            sb.Append(",\"uid\":").Append(nextId).Append(",\"blend\":").Append(F(blend)).Append(",\"spine\":[");
            for (int i = 0; i < spine.Count; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append("{\"id\":").Append(spine[i].id).Append(",\"p\":").Append(V(spine[i].p)).Append(",\"r\":").Append(F(spine[i].r)).Append('}');
            }
            sb.Append("],\"parts\":[");
            for (int i = 0; i < parts.Count; i++)
            {
                var p = parts[i];
                if (i > 0) sb.Append(',');
                sb.Append("{\"id\":").Append(p.id).Append(",\"type\":\"").Append(p.type.ToString().ToLowerInvariant())
                  .Append("\",\"node\":").Append(p.node).Append(",\"mirror\":").Append(p.mirror ? "true" : "false").Append(",\"j\":[");
                for (int j = 0; j < p.joints.Count; j++)
                {
                    if (j > 0) sb.Append(',');
                    sb.Append("{\"o\":").Append(V(p.joints[j].o)).Append(",\"r\":").Append(F(p.joints[j].r)).Append('}');
                }
                sb.Append(']');
                if (p.type == PartType.Eye) sb.Append(",\"dir\":").Append(V(p.dir));
                sb.Append('}');
            }
            sb.Append("],\"paint\":{\"base\":").Append(Hex(paint.skin)).Append(",\"belly\":").Append(Hex(paint.belly))
              .Append(",\"detail\":").Append(Hex(paint.pattern)).Append(",\"accent\":").Append(Hex(paint.accent))
              .Append(",\"iris\":").Append(Hex(paint.iris)).Append(",\"pattern\":\"").Append(paint.patternType.ToString().ToLowerInvariant())
              .Append("\",\"scale\":").Append(F(paint.patternScale)).Append("}}");
            return sb.ToString();
        }

        public static CreatureDesign FromWebJson(string json)
        {
            var root = Json.Parse(json) as Dictionary<string, object>;
            if (root == null || !root.ContainsKey("spine")) throw new FormatException("Not a Creature Forge design (.json)");
            var d = new CreatureDesign();
            foreach (var o in (List<object>)root["spine"])
            {
                var n = (Dictionary<string, object>)o;
                d.spine.Add(new SpineNode { id = I(n["id"]), p = Vec(n["p"]), r = Fl(n["r"]) });
            }
            object po;
            if (root.TryGetValue("parts", out po) && po is List<object>)
                foreach (var o in (List<object>)po)
                {
                    var n = (Dictionary<string, object>)o;
                    var p = new CreaturePart
                    {
                        id = I(n["id"]),
                        type = (PartType)Enum.Parse(typeof(PartType), (string)n["type"], true),
                        node = I(n["node"]),
                        mirror = !n.ContainsKey("mirror") || (n["mirror"] is bool && (bool)n["mirror"]),
                    };
                    foreach (var jo in (List<object>)n["j"])
                    {
                        var j = (Dictionary<string, object>)jo;
                        p.joints.Add(new PartJoint { o = Vec(j["o"]), r = Fl(j["r"]) });
                    }
                    if (n.ContainsKey("dir") && n["dir"] != null) p.dir = Vec(n["dir"]);
                    d.parts.Add(p);
                }
            if (root.ContainsKey("blend")) d.blend = Fl(root["blend"]);
            if (root.ContainsKey("uid")) d.nextId = I(root["uid"]);
            object pa;
            if (root.TryGetValue("paint", out pa) && pa is Dictionary<string, object>)
            {
                var pd = (Dictionary<string, object>)pa;
                d.paint.skin = Col(pd, "base", d.paint.skin);
                d.paint.belly = Col(pd, "belly", d.paint.belly);
                d.paint.pattern = Col(pd, "detail", d.paint.pattern);
                d.paint.accent = Col(pd, "accent", d.paint.accent);
                d.paint.iris = Col(pd, "iris", d.paint.iris);
                if (pd.ContainsKey("pattern"))
                    try { d.paint.patternType = (PatternType)Enum.Parse(typeof(PatternType), (string)pd["pattern"], true); } catch (ArgumentException) { }
                if (pd.ContainsKey("scale")) d.paint.patternScale = Fl(pd["scale"]);
            }
            d.Validate();
            return d;
        }

        static string F(float v) { return v.ToString("0.#####", CultureInfo.InvariantCulture); }
        static string V(Vector3 v) { return "[" + F(-v.x) + "," + F(v.y) + "," + F(v.z) + "]"; }
        static string Hex(Color c) { return "\"#" + ColorUtility.ToHtmlStringRGB(c).ToLowerInvariant() + "\""; }
        static int I(object o) { return Convert.ToInt32(o, CultureInfo.InvariantCulture); }
        static float Fl(object o) { return (float)Convert.ToDouble(o, CultureInfo.InvariantCulture); }
        static Vector3 Vec(object o)
        {
            var l = (List<object>)o;
            return new Vector3(-Fl(l[0]), Fl(l[1]), Fl(l[2]));
        }
        static Color Col(Dictionary<string, object> d, string key, Color fallback)
        {
            object v; Color c;
            return d.TryGetValue(key, out v) && v is string && ColorUtility.TryParseHtmlString((string)v, out c) ? c : fallback;
        }
    }

    /// <summary>Minimal JSON reader (objects → Dictionary, arrays → List, numbers → double).</summary>
    public static class Json
    {
        public static object Parse(string s)
        {
            int i = 0;
            var v = Value(s, ref i);
            return v;
        }

        public static string Quote(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s)
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

        static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        static void Expect(string s, ref int i, char c)
        {
            Ws(s, ref i);
            if (i >= s.Length || s[i] != c) throw new FormatException("JSON: expected '" + c + "' at " + i);
            i++;
        }

        static object Value(string s, ref int i)
        {
            Ws(s, ref i);
            if (i >= s.Length) throw new FormatException("JSON: unexpected end");
            char c = s[i];
            if (c == '{')
            {
                i++;
                var d = new Dictionary<string, object>();
                Ws(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return d; }
                while (true)
                {
                    Ws(s, ref i);
                    string k = Str(s, ref i);
                    Expect(s, ref i, ':');
                    d[k] = Value(s, ref i);
                    Ws(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    Expect(s, ref i, '}');
                    return d;
                }
            }
            if (c == '[')
            {
                i++;
                var l = new List<object>();
                Ws(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return l; }
                while (true)
                {
                    l.Add(Value(s, ref i));
                    Ws(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    Expect(s, ref i, ']');
                    return l;
                }
            }
            if (c == '"') return Str(s, ref i);
            if (string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
            int st = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            if (st == i) throw new FormatException("JSON: unexpected '" + c + "' at " + i);
            return double.Parse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        static string Str(string s, ref int i)
        {
            Expect(s, ref i, '"');
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u': sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); i += 4; break;
                    default: sb.Append(e); break;
                }
            }
            throw new FormatException("JSON: unterminated string");
        }
    }
}
