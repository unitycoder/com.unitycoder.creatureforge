// Creature Forge — SDF model: design → round-cone primitives (grouped per body part) + bone definitions.
// Groups are min-combined internally and smooth-unioned with each other.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityCoder.CreatureForge
{
    /// <summary>Round cone between a and b (iq). Also carries the info used for skin weights.</summary>
    public sealed class Prim
    {
        public float ax, ay, az, bx, by, bz, ra, rb, l2, rr, a2, il2, tFix;
        public bool sph, accent;
        public Vector3 min, max;
        public int kind;            // 0 spine, 1 limb segment, 2 fixed to one bone
        public float sa, sb;        // spine: node parameter at a and b
        public int ja, m;           // limb: joint index at a, joint count
        public int[] limbBones;     // limb: bone per joint
        public int parentBone, fixedBone;

        public static Prim Cone(Vector3 a, Vector3 b, float ra, float rb, bool accent)
        {
            var q = new Prim { ax = a.x, ay = a.y, az = a.z, ra = ra, rb = rb, accent = accent };
            q.bx = b.x - a.x; q.by = b.y - a.y; q.bz = b.z - a.z;
            q.l2 = q.bx * q.bx + q.by * q.by + q.bz * q.bz;
            q.rr = ra - rb; q.a2 = q.l2 - q.rr * q.rr; q.il2 = q.l2 > 1e-12f ? 1f / q.l2 : 0f;
            if (q.l2 < 1e-10f || q.a2 <= 1e-10f)
            {
                q.sph = true;
                if (rb > ra) { q.ax = b.x; q.ay = b.y; q.az = b.z; q.ra = rb; q.tFix = 1f; }
            }
            q.min = Vector3.Min(a - Vector3.one * ra, b - Vector3.one * rb);
            q.max = Vector3.Max(a + Vector3.one * ra, b + Vector3.one * rb);
            return q;
        }

        public float D(float x, float y, float z)
        {
            double px = x - ax, py = y - ay, pz = z - az;
            if (sph) return (float)Math.Sqrt(px * px + py * py + pz * pz) - ra;
            double L2 = l2, Y = px * bx + py * by + pz * bz, Z = Y - L2;
            double cx = px * L2 - bx * Y, cy = py * L2 - by * Y, cz = pz * L2 - bz * Y;
            double x2 = cx * cx + cy * cy + cz * cz, y2 = Y * Y * L2, z2 = Z * Z * L2;
            double R = rr, A2 = a2, IL2 = il2, k = Math.Sign(R) * R * R * x2;
            if (Math.Sign(Z) * A2 * z2 > k) return (float)(Math.Sqrt(x2 + z2) * IL2) - rb;
            if (Math.Sign(Y) * A2 * y2 < k) return (float)(Math.Sqrt(x2 + y2) * IL2) - ra;
            return (float)((Math.Sqrt(x2 * A2 * IL2) + Y * R) * IL2) - ra;
        }

        /// <summary>Unclamped parameter of the closest point along the axis (0 at a, 1 at b).</summary>
        public float T(float x, float y, float z)
        {
            if (sph) return tFix;
            return ((x - ax) * bx + (y - ay) * by + (z - az) * bz) * il2;
        }
    }

    public sealed class SdfGroup
    {
        public readonly List<Prim> prims = new List<Prim>();
        public Vector3 min, max;
        public bool isSpine;
        public int partId;
        public float side;
        public Vector3[] J;
        public float[] R;
    }

    public sealed class BoneDef { public string name; public Vector3 pos; public int parent; public Vector3 dir; }
    public sealed class EyeDef { public Vector3 c; public float r; public Vector3 dir; public int bone; public int partId; public float side; }

    public struct SdfHit
    {
        public Vector3 p, n;
        public float t;
        public SdfGroup group;  // null when an eye was hit
        public EyeDef eye;
    }

    public sealed class CreatureModel
    {
        public readonly List<SdfGroup> groups = new List<SdfGroup>();
        public readonly List<BoneDef> bones = new List<BoneDef>();
        public readonly List<EyeDef> eyes = new List<EyeDef>();
        public int N, P;
        public float k;
        public int[] spineBone;

        public bool IsEmpty { get { return groups.Count == 0; } }

        /// <summary>Bone that owns spine segment kk (node kk → kk+1): head side = bone at kk, tail side = bone at kk+1.</summary>
        public int SpineOwner(int kk)
        {
            kk = Mathf.Clamp(kk, -1, N - 1);
            return kk >= P ? spineBone[kk] : spineBone[kk + 1];
        }

        int AddBone(string name, Vector3 pos, int parent, Vector3 dir)
        {
            bones.Add(new BoneDef { name = name, pos = pos, parent = parent, dir = dir.sqrMagnitude > 1e-8f ? dir.normalized : Vector3.forward });
            return bones.Count - 1;
        }

        static float Catmull(float p0, float p1, float p2, float p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        public static CreatureModel Build(CreatureDesign d)
        {
            var M = new CreatureModel();
            int N = d.spine.Count;
            M.N = N; M.P = (N - 1) / 2; M.k = Mathf.Max(0.005f, d.blend);
            if (N < 2) return M;
            int P = M.P;
            var pts = new Vector3[N]; var rad = new float[N];
            for (int i = 0; i < N; i++) { pts[i] = d.spine[i].p; rad[i] = d.spine[i].r; }
            Func<int, Vector3> gp = i => i < 0 ? pts[0] + (pts[0] - pts[1]) : i >= N ? pts[N - 1] + (pts[N - 1] - pts[N - 2]) : pts[i];
            Func<int, float> gr = i => rad[Mathf.Clamp(i, 0, N - 1)];

            // ---- spine tube: Catmull-Rom samples joined by round cones ----
            const int SUB = 6;
            var sp = new List<Vector3>(); var sr = new List<float>(); var ss = new List<float>();
            for (int i = 0; i < N - 1; i++)
                for (int s = 0; s < SUB + (i == N - 2 ? 1 : 0); s++)
                {
                    float t = s / (float)SUB;
                    Vector3 a = gp(i - 1), b = gp(i), c = gp(i + 1), e = gp(i + 2);
                    sp.Add(new Vector3(Catmull(a.x, b.x, c.x, e.x, t), Catmull(a.y, b.y, c.y, e.y, t), Catmull(a.z, b.z, c.z, e.z, t)));
                    sr.Add(Mathf.Max(0.015f, Catmull(gr(i - 1), gr(i), gr(i + 1), gr(i + 2), t)));
                    ss.Add(i + t);
                }
            var spineG = new SdfGroup { isSpine = true, partId = -1, side = 1f };
            for (int i = 0; i < sp.Count - 1; i++)
            {
                var q = Prim.Cone(sp[i], sp[i + 1], sr[i], sr[i + 1], false);
                q.kind = 0; q.sa = ss[i]; q.sb = ss[i + 1];
                spineG.prims.Add(q);
            }
            M.groups.Add(spineG);

            // ---- spine bones: Root → Pelvis → Spine…/Neck/Head, Pelvis → Tail… ----
            M.spineBone = new int[N];
            int root = M.AddBone("Root", new Vector3(pts[P].x, 0f, pts[P].z), -1, Vector3.up);
            M.spineBone[P] = M.AddBone("Pelvis", pts[P], root, pts[P + 1] - pts[P]);
            for (int kk = P + 1; kk < N; kk++)
            {
                string nm = kk == N - 1 ? "Head" : (kk == N - 2 ? "Neck" : "Spine" + (kk - P));
                M.spineBone[kk] = M.AddBone(nm, pts[kk], M.spineBone[kk - 1], kk < N - 1 ? pts[kk + 1] - pts[kk] : pts[kk] - pts[kk - 1]);
            }
            for (int kk = P - 1; kk >= 0; kk--)
                M.spineBone[kk] = M.AddBone("Tail" + (P - kk), pts[kk], M.spineBone[kk + 1], kk > 0 ? pts[kk - 1] - pts[kk] : pts[kk] - pts[kk + 1]);

            // ---- parts ----
            var counters = new Dictionary<PartType, int>();
            foreach (var part in d.parts)
            {
                int ni = d.NodeIndex(part.node);
                if (ni < 0 || part.joints.Count == 0) continue;
                int count; counters.TryGetValue(part.type, out count); counters[part.type] = ++count;
                bool mir = d.IsMirrored(part);
                for (int si = 0; si < (mir ? 2 : 1); si++)
                {
                    float side = si == 0 ? 1f : -1f;
                    int m = part.joints.Count;
                    var J = new Vector3[m]; var R = new float[m];
                    for (int j = 0; j < m; j++) { J[j] = d.JointPos(part, j, side); R[j] = part.joints[j].r; }
                    float sx = J[0].x;
                    string sideName = Mathf.Abs(sx) < 0.025f ? "C" : (sx < 0f ? "L" : "R");
                    string baseName = part.type + count.ToString() + "_" + sideName + "_";
                    var jb = new int[m];
                    for (int j = 0; j < m; j++)
                    {
                        Vector3 dir = j < m - 1 ? J[j + 1] - J[j] : (m > 1 ? J[j] - J[j - 1] : Vector3.forward);
                        if (part.type == PartType.Eye) dir = new Vector3(part.dir.x * side, part.dir.y, part.dir.z);
                        jb[j] = M.AddBone(baseName + CreatureDesign.JointName(part.type, j), J[j], j == 0 ? M.spineBone[ni] : jb[j - 1], dir);
                    }
                    if (part.type == PartType.Eye)
                    {
                        M.eyes.Add(new EyeDef { c = J[0], r = R[0], dir = M.bones[jb[0]].dir, bone = jb[0], partId = part.id, side = side });
                        continue;
                    }
                    var g = new SdfGroup { partId = part.id, side = side, J = J, R = R };
                    bool accent = part.type == PartType.Horn || part.type == PartType.Beak || part.type == PartType.Spike;
                    for (int j = 0; j < m - 1; j++)
                    {
                        var q = Prim.Cone(J[j], J[j + 1], R[j], R[j + 1], accent);
                        q.kind = 1; q.ja = j; q.m = m; q.limbBones = jb; q.parentBone = M.spineBone[ni];
                        g.prims.Add(q);
                    }
                    if (part.type == PartType.Leg && m >= 4) // claws
                    {
                        Vector3 T = J[3], dd = (J[3] - J[2]).normalized, sv = SideVector(dd);
                        float rt = R[3];
                        for (int i = -1; i <= 1; i++)
                        {
                            Vector3 cd = (dd + sv * (i * 0.5f) + new Vector3(0f, -0.3f, 0f)).normalized;
                            var q = Prim.Cone(T + cd * rt * 0.55f, T + cd * rt * 1.75f, rt * 0.32f, rt * 0.05f, true);
                            q.kind = 2; q.fixedBone = jb[3];
                            g.prims.Add(q);
                        }
                    }
                    if (part.type == PartType.Arm && m >= 4) // fingers + claws
                    {
                        Vector3 H = J[3], dd = (J[3] - J[2]).normalized, sv = SideVector(dd);
                        float rh = R[3];
                        for (int i = -1; i <= 1; i++)
                        {
                            Vector3 fd = (dd + sv * (i * 0.55f)).normalized, a = H + fd * rh * 0.4f, b = H + fd * rh * 1.9f;
                            var f1 = Prim.Cone(a, b, rh * 0.36f, rh * 0.26f, false); f1.kind = 2; f1.fixedBone = jb[3]; g.prims.Add(f1);
                            var f2 = Prim.Cone(b, b + fd * rh * 0.55f, rh * 0.2f, rh * 0.03f, true); f2.kind = 2; f2.fixedBone = jb[3]; g.prims.Add(f2);
                        }
                    }
                    M.groups.Add(g);
                }
            }
            foreach (var g in M.groups)
            {
                g.min = Vector3.one * float.MaxValue; g.max = Vector3.one * float.MinValue;
                foreach (var q in g.prims) { g.min = Vector3.Min(g.min, q.min); g.max = Vector3.Max(g.max, q.max); }
            }
            return M;
        }

        static Vector3 SideVector(Vector3 d)
        {
            var sv = Vector3.Cross(d, Vector3.up);
            return sv.sqrMagnitude < 1e-6f ? Vector3.right : sv.normalized;
        }

        // ------------------------------------------------------------------ evaluation

        public static float BoxDist(Vector3 mn, Vector3 mx, float x, float y, float z)
        {
            // no Mathf.Max(a, b, c): that's the params float[] overload and allocates on every call
            float dx = x < mn.x ? mn.x - x : (x > mx.x ? x - mx.x : 0f);
            float dy = y < mn.y ? mn.y - y : (y > mx.y ? y - mx.y : 0f);
            float dz = z < mn.z ? mn.z - z : (z > mx.z ? z - mx.z : 0f);
            return (float)System.Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        public static float Smin(float a, float b, float k)
        {
            float h = Mathf.Max(k - Mathf.Abs(a - b), 0f) / k;
            return Mathf.Min(a, b) - h * h * k * 0.25f;
        }

        /// <summary>Group distance; far away it returns a conservative bound (box distance).</summary>
        public static float GroupD(SdfGroup g, float x, float y, float z, float margin)
        {
            float bd = BoxDist(g.min, g.max, x, y, z);
            if (bd > margin) return bd;
            float d = float.MaxValue;
            for (int i = 0; i < g.prims.Count; i++)
            {
                var q = g.prims[i];
                float pb = BoxDist(q.min, q.max, x, y, z);
                float v = pb > margin ? pb : q.D(x, y, z);
                if (v < d) d = v;
            }
            return d;
        }

        public float Sdf(float x, float y, float z, float margin)
        {
            float F = GroupD(groups[0], x, y, z, margin);
            for (int i = 1; i < groups.Count; i++) F = Smin(F, GroupD(groups[i], x, y, z, margin), k);
            return F;
        }

        public float Sdf(Vector3 p) { return Sdf(p.x, p.y, p.z, k + 0.05f); }
        public float SpineSdf(Vector3 p) { return GroupD(groups[0], p.x, p.y, p.z, 0.05f); }

        public Vector3 Normal(Vector3 p, bool spineOnly)
        {
            const float e = 0.002f;
            Func<Vector3, float> f = v => spineOnly ? SpineSdf(v) : Sdf(v);
            return new Vector3(f(p + Vector3.right * e) - f(p - Vector3.right * e), f(p + Vector3.up * e) - f(p - Vector3.up * e),
                f(p + Vector3.forward * e) - f(p - Vector3.forward * e)).normalized;
        }

        /// <summary>Sphere-trace a ray given in creature space (direction normalized).</summary>
        public bool Raymarch(Vector3 o, Vector3 dir, bool spineOnly, out SdfHit hit)
        {
            hit = new SdfHit();
            if (IsEmpty) return false;
            bool found = false;
            float t = 0f;
            for (int i = 0; i < 200 && t < 200f; i++)
            {
                Vector3 p = o + dir * t;
                float s = spineOnly ? SpineSdf(p) : Sdf(p);
                if (s < 0.002f) { hit.t = t; hit.p = p; found = true; break; }
                t += Mathf.Max(s * 0.9f, 0.001f);
            }
            if (!spineOnly)
                foreach (var e in eyes)
                {
                    Vector3 oc = o - e.c;
                    float b = Vector3.Dot(oc, dir), c = oc.sqrMagnitude - e.r * e.r, disc = b * b - c;
                    if (disc < 0f) continue;
                    float te = -b - Mathf.Sqrt(disc);
                    if (te > 0f && (!found || te < hit.t)) { hit.t = te; hit.p = o + dir * te; hit.eye = e; found = true; }
                }
            if (!found) return false;
            if (hit.eye != null) { hit.n = (hit.p - hit.eye.c).normalized; return true; }
            hit.n = Normal(hit.p, spineOnly);
            float bd = float.MaxValue;
            foreach (var g in groups)
            {
                if (spineOnly && !g.isSpine) continue;
                float dd = GroupD(g, hit.p.x, hit.p.y, hit.p.z, 1f);
                if (dd < bd) { bd = dd; hit.group = g; }
            }
            return true;
        }

        /// <summary>Index of the spine node nearest to a point on the body.</summary>
        public int NearestNodeIndex(Vector3 p)
        {
            Prim best = null; float bd = float.MaxValue;
            foreach (var q in groups[0].prims) { float d = q.D(p.x, p.y, p.z); if (d < bd) { bd = d; best = q; } }
            if (best == null) return 0;
            float s = best.sa + Mathf.Clamp01(best.T(p.x, p.y, p.z)) * (best.sb - best.sa);
            return Mathf.Clamp(Mathf.RoundToInt(s), 0, N - 1);
        }
    }
}
