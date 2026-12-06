// Creature Forge — procedural Idle/Walk for Creature Forge rigs (live CreatureForge creatures, baked prefabs,
// or GLBs exported from the web tool). Only needs the bone names. Put it on the creature's top object.
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace UnityCoder.CreatureForge
{
    [DefaultExecutionOrder(50)]
    [AddComponentMenu("Creature Forge/Creature Procedural Animator")]
    [NoAutoStaticsCleanup] // statics are immutable tables / caches / editor UI state — nothing to reset
    public class CreatureProceduralAnimator : MonoBehaviour
    {
        public enum SpeedSource { MeasureMovement, Manual }

        [Header("Speed")]
        public SpeedSource speedSource = SpeedSource.MeasureMovement;
        [Tooltip("Used when Speed Source = Manual (m/s).")]
        public float manualSpeed = 0f;
        [Tooltip("Speed (m/s) at which the walk is fully blended in.")]
        public float fullWalkSpeed = 0.8f;
        [Tooltip("Distance covered per gait cycle (m). Bigger = slower, longer steps.")]
        public float strideLength = 0.9f;
        public float speedSmoothing = 8f;

        [Header("Amplitude")]
        [Range(0, 2)] public float legSwing = 1f;
        [Range(0, 2)] public float bodySway = 1f;
        [Range(0, 2)] public float tailWag = 1f;
        [Range(0, 2)] public float idleAmount = 1f;
        [Tooltip("Seconds per idle breathing / looking cycle.")]
        public float idleCycle = 3f;

        public float CurrentSpeed { get { return speed; } }

        enum Role { Root, Spine, Head, Tail, Leg, Arm, Beak, Other }

        class Bone
        {
            public Transform t;
            public Quaternion rest;
            public Vector3 restPos;
            public Role role = Role.Other;
            public int j, d, legIndex;
            public float side = 1f, pitch, yaw;
        }

        static readonly Regex PartRx = new Regex(@"^(Leg|Arm|Eye|Horn|Beak|Spike)(\d+)_([LRC])_(\w+)$");
        static readonly Dictionary<string, int> JointIndex = new Dictionary<string, int>
        {
            { "UpperLeg", 0 }, { "LowerLeg", 1 }, { "Foot", 2 }, { "Toe", 3 },
            { "UpperArm", 0 }, { "ForeArm", 1 }, { "Hand", 2 }, { "Palm", 3 },
            { "Beak", 0 }, { "BeakTip", 1 },
        };

        readonly List<Bone> bones = new List<Bone>(); // parents before children
        Bone rootBone;
        float walkPhase, idlePhase, speed;
        Vector3 lastPos;
        CreatureForge forge;

        void OnEnable()
        {
            forge = GetComponent<CreatureForge>();
            if (forge != null) forge.Rebuilt += Build;
            Build();
            lastPos = transform.position;
        }

        void OnDisable()
        {
            if (forge != null) forge.Rebuilt -= Build;
            ResetPose();
        }

        /// <summary>Scans the hierarchy for Creature Forge bones and caches their rest pose.</summary>
        public void Build()
        {
            bones.Clear();
            rootBone = null;
            Transform pelvis = null;
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == "Pelvis") { pelvis = t; break; }
            if (pelvis == null)
            {
                if (forge == null) Debug.LogWarning("[CreatureForge] No 'Pelvis' bone under " + name + ".", this);
                return;
            }
            var legZ = new Dictionary<int, float>();
            Traverse(pelvis.parent != null && pelvis.parent.name == "Root" ? pelvis.parent : pelvis, pelvis, legZ);
            var order = new List<int>(legZ.Keys);
            order.Sort((a, b) => legZ[b].CompareTo(legZ[a])); // front legs first
            foreach (var b in bones)
                if (b.role == Role.Leg) b.legIndex = order.IndexOf(b.legIndex);
        }

        void Traverse(Transform t, Transform pelvis, Dictionary<int, float> legZ)
        {
            var b = new Bone { t = t, rest = t.localRotation, restPos = t.localPosition };
            string n = t.name;
            if (n == "Root") { b.role = Role.Root; rootBone = b; }
            else if (n == "Pelvis" || n == "Neck" || n.StartsWith("Spine")) { b.role = Role.Spine; b.d = Depth(t, pelvis); }
            else if (n == "Head") { b.role = Role.Head; b.d = Depth(t, pelvis); }
            else if (n.StartsWith("Tail")) { b.role = Role.Tail; b.d = -Depth(t, pelvis); }
            else
            {
                var m = PartRx.Match(n);
                if (m.Success)
                {
                    string type = m.Groups[1].Value, s = m.Groups[3].Value;
                    int num = int.Parse(m.Groups[2].Value);
                    b.side = s == "R" ? -1f : 1f;
                    JointIndex.TryGetValue(m.Groups[4].Value, out b.j);
                    if (type == "Leg")
                    {
                        b.role = Role.Leg;
                        b.legIndex = num;
                        if (b.j == 0)
                        {
                            float z = transform.InverseTransformPoint(t.position).z, z0;
                            legZ[num] = legZ.TryGetValue(num, out z0) ? (z0 + z) * 0.5f : z;
                        }
                    }
                    else if (type == "Arm") b.role = Role.Arm;
                    else if (type == "Beak") b.role = Role.Beak;
                }
            }
            bones.Add(b);
            foreach (Transform c in t) Traverse(c, pelvis, legZ);
        }

        static int Depth(Transform t, Transform pelvis)
        {
            int d = 0;
            while (t != null && t != pelvis) { t = t.parent; d++; }
            return d;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || bones.Count == 0) return;
            if (bones[0].t == null) { Build(); if (bones.Count == 0) return; }

            float target = speedSource == SpeedSource.Manual
                ? manualSpeed
                : Vector3.ProjectOnPlane(transform.position - lastPos, Vector3.up).magnitude / dt;
            lastPos = transform.position;
            speed = Mathf.Lerp(speed, target, 1f - Mathf.Exp(-speedSmoothing * dt));
            walkPhase = (walkPhase + speed / Mathf.Max(0.05f, strideLength) * dt) % 1f;
            idlePhase = (idlePhase + dt / Mathf.Max(0.1f, idleCycle)) % 1f;
            Evaluate(Mathf.Clamp01(speed / Mathf.Max(0.01f, fullWalkSpeed)), walkPhase, idlePhase);
        }

        /// <summary>Poses the rig. walkWeight 0 = idle, 1 = walk; phases are 0..1 (one cycle).</summary>
        public void Evaluate(float walkWeight, float walkPhase01, float idlePhase01)
        {
            float w = Mathf.Clamp01(walkWeight), iw = (1f - w) * idleAmount;
            float ww = 2f * Mathf.PI * walkPhase01, wi = 2f * Mathf.PI * idlePhase01, bob = 0f;

            foreach (var b in bones)
            {
                b.pitch = b.yaw = 0f;
                switch (b.role)
                {
                    case Role.Root:
                        bob = w * 0.018f * Mathf.Cos(2f * ww) * legSwing + iw * 0.006f * Mathf.Sin(wi);
                        break;
                    case Role.Spine:
                        b.yaw = w * 0.05f * Mathf.Sin(ww + b.d * 0.6f) * bodySway;
                        b.pitch = iw * 0.015f * Mathf.Sin(wi);
                        break;
                    case Role.Head:
                        b.yaw = -w * 0.05f * Mathf.Sin(ww + b.d * 0.6f) * bodySway + iw * 0.14f * Mathf.Sin(wi);
                        b.pitch = iw * 0.04f * Mathf.Sin(2f * wi);
                        break;
                    case Role.Tail:
                        b.yaw = (w * 0.16f * Mathf.Sin(ww + b.d * 0.8f) + iw * 0.22f * Mathf.Sin(wi + b.d * 0.7f)) * tailWag;
                        break;
                    case Role.Leg:
                    {
                        float ph = ww + (b.legIndex % 2) * Mathf.PI + (b.side < 0f ? Mathf.PI : 0f);
                        float swing = 0.45f * Mathf.Sin(ph), bend = 0.75f * Mathf.Max(0f, -Mathf.Cos(ph));
                        if (b.j == 0) b.pitch = w * swing * legSwing;
                        else if (b.j == 1) b.pitch = w * bend * legSwing;
                        else if (b.j == 2) b.pitch = -w * (swing + bend) * legSwing; // keep the foot level
                        break;
                    }
                    case Role.Arm:
                    {
                        float ph = ww + Mathf.PI + (b.side < 0f ? Mathf.PI : 0f);
                        float idle = iw * 0.07f * Mathf.Sin(wi + b.side);
                        if (b.j == 0) b.pitch = w * 0.35f * Mathf.Sin(ph) * legSwing + idle;
                        else if (b.j == 1) b.pitch = w * (-0.25f - 0.2f * Mathf.Sin(ph)) * legSwing + idle;
                        break;
                    }
                    case Role.Beak:
                        if (b.j == 0) b.pitch = -iw * 0.06f * Mathf.Max(0f, Mathf.Sin(2f * wi));
                        break;
                }
            }

            // rotate around the creature's own right / up axes, parents first
            Vector3 right = transform.right, up = transform.up;
            foreach (var b in bones)
            {
                if (b.t == null) continue;
                b.t.localRotation = b.rest;
                if (b == rootBone)
                {
                    var p = b.t.parent;
                    b.t.localPosition = b.restPos + (p != null ? p.InverseTransformDirection(up) : up) * bob;
                }
                if (b.pitch != 0f || b.yaw != 0f)
                    b.t.rotation = Quaternion.AngleAxis(b.yaw * Mathf.Rad2Deg, up) * Quaternion.AngleAxis(b.pitch * Mathf.Rad2Deg, right) * b.t.rotation;
            }
        }

        public void ResetPose()
        {
            foreach (var b in bones)
                if (b.t != null) { b.t.localRotation = b.rest; b.t.localPosition = b.restPos; }
        }
    }
}
