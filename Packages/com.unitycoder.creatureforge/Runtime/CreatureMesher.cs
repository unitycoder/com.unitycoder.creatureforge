// Creature Forge — SDF grid → Surface Nets → surface projection → normals, vertex colours, skin weights.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace UnityCoder.CreatureForge
{
    public sealed class CreatureMeshData
    {
        public Vector3[] pos, nrm;
        public Color[] col;          // linear
        public BoneWeight[] weights;
        public int[] tris;
    }

    [NoAutoStaticsCleanup] // statics are immutable tables / caches / editor UI state — nothing to reset
    public static class CreatureMesher
    {
        const float BIG = 1e3f;
        /// <summary>Use worker threads for the field and per-vertex passes (off on WebGL).</summary>
        public static bool UseThreads = Application.platform != RuntimePlatform.WebGLPlayer;

        static void For(int n, Action<int> body)
        {
            if (UseThreads && n > 64) Parallel.For(0, n, body);
            else for (int i = 0; i < n; i++) body(i);
        }

        public static CreatureMeshData Generate(CreatureModel M, CreaturePaint paint, int res)
        {
            res = Mathf.Clamp(res, 12, 220);
            float k = M.k;
            Vector3 mn = Vector3.one * float.MaxValue, mx = Vector3.one * float.MinValue;
            foreach (var g in M.groups) { mn = Vector3.Min(mn, g.min); mx = Vector3.Max(mx, g.max); }
            Vector3 ext = mx - mn;
            float h = Mathf.Max(ext.x, Mathf.Max(ext.y, ext.z)) / res, pad = k + 3f * h;
            float ox = mn.x - pad, oy = mn.y - pad, oz = mn.z - pad;
            int nx = Mathf.CeilToInt((ext.x + 2f * pad) / h) + 1, ny = Mathf.CeilToInt((ext.y + 2f * pad) / h) + 1, nz = Mathf.CeilToInt((ext.z + 2f * pad) / h) + 1;
            int nxy = nx * ny;
            var F = Buffer(ref fieldBuf, nxy * nz);
            float margin = k + 2f * h;

            // ---------------- distance field, one z-slice per task ----------------
            For(nz, kk =>
            {
                var T = Buffer(ref sliceBuf, nxy);
                int off = kk * nxy;
                for (int i = 0; i < nxy; i++) F[off + i] = BIG;
                float z = oz + kk * h;
                for (int gi = 0; gi < M.groups.Count; gi++)
                {
                    var g = M.groups[gi];
                    if (z < g.min.z - margin || z > g.max.z + margin) continue;
                    bool first = gi == 0;
                    int gi0 = Cl((g.min.x - margin - ox) / h, nx, false), gi1 = Cl((g.max.x + margin - ox) / h, nx, true);
                    int gj0 = Cl((g.min.y - margin - oy) / h, ny, false), gj1 = Cl((g.max.y + margin - oy) / h, ny, true);
                    if (!first) for (int j = gj0; j <= gj1; j++) for (int i = gi0; i <= gi1; i++) T[j * nx + i] = BIG;
                    foreach (var q in g.prims)
                    {
                        if (z < q.min.z - margin || z > q.max.z + margin) continue;
                        int i0 = Cl((q.min.x - margin - ox) / h, nx, false), i1 = Cl((q.max.x + margin - ox) / h, nx, true);
                        int j0 = Cl((q.min.y - margin - oy) / h, ny, false), j1 = Cl((q.max.y + margin - oy) / h, ny, true);
                        for (int j = j0; j <= j1; j++)
                        {
                            float y = oy + j * h; int row = j * nx;
                            for (int i = i0; i <= i1; i++)
                            {
                                float d = q.D(ox + i * h, y, z);
                                if (first) { if (d < F[off + row + i]) F[off + row + i] = d; }
                                else if (d < T[row + i]) T[row + i] = d;
                            }
                        }
                    }
                    if (!first)
                        for (int j = gj0; j <= gj1; j++)
                            for (int i = gi0; i <= gi1; i++)
                            {
                                float t = T[j * nx + i];
                                if (t < BIG) F[off + j * nx + i] = CreatureModel.Smin(F[off + j * nx + i], t, k);
                            }
                }
            });

            // ---------------- surface nets: one vertex per sign-changing cell ----------------
            int cnx = nx - 1, cny = ny - 1, cnz = nz - 1;
            if (cellBuf == null || cellBuf.Length < cnx * cny * cnz) cellBuf = new int[cnx * cny * cnz];
            var cellV = cellBuf;
            var pos = new List<Vector3>(8192);
            int[,] CO = { { 0, 0, 0 }, { 1, 0, 0 }, { 0, 1, 0 }, { 1, 1, 0 }, { 0, 0, 1 }, { 1, 0, 1 }, { 0, 1, 1 }, { 1, 1, 1 } };
            int[,] ED = { { 0, 1 }, { 2, 3 }, { 4, 5 }, { 6, 7 }, { 0, 2 }, { 1, 3 }, { 4, 6 }, { 5, 7 }, { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 } };
            var v = new float[8];
            for (int kk = 0; kk < cnz; kk++)
                for (int j = 0; j < cny; j++)
                    for (int i = 0; i < cnx; i++)
                    {
                        int ci = (kk * cny + j) * cnx + i, mask = 0;
                        cellV[ci] = -1;
                        for (int c = 0; c < 8; c++)
                        {
                            float val = F[(kk + CO[c, 2]) * nxy + (j + CO[c, 1]) * nx + i + CO[c, 0]];
                            v[c] = val; if (val < 0f) mask |= 1 << c;
                        }
                        if (mask == 0 || mask == 255) continue;
                        float sx = 0f, sy = 0f, sz = 0f; int cnt = 0;
                        for (int e = 0; e < 12; e++)
                        {
                            int a = ED[e, 0], b = ED[e, 1];
                            if ((v[a] < 0f) == (v[b] < 0f)) continue;
                            float t = v[a] / (v[a] - v[b]);
                            sx += CO[a, 0] + (CO[b, 0] - CO[a, 0]) * t; sy += CO[a, 1] + (CO[b, 1] - CO[a, 1]) * t; sz += CO[a, 2] + (CO[b, 2] - CO[a, 2]) * t; cnt++;
                        }
                        cellV[ci] = pos.Count;
                        pos.Add(new Vector3(ox + (i + sx / cnt) * h, oy + (j + sy / cnt) * h, oz + (kk + sz / cnt) * h));
                    }

            var quads = new List<int>(pos.Count * 6);
            Func<int, int, int, int> C = (i, j, kk) => cellV[(kk * cny + j) * cnx + i];
            Action<int, int, int, int, int, float> quad = (a, b, c, d, axis, outSign) =>
            {
                Vector3 n = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]);
                if (n[axis] * outSign >= 0f) { quads.Add(a); quads.Add(b); quads.Add(c); quads.Add(d); }
                else { quads.Add(a); quads.Add(d); quads.Add(c); quads.Add(b); }
            };
            for (int kk = 1; kk < cnz; kk++)
                for (int j = 1; j < cny; j++)
                    for (int i = 1; i < cnx; i++)
                    {
                        float v0 = F[kk * nxy + j * nx + i];
                        bool in0 = v0 < 0f;
                        float sgn = in0 ? 1f : -1f;
                        if (in0 != (F[kk * nxy + j * nx + i + 1] < 0f)) quad(C(i, j - 1, kk - 1), C(i, j, kk - 1), C(i, j, kk), C(i, j - 1, kk), 0, sgn);
                        if (in0 != (F[kk * nxy + (j + 1) * nx + i] < 0f)) quad(C(i - 1, j, kk - 1), C(i, j, kk - 1), C(i, j, kk), C(i - 1, j, kk), 1, sgn);
                        if (in0 != (F[(kk + 1) * nxy + j * nx + i] < 0f)) quad(C(i - 1, j - 1, kk), C(i, j - 1, kk), C(i, j, kk), C(i - 1, j, kk), 2, sgn);
                    }

            // ---------------- projection, normals, colour, weights (per vertex) ----------------
            int nv = pos.Count;
            var P = pos.ToArray();
            var N = new Vector3[nv];
            var col = new Color[nv];
            var bw = new BoneWeight[nv];
            float mg = k + 0.05f, sigma = Mathf.Max(k * 0.35f, 0.012f), e2 = h * 0.5f, lim = h * 0.7f;
            var pal = new Palette(paint);

            For(nv, vi =>
            {
                var s = Scratch.Get();
                Vector3 p0 = P[vi], p = p0;
                for (int it = 0; it < 2; it++) { float d = M.Sdf(p.x, p.y, p.z, mg); p -= Grad(M, p, e2, mg) * d; }
                Vector3 disp = p - p0;
                if (disp.magnitude > lim) p = p0 + disp.normalized * lim;
                Vector3 n = Grad(M, p, e2, mg);
                P[vi] = p; N[vi] = n;

                // nearby primitives
                s.count = 0; float dmin = float.MaxValue, reach = mg + 4f * sigma;
                foreach (var g in M.groups)
                {
                    if (CreatureModel.BoxDist(g.min, g.max, p.x, p.y, p.z) > reach) continue;
                    foreach (var q in g.prims)
                    {
                        if (CreatureModel.BoxDist(q.min, q.max, p.x, p.y, p.z) > reach || s.count >= s.prims.Length) continue;
                        float d = q.D(p.x, p.y, p.z);
                        s.prims[s.count] = q; s.dist[s.count++] = d;
                        if (d < dmin) dmin = d;
                    }
                }
                Color skin = pal.Skin(p, n), cAcc = Color.clear;
                float cw = 0f; s.wc = 0;
                for (int i = 0; i < s.count; i++)
                {
                    var q = s.prims[i]; float d = s.dist[i], w = Mathf.Exp(-(d - dmin) / sigma);
                    if (w < 0.01f) continue;
                    if (q.kind == 0) Tent(s, M, q, Mathf.Clamp(q.sa + q.T(p.x, p.y, p.z) * (q.sb - q.sa), -1f, M.N), w);
                    else if (q.kind == 1) Tent(s, M, q, Mathf.Clamp(q.ja + q.T(p.x, p.y, p.z), -1f, q.m), w);
                    else s.Add(q.fixedBone, w);
                    float wc = Mathf.Exp(-(d - dmin) / (sigma * 0.45f));
                    cAcc += (q.accent ? pal.accent : skin) * wc; cw += wc;
                }
                col[vi] = cw > 0f ? cAcc / cw : skin;
                col[vi].a = 1f;
                bw[vi] = s.Top4(M.spineBone[M.P]);
            });

            // ---------------- triangulate quads, choosing the diagonal that agrees with the SDF normals ----------------
            var tris = new List<int>(quads.Count * 3 / 2);
            Func<int, int, int, float> agree = (a, b, c) => Vector3.Dot(Vector3.Cross(P[b] - P[a], P[c] - P[a]).normalized, N[a] + N[b] + N[c]);
            Action<int, int, int> emit = (a, b, c) => { if (agree(a, b, c) >= 0f) { tris.Add(a); tris.Add(b); tris.Add(c); } else { tris.Add(a); tris.Add(c); tris.Add(b); } };
            for (int q = 0; q < quads.Count; q += 4)
            {
                int a = quads[q], b = quads[q + 1], c = quads[q + 2], d = quads[q + 3];
                if (Mathf.Min(agree(a, b, c), agree(a, c, d)) >= Mathf.Min(agree(a, b, d), agree(b, c, d))) { emit(a, b, c); emit(a, c, d); }
                else { emit(a, b, d); emit(b, c, d); }
            }
            return new CreatureMeshData { pos = P, nrm = N, col = col, weights = bw, tris = tris.ToArray() };
        }

        // Reused buffers (Generate runs on the main thread; slice buffers are per worker thread).
        static float[] fieldBuf;
        static int[] cellBuf;
        [ThreadStatic] static float[] sliceBuf;

        static float[] Buffer(ref float[] buf, int n)
        {
            if (buf == null || buf.Length < n) buf = new float[n];
            return buf;
        }

        static int Cl(float v, int n, bool up) { return Mathf.Clamp(up ? Mathf.CeilToInt(v) : Mathf.FloorToInt(v), 0, n - 1); }

        static Vector3 Grad(CreatureModel M, Vector3 p, float e, float mg)
        {
            float a = M.Sdf(p.x + e, p.y - e, p.z - e, mg), b = M.Sdf(p.x - e, p.y - e, p.z + e, mg);
            float c = M.Sdf(p.x - e, p.y + e, p.z - e, mg), d = M.Sdf(p.x + e, p.y + e, p.z + e, mg);
            var g = new Vector3(a - b - c + d, -a - b + c + d, -a + b - c + d);
            float l = g.magnitude;
            return l > 1e-12f ? g / l : Vector3.up;
        }

        /// <summary>Blend between the segment owner and its neighbour near the joints (linear tent).</summary>
        static void Tent(Scratch s, CreatureModel M, Prim q, float sv, float w)
        {
            int kk = Mathf.FloorToInt(sv); float t = sv - kk;
            int own = Owner(M, q, kk), o; float wo;
            if (t < 0.5f) { o = Owner(M, q, kk - 1); wo = 0.5f - t; } else { o = Owner(M, q, kk + 1); wo = t - 0.5f; }
            s.Add(own, (1f - wo) * w); s.Add(o, wo * w);
        }

        static int Owner(CreatureModel M, Prim q, int kk)
        {
            if (q.kind == 0) return M.SpineOwner(kk);
            return kk < 0 ? q.parentBone : q.limbBones[Mathf.Min(kk, q.m - 1)];
        }

        [NoAutoStaticsCleanup] // statics are immutable tables / caches / editor UI state — nothing to reset
        sealed class Scratch
        {
            [ThreadStatic] static Scratch inst;
            public static Scratch Get() { return inst ?? (inst = new Scratch()); }
            public readonly Prim[] prims = new Prim[512];
            public readonly float[] dist = new float[512];
            public int count, wc;
            readonly int[] wk = new int[64];
            readonly float[] wv = new float[64];
            readonly int[] topI = new int[4];
            readonly float[] topV = new float[4];

            public void Add(int bone, float w)
            {
                for (int i = 0; i < wc; i++) if (wk[i] == bone) { wv[i] += w; return; }
                if (wc < wk.Length) { wk[wc] = bone; wv[wc++] = w; }
            }

            public BoneWeight Top4(int fallback)
            {
                var r = new BoneWeight();
                if (wc == 0) { r.boneIndex0 = fallback; r.weight0 = 1f; return r; }
                var bi = topI; var bv = topV;
                for (int k = 0; k < 4; k++) { bi[k] = 0; bv[k] = 0f; }
                for (int i = 0; i < wc; i++)
                {
                    float w = wv[i]; int b = wk[i];
                    for (int slot = 0; slot < 4; slot++)
                        if (w > bv[slot])
                        {
                            for (int m = 3; m > slot; m--) { bv[m] = bv[m - 1]; bi[m] = bi[m - 1]; }
                            bv[slot] = w; bi[slot] = b; break;
                        }
                }
                float tot = bv[0] + bv[1] + bv[2] + bv[3];
                r.boneIndex0 = bi[0]; r.weight0 = bv[0] / tot;
                r.boneIndex1 = bi[1]; r.weight1 = bv[1] / tot;
                r.boneIndex2 = bi[2]; r.weight2 = bv[2] / tot;
                r.boneIndex3 = bi[3]; r.weight3 = bv[3] / tot;
                return r;
            }
        }

        // ---------------- paint ----------------
        public sealed class Palette
        {
            public readonly Color skin, belly, detail, accent, iris;
            readonly PatternType pattern;
            readonly float scale;

            public Palette(CreaturePaint p)
            {
                skin = p.skin.linear; belly = p.belly.linear; detail = p.pattern.linear; accent = p.accent.linear; iris = p.iris.linear;
                pattern = p.patternType; scale = p.patternScale;
            }

            public Color Skin(Vector3 p, Vector3 n)
            {
                float dors = Mathf.Clamp01((n.y + 0.35f) / 0.55f), m = 0f, ax = Mathf.Abs(p.x);
                switch (pattern)
                {
                    case PatternType.Stripes: m = SStep(0.25f, 0.55f, Mathf.Sin(p.z * scale * 9f + VNoise(ax * 3f, p.y * 3f, p.z * 3f) * 2.5f)) * dors; break;
                    case PatternType.Spots: m = SStep(0.6f, 0.68f, VNoise(ax * scale * 7f + 11f, p.y * scale * 7f, p.z * scale * 7f)) * (0.35f + 0.65f * dors); break;
                    case PatternType.Tiger: m = SStep(0.45f, 0.75f, Mathf.Sin((p.z + 0.35f * VNoise(ax * 2.5f, p.y * 2.5f, p.z * 2.5f)) * scale * 13f + p.y * 5f)) * dors; break;
                }
                float bel = SStep(0.1f, 0.6f, -n.y);
                Color c = Color.LerpUnclamped(skin, detail, m);
                return Color.LerpUnclamped(c, belly, bel * (1f - m * 0.6f));
            }
        }

        static float SStep(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
        static float Hash(float x, float y, float z) { float s = Mathf.Sin(x * 127.1f + y * 311.7f + z * 74.7f) * 43758.5453f; return s - Mathf.Floor(s); }
        static float VNoise(float x, float y, float z)
        {
            float xi = Mathf.Floor(x), yi = Mathf.Floor(y), zi = Mathf.Floor(z);
            float xf = x - xi, yf = y - yi, zf = z - zi;
            xf = xf * xf * (3f - 2f * xf); yf = yf * yf * (3f - 2f * yf); zf = zf * zf * (3f - 2f * zf);
            return Mathf.Lerp(
                Mathf.Lerp(Mathf.Lerp(Hash(xi, yi, zi), Hash(xi + 1, yi, zi), xf), Mathf.Lerp(Hash(xi, yi + 1, zi), Hash(xi + 1, yi + 1, zi), xf), yf),
                Mathf.Lerp(Mathf.Lerp(Hash(xi, yi, zi + 1), Hash(xi + 1, yi, zi + 1), xf), Mathf.Lerp(Hash(xi, yi + 1, zi + 1), Hash(xi + 1, yi + 1, zi + 1), xf), yf), zf);
        }
    }
}
