// Creature Forge — part templates, the starter blob and the random creature generator.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityCoder.CreatureForge
{
    public static class CreatureGenerator
    {
        public static CreatureDesign Blob()
        {
            var d = new CreatureDesign();
            float[,] v = { { -0.5f, 0.75f, 0.16f }, { -0.17f, 0.82f, 0.3f }, { 0.17f, 0.85f, 0.32f }, { 0.5f, 0.9f, 0.26f } };
            for (int i = 0; i < 4; i++) d.spine.Add(new SpineNode { id = d.NewId(), p = new Vector3(0f, v[i, 1], v[i, 0]), r = v[i, 2] });
            var head = d.spine[3];
            var dir = new Vector3(-0.45f, 0.45f, 0.75f).normalized;
            d.parts.Add(MakePart(d, PartType.Eye, head.p + dir * head.r, dir, head));
            return d;
        }

        /// <summary>Creates a part whose root sits at surface point P (normal n), attached to node.</summary>
        public static CreaturePart MakePart(CreatureDesign d, PartType type, Vector3 P, Vector3 n, SpineNode node)
        {
            float R = node.r, side = P.x >= 0f ? 1f : -1f;
            var J = new List<Vector3>();
            var r = new List<float>();
            Vector3 dir = Vector3.forward, back = Vector3.back;
            switch (type)
            {
                case PartType.Leg:
                {
                    float lt = Mathf.Clamp(R * 0.36f, 0.045f, 0.16f);
                    Vector3 root = P - n * lt * 0.6f;
                    float L = Mathf.Max(root.y - lt * 0.6f, 0.25f);
                    Vector3 knee = root + new Vector3(side * 0.12f, -L * 0.5f, 0.1f);
                    Vector3 ankle = new Vector3(root.x + side * 0.16f, Mathf.Max(lt * 0.6f, root.y - L + lt * 0.6f), root.z - 0.02f);
                    Vector3 toe = ankle + new Vector3(side * 0.02f, -lt * 0.12f, lt * 2f + 0.08f);
                    J.AddRange(new[] { root, knee, ankle, toe });
                    r.AddRange(new[] { lt, lt * 0.78f, lt * 0.55f, lt * 0.5f });
                    break;
                }
                case PartType.Arm:
                {
                    float at = Mathf.Clamp(R * 0.28f, 0.04f, 0.13f);
                    Vector3 root = P - n * at * 0.6f, elbow = root + new Vector3(side * 0.28f, -0.12f, 0.02f);
                    Vector3 wrist = elbow + new Vector3(side * 0.1f, -0.22f, 0.17f), hand = wrist + new Vector3(side * 0.03f, -0.06f, 0.1f);
                    J.AddRange(new[] { root, elbow, wrist, hand });
                    r.AddRange(new[] { at, at * 0.75f, at * 0.55f, at * 0.75f });
                    break;
                }
                case PartType.Eye:
                {
                    float er = Mathf.Clamp(R * 0.3f, 0.035f, 0.2f);
                    J.Add(P - n * er * 0.35f); r.Add(er);
                    dir = (n + new Vector3(0f, 0f, 0.9f)).normalized;
                    break;
                }
                case PartType.Horn:
                {
                    float hr = Mathf.Clamp(R * 0.17f, 0.025f, 0.11f);
                    J.AddRange(new[] { P - n * hr * 0.5f, P + n * hr * 2.6f + back * hr * 0.8f, P + n * hr * 4.6f + back * hr * 2.6f });
                    r.AddRange(new[] { hr, hr * 0.6f, hr * 0.12f });
                    break;
                }
                case PartType.Spike:
                {
                    float hr = Mathf.Clamp(R * 0.12f, 0.02f, 0.08f);
                    J.AddRange(new[] { P - n * hr * 0.5f, P + n * hr * 3.2f + back * hr * 0.7f });
                    r.AddRange(new[] { hr, hr * 0.08f });
                    break;
                }
                default: // Beak
                {
                    float br = Mathf.Clamp(R * 0.3f, 0.04f, 0.18f);
                    Vector3 dd = (n + new Vector3(0f, -0.15f, 1f) * 1.2f).normalized, b = P - n * br * 0.5f;
                    J.AddRange(new[] { b, b + dd * br * 3f });
                    r.AddRange(new[] { br, br * 0.12f });
                    break;
                }
            }
            var part = new CreaturePart { id = d.NewId(), type = type, node = node.id, mirror = true, dir = dir };
            for (int i = 0; i < J.Count; i++) part.joints.Add(new PartJoint { o = J[i] - node.p, r = r[i] });
            return part;
        }

        public static CreatureDesign Random(int seed)
        {
            var rng = new System.Random(seed);
            Func<float> R = () => (float)rng.NextDouble();
            Func<float, float, float> rr = (a, b) => a + (b - a) * R();
            Func<float, bool> chance = p => R() < p;

            var d = new CreatureDesign();
            int N = 4 + Mathf.Min(3, (int)(R() * 4f));
            float L = rr(1.1f, 2.3f), thick = rr(0.2f, 0.38f);
            int legPairs = chance(0.3f) ? 1 : chance(0.75f) ? 2 : 3;
            bool biped = legPairs == 1;
            float H = biped ? rr(1f, 1.4f) : rr(0.65f, 1.05f), arch = rr(-0.1f, 0.3f), phase = rr(0f, 6f), wave = rr(0f, 0.12f);
            float headLift = biped ? rr(0.2f, 0.6f) : rr(-0.1f, 0.35f);
            for (int i = 0; i < N; i++)
            {
                float u = i / (N - 1f);
                float r = thick * (0.45f + 0.75f * Mathf.Sin(Mathf.PI * (0.08f + u * 0.82f))) * rr(0.85f, 1.15f);
                if (i == 0) r = thick * rr(0.2f, 0.55f);
                if (i == N - 1) r = thick * rr(0.7f, 1.15f);
                float y = H + arch * Mathf.Sin(Mathf.PI * u) + wave * Mathf.Sin(u * 6f + phase) + (u > 0.6f ? headLift * (u - 0.6f) * 2.5f : 0f) - (i == 0 ? rr(0f, 0.25f) : 0f);
                d.spine.Add(new SpineNode { id = d.NewId(), p = new Vector3(0f, y, -L / 2f + u * L), r = Mathf.Max(0.05f, r) });
            }

            Func<SpineNode, Vector3, PartType, CreaturePart> add = (node, dirv, type) =>
            {
                var n = dirv.normalized;
                var p = MakePart(d, type, node.p + n * node.r * 0.92f, n, node);
                d.parts.Add(p);
                return p;
            };

            // legs (left side = -X; mirrored automatically)
            var legNodes = new List<int>();
            if (legPairs == 1) legNodes.Add(Mathf.Max(1, (int)((N - 1) * 0.35f)));
            else if (legPairs == 2) { legNodes.Add(1); legNodes.Add(N - 2); }
            else { legNodes.Add(1); legNodes.Add((N - 1) / 2); legNodes.Add(N - 2); }
            float legT = rr(0.6f, 1.3f), spread = rr(0.02f, 0.22f);
            var used = new HashSet<int>();
            foreach (int ni in legNodes)
            {
                if (!used.Add(ni)) continue;
                var node = d.spine[Mathf.Clamp(ni, 0, N - 1)];
                var p = add(node, new Vector3(-0.75f, -0.65f, 0f), PartType.Leg);
                foreach (var j in p.joints) j.r *= legT * (biped ? 1.3f : 1f);
                p.joints[1].o.x -= spread; p.joints[2].o.x -= spread * 1.2f; p.joints[3].o.x -= spread * 1.2f;
                p.joints[1].o.z += rr(-0.1f, 0.12f);
            }
            if (biped ? chance(0.85f) : chance(0.2f))
            {
                var p = add(d.spine[Mathf.Clamp(N - 2, 0, N - 1)], new Vector3(-0.85f, 0.1f, 0.2f), PartType.Arm);
                float s = rr(0.8f, 1.3f);
                foreach (var j in p.joints) j.r *= s;
            }
            var head = d.spine[N - 1];
            if (chance(0.15f)) add(head, new Vector3(0f, 0.55f, 0.85f), PartType.Eye).joints[0].r *= 1.5f;
            else
            {
                int pairs = chance(0.25f) ? 2 : 1;
                for (int i = 0; i < pairs; i++)
                    add(head, new Vector3(-rr(0.35f, 0.6f), rr(0.25f, 0.6f) - i * 0.3f, rr(0.55f, 0.9f)), PartType.Eye).joints[0].r *= rr(0.8f, 1.3f) * (i > 0 ? 0.7f : 1f);
            }
            if (chance(0.5f)) add(head, new Vector3(0f, -0.2f, 1f), PartType.Beak);
            if (chance(0.45f))
            {
                var h = add(head, new Vector3(-0.45f, 0.85f, -0.2f), PartType.Horn);
                float s = rr(0.8f, 1.6f);
                foreach (var j in h.joints) j.r *= s;
            }
            if (chance(0.45f)) for (int i = 1; i < N - 1; i++) add(d.spine[i], Vector3.up, PartType.Spike);

            float hue = R();
            d.paint.skin = HSL(hue, rr(0.35f, 0.7f), rr(0.3f, 0.5f));
            d.paint.belly = HSL(hue + rr(-0.08f, 0.08f), rr(0.2f, 0.5f), rr(0.65f, 0.82f));
            d.paint.pattern = HSL(hue + (chance(0.5f) ? 0.5f : rr(-0.1f, 0.1f)), rr(0.4f, 0.8f), rr(0.12f, 0.3f));
            d.paint.accent = HSL(rr(0.08f, 0.15f), rr(0.1f, 0.4f), rr(0.75f, 0.9f));
            d.paint.iris = HSL(R(), 0.85f, 0.5f);
            d.paint.patternType = (PatternType)Mathf.Min(3, (int)(R() * 4f));
            d.paint.patternScale = rr(0.7f, 2f);
            return d;
        }

        public static Color HSL(float h, float s, float l)
        {
            h -= Mathf.Floor(h);
            float q = l < 0.5f ? l * (1f + s) : l + s - l * s, p = 2f * l - q;
            return new Color(Hue(p, q, h + 1f / 3f), Hue(p, q, h), Hue(p, q, h - 1f / 3f));
        }

        static float Hue(float p, float q, float t)
        {
            if (t < 0f) t += 1f;
            if (t > 1f) t -= 1f;
            if (t < 1f / 6f) return p + (q - p) * 6f * t;
            if (t < 0.5f) return q;
            if (t < 2f / 3f) return p + (q - p) * (2f / 3f - t) * 6f;
            return p;
        }
    }
}
