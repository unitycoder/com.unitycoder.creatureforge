// Creature Forge — editing operations shared by the Scene-view tools and the runtime customizer.
// All positions are in creature (local) space.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityCoder.CreatureForge
{
    public enum HandleKind { Spine, Root, Joint }

    public struct HandleRef
    {
        public Vector3 pos;
        public HandleKind kind;
        public int nodeId, partId, joint;
        public float side;
    }

    /// <summary>An in-progress drag (body pull, handle drag) or wheel target.</summary>
    public sealed class Grab
    {
        public HandleKind kind;
        public SpineNode node;
        public CreaturePart part;
        public int joint;
        public float side = 1f;
        public bool chain;
        public Vector3 start, nodeStart;
        public Vector3[] offsets;
    }

    public static class CreatureEditOps
    {
        public static void GetHandles(CreatureDesign d, List<HandleRef> list)
        {
            list.Clear();
            foreach (var n in d.spine) list.Add(new HandleRef { pos = n.p, kind = HandleKind.Spine, nodeId = n.id, side = 1f });
            foreach (var p in d.parts)
            {
                if (d.Node(p.node) == null) continue;
                int sides = d.IsMirrored(p) ? 2 : 1;
                for (int s = 0; s < sides; s++)
                    for (int j = 0; j < p.joints.Count; j++)
                        list.Add(new HandleRef { pos = d.JointPos(p, j, s == 0 ? 1f : -1f), kind = j == 0 ? HandleKind.Root : HandleKind.Joint, partId = p.id, joint = j, side = s == 0 ? 1f : -1f });
            }
        }

        public static Grab FromHandle(CreatureDesign d, HandleRef h)
        {
            var g = new Grab { kind = h.kind, side = h.side, joint = h.joint, start = h.pos };
            if (h.kind == HandleKind.Spine) g.node = d.Node(h.nodeId); else g.part = d.Part(h.partId);
            Snapshot(g);
            return g;
        }

        public static Grab FromHit(CreatureDesign d, CreatureModel m, SdfHit hit)
        {
            Grab g;
            if (hit.eye != null) g = new Grab { kind = HandleKind.Root, part = d.Part(hit.eye.partId), side = hit.eye.side };
            else if (hit.group == null || hit.group.isSpine) g = new Grab { kind = HandleKind.Spine, node = d.spine[m.NearestNodeIndex(hit.p)] };
            else
            {
                var part = d.Part(hit.group.partId);
                int bj = 0; float bd = float.MaxValue;
                for (int j = 0; j < hit.group.J.Length; j++)
                {
                    float dd = Vector3.Distance(hit.group.J[j], hit.p) - part.joints[j].r;
                    if (dd < bd) { bd = dd; bj = j; }
                }
                g = new Grab { kind = bj == 0 ? HandleKind.Root : HandleKind.Joint, part = part, joint = bj, side = hit.group.side };
            }
            if (g.node == null && g.part == null) return null;
            g.start = hit.p;
            Snapshot(g);
            return g;
        }

        static void Snapshot(Grab g)
        {
            if (g.node != null) g.nodeStart = g.node.p;
            if (g.part != null) { g.offsets = new Vector3[g.part.joints.Count]; for (int j = 0; j < g.offsets.Length; j++) g.offsets[j] = g.part.joints[j].o; }
        }

        /// <summary>Drag to a point on the camera-facing plane through grab.start.</summary>
        public static void DragTo(CreatureDesign d, Grab g, Vector3 point)
        {
            Vector3 delta = point - g.start;
            if (g.kind == HandleKind.Spine) { g.node.p = new Vector3(g.nodeStart.x, g.nodeStart.y + delta.y, g.nodeStart.z + delta.z); return; }
            Vector3 dl = new Vector3(delta.x * g.side, delta.y, delta.z);
            int end = g.chain || g.kind == HandleKind.Root ? g.part.joints.Count : g.joint + 1;
            for (int j = g.joint; j < end; j++) g.part.joints[j].o = g.offsets[j] + dl;
        }

        /// <summary>Slide a part's root over the body surface along a ray (creature space). False if the ray misses.</summary>
        public static bool SlideRoot(CreatureDesign d, CreatureModel m, CreaturePart p, float side, Vector3 rayO, Vector3 rayD)
        {
            SdfHit hit;
            if (!m.Raymarch(rayO, rayD, true, out hit)) return false;
            Vector3 root = hit.p - hit.n * p.joints[0].r * (p.type == PartType.Eye ? 0.35f : 0.55f);
            if (side < 0f) root.x = -root.x;
            var W = d.AllJointPos(p);
            Vector3 delta = root - W[0];
            p.node = d.spine[m.NearestNodeIndex(hit.p)].id;
            for (int j = 0; j < W.Length; j++) d.SetJointPos(p, j, W[j] + delta);
            if (p.type == PartType.Eye)
            {
                Vector3 dir = (hit.n + new Vector3(0f, 0f, 0.9f)).normalized;
                if (side < 0f) dir.x = -dir.x;
                p.dir = dir;
            }
            return true;
        }

        /// <summary>Wheel: scale a radius (whole = every joint of the part, and its size).</summary>
        public static void Scale(Grab g, float factor, bool whole)
        {
            if (g.kind == HandleKind.Spine) { g.node.r = Mathf.Clamp(g.node.r * factor, 0.03f, 2f); return; }
            var p = g.part;
            if (whole)
            {
                Vector3 o0 = p.joints[0].o;
                for (int j = 0; j < p.joints.Count; j++)
                {
                    p.joints[j].r = Mathf.Clamp(p.joints[j].r * factor, 0.003f, 1.5f);
                    if (j > 0) p.joints[j].o = o0 + (p.joints[j].o - o0) * factor;
                }
            }
            else p.joints[g.joint].r = Mathf.Clamp(p.joints[g.joint].r * factor, 0.003f, 1.5f);
        }

        /// <summary>Places a new part where the ray hits the spine body. Returns null on a miss.</summary>
        public static CreaturePart Place(CreatureDesign d, CreatureModel m, PartType type, Vector3 rayO, Vector3 rayD)
        {
            SdfHit hit;
            if (m.IsEmpty || !m.Raymarch(rayO, rayD, true, out hit)) return null;
            var node = d.spine[m.NearestNodeIndex(hit.p)];
            var p = CreatureGenerator.MakePart(d, type, hit.p, hit.n, node);
            d.parts.Add(p);
            return p;
        }

        public static void DeletePart(CreatureDesign d, int partId) { d.parts.RemoveAll(p => p.id == partId); }

        public static CreaturePart DuplicatePart(CreatureDesign d, int partId)
        {
            var src = d.Part(partId);
            if (src == null) return null;
            var c = JsonUtility.FromJson<CreaturePart>(JsonUtility.ToJson(src));
            c.id = d.NewId();
            Vector3 shift = src.type == PartType.Leg || src.type == PartType.Arm ? new Vector3(0f, 0f, -0.3f) : new Vector3(0f, 0.05f, -0.12f);
            foreach (var j in c.joints) j.o += shift;
            d.parts.Add(c);
            d.Reattach(c);
            return c;
        }

        // ---- spine ----

        public static SpineNode AddEnd(CreatureDesign d, bool head)
        {
            if (d.spine.Count >= 16 || d.spine.Count < 2) return null;
            int N = d.spine.Count;
            var a = head ? d.spine[N - 1] : d.spine[0];
            var b = head ? d.spine[N - 2] : d.spine[1];
            Vector3 dir = (a.p - b.p).normalized;
            var n = new SpineNode { id = d.NewId(), p = a.p + dir * Mathf.Max(0.25f, a.r * 0.9f), r = a.r * 0.85f };
            n.p.x = 0f;
            if (head) d.spine.Add(n); else d.spine.Insert(0, n);
            return n;
        }

        public static SpineNode Split(CreatureDesign d, int nodeId)
        {
            int i = d.NodeIndex(nodeId);
            if (i < 0 || d.spine.Count >= 16) return null;
            if (i == d.spine.Count - 1) i--;
            var a = d.spine[i]; var b = d.spine[i + 1];
            var n = new SpineNode { id = d.NewId(), p = (a.p + b.p) * 0.5f, r = (a.r + b.r) * 0.5f };
            n.p.x = 0f;
            PreserveParts(d, () => d.spine.Insert(i + 1, n));
            return n;
        }

        public static bool RemoveNode(CreatureDesign d, int nodeId)
        {
            int i = d.NodeIndex(nodeId);
            if (i < 0 || d.spine.Count <= 2) return false;
            PreserveParts(d, () => d.spine.RemoveAt(i));
            return true;
        }

        /// <summary>Runs a spine change, then re-attaches every part to its nearest node without moving it.</summary>
        static void PreserveParts(CreatureDesign d, Action change)
        {
            var keep = new List<Vector3[]>();
            foreach (var p in d.parts) keep.Add(d.AllJointPos(p));
            change();
            for (int i = 0; i < d.parts.Count; i++) d.Reattach(d.parts[i], keep[i]);
        }

        public static string Describe(CreatureDesign d, Grab g)
        {
            if (g == null) return "Nothing selected";
            if (g.node != null) return "Spine node " + d.NodeIndex(g.node.id) + " / " + (d.spine.Count - 1) + "  r = " + g.node.r.ToString("0.000");
            return g.part.type + " on spine node " + d.NodeIndex(g.part.node) + (d.IsMirrored(g.part) ? " · mirrored pair" : " · single");
        }
    }
}
