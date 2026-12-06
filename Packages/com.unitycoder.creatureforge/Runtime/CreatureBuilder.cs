// Creature Forge — turns a model + mesh data into a Unity hierarchy:
//   owner
//   ├─ Body   (SkinnedMeshRenderer)
//   └─ Root   (bones: Root → Pelvis → Spine…/Neck/Head, Tail…, parts)
// Bone local +Y points down the chain; eye bones' +Y is the gaze direction. Same layout as the web tool's GLB.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace UnityCoder.CreatureForge
{
    public static class CreatureBuilder
    {
        public sealed class Result
        {
            public Transform[] bones;
            public SkinnedMeshRenderer renderer;
            public int vertices, triangles;
        }

        /// <param name="generated">Names of bones created by the previous build (reused so attached props survive). Updated in place.</param>
        public static Result Build(Transform owner, CreatureModel M, CreatureMeshData md, CreaturePaint paint, Mesh mesh, Material material, List<string> generated)
        {
            // ---- body object ----
            Transform body = owner.Find("Body");
            if (body == null) { body = new GameObject("Body").transform; body.SetParent(owner, false); }
            body.localPosition = Vector3.zero; body.localRotation = Quaternion.identity; body.localScale = Vector3.one;
            var smr = body.GetComponent<SkinnedMeshRenderer>();
            if (smr == null) smr = body.gameObject.AddComponent<SkinnedMeshRenderer>();

            var bones = BuildBones(owner, M, generated);

            // ---- geometry (+ eyes merged in, rigid to their eye bone) ----
            var pos = new List<Vector3>(md.pos); var nrm = new List<Vector3>(md.nrm); var col = new List<Color>(md.col);
            var bw = new List<BoneWeight>(md.weights); var tris = new List<int>(md.tris);
            Color iris = paint.iris.linear;
            foreach (var e in M.eyes) AddEye(e, iris, pos, nrm, col, bw, tris);

            mesh.Clear();
            mesh.indexFormat = pos.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(pos);
            mesh.SetNormals(nrm);
            mesh.SetColors(col);
            mesh.boneWeights = bw.ToArray();
            mesh.SetTriangles(tris, 0);
            var bind = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++) bind[i] = bones[i].worldToLocalMatrix * body.localToWorldMatrix;
            mesh.bindposes = bind;
            mesh.RecalculateBounds();

            smr.sharedMesh = null;
            smr.sharedMesh = mesh;
            smr.bones = bones;
            smr.rootBone = bones[0];
            smr.sharedMaterial = material;
            var b = mesh.bounds;
            b.center -= M.bones[0].pos;      // local bounds are relative to the root bone (no rotation)
            b.Expand(b.size.magnitude * 0.25f);
            smr.localBounds = b;
            return new Result { bones = bones, renderer = smr, vertices = pos.Count, triangles = tris.Count / 3 };
        }

        static Transform[] BuildBones(Transform owner, CreatureModel M, List<string> generated)
        {
            var prev = new HashSet<string>(generated);
            var existing = new Dictionary<string, Transform>();
            Transform oldRoot = owner.Find("Root");
            if (oldRoot != null)
                foreach (var t in oldRoot.GetComponentsInChildren<Transform>(true))
                    if ((prev.Count == 0 || prev.Contains(t.name)) && !existing.ContainsKey(t.name)) existing.Add(t.name, t);

            var result = new Transform[M.bones.Count];
            var worldRot = new Quaternion[M.bones.Count];
            for (int i = 0; i < M.bones.Count; i++)
            {
                var def = M.bones[i];
                Transform tr;
                if (existing.TryGetValue(def.name, out tr)) existing.Remove(def.name);
                else tr = new GameObject(def.name).transform;
                Quaternion q = i == 0 ? Quaternion.identity : DirRotation(def.dir);
                Transform parent = def.parent < 0 ? owner : result[def.parent];
                Quaternion pq = def.parent < 0 ? Quaternion.identity : worldRot[def.parent];
                Vector3 pp = def.parent < 0 ? Vector3.zero : M.bones[def.parent].pos;
                tr.SetParent(parent, false);
                tr.localPosition = Quaternion.Inverse(pq) * (def.pos - pp);
                tr.localRotation = Quaternion.Inverse(pq) * q;
                tr.localScale = Vector3.one;
                worldRot[i] = q;
                result[i] = tr;
            }
            // remove bones that no longer exist; keep anything the user attached to them
            var stale = new HashSet<Transform>();
            foreach (var kv in existing) if (prev.Contains(kv.Key)) stale.Add(kv.Value);
            foreach (var t in stale)
            {
                if (t == null) continue;
                for (int c = t.childCount - 1; c >= 0; c--)
                {
                    var child = t.GetChild(c);
                    if (!stale.Contains(child)) child.SetParent(result[0], true);
                }
            }
            foreach (var t in stale) if (t != null) DestroySafe(t.gameObject);

            generated.Clear();
            foreach (var d in M.bones) generated.Add(d.name);
            return result;
        }

        /// <summary>Rotation whose +Y is dir (twist: +Z toward world up, or forward for vertical bones).</summary>
        public static Quaternion DirRotation(Vector3 dir)
        {
            Vector3 y = dir.normalized, refv = Mathf.Abs(y.y) < 0.75f ? Vector3.up : Vector3.forward;
            Vector3 z = (refv - y * Vector3.Dot(refv, y)).normalized;
            return Quaternion.LookRotation(z, y);
        }

        static void AddEye(EyeDef e, Color iris, List<Vector3> pos, List<Vector3> nrm, List<Color> col, List<BoneWeight> bw, List<int> tris)
        {
            Vector3 Z = e.dir.normalized, X = Vector3.Cross(Vector3.up, Z);
            X = X.sqrMagnitude < 1e-6f ? Vector3.right : X.normalized;
            Vector3 Y = Vector3.Cross(Z, X);
            const int LAT = 18, LON = 24;
            int start = pos.Count;
            var w = new BoneWeight { boneIndex0 = e.bone, weight0 = 1f };
            Color pupil = new Color(0.01f, 0.01f, 0.01f), white = new Color(0.82f, 0.82f, 0.8f);
            for (int a = 0; a <= LAT; a++)
            {
                float th = Mathf.PI * a / LAT, st = Mathf.Sin(th), ct = Mathf.Cos(th);
                Color c = th < 0.36f ? pupil : th < 0.72f ? iris : white;
                for (int b = 0; b <= LON; b++)
                {
                    float ph = 2f * Mathf.PI * b / LON;
                    Vector3 n = X * (st * Mathf.Cos(ph)) + Y * (st * Mathf.Sin(ph)) + Z * ct;
                    pos.Add(e.c + n * e.r); nrm.Add(n); col.Add(c); bw.Add(w);
                }
            }
            for (int a = 0; a < LAT; a++)
                for (int b = 0; b < LON; b++)
                {
                    int i0 = start + a * (LON + 1) + b, i1 = i0 + LON + 1;
                    tris.Add(i0); tris.Add(i1); tris.Add(i0 + 1);
                    tris.Add(i0 + 1); tris.Add(i1); tris.Add(i1 + 1);
                }
        }

        public static void DestroySafe(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }
    }
}
