// Creature Forge — head + eyes look at a target. Runs after animation (Mecanim or procedural).
// Creature Forge bones point their local +Y down the chain, and eye bones' +Y is the gaze direction.
using System.Collections.Generic;
using UnityEngine;

namespace UnityCoder.CreatureForge
{
    [DefaultExecutionOrder(100)]
    [AddComponentMenu("Creature Forge/Creature Look")]
    public class CreatureLook : MonoBehaviour
    {
        public Transform target;
        [Tooltip("Look at the main camera when no target is set.")]
        public bool useMainCameraIfNoTarget = true;
        [Range(0, 1)] public float headWeight = 0.6f;
        public float headMaxAngle = 50f;
        public float eyeMaxAngle = 35f;
        public float smoothing = 8f;

        class Look
        {
            public Transform t;
            public Quaternion offset = Quaternion.identity, baseLocal, lastSet;
            public bool hasLast;
        }

        Look head;
        readonly List<Look> eyes = new List<Look>();

        CreatureForge forge;

        void OnEnable()
        {
            forge = GetComponent<CreatureForge>();
            if (forge != null) forge.Rebuilt += Scan;
            Scan();
        }

        void OnDisable()
        {
            if (forge != null) forge.Rebuilt -= Scan;
        }

        void Scan()
        {
            head = null;
            eyes.Clear();
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Head") head = new Look { t = t };
                else if (t.name.StartsWith("Eye") && t.name.EndsWith("_Eye")) eyes.Add(new Look { t = t });
            }
        }

        void LateUpdate()
        {
            Transform tgt = target;
            if (tgt == null && useMainCameraIfNoTarget && Camera.main) tgt = Camera.main.transform;
            float k = 1f - Mathf.Exp(-smoothing * Time.deltaTime);

            if (head != null && head.t == null) Scan();
            if (head != null) Apply(head, tgt, headMaxAngle, headWeight, k);
            foreach (var e in eyes) if (e.t != null) Apply(e, tgt, eyeMaxAngle, 1f, k);
        }

        static void Apply(Look l, Transform tgt, float maxAngle, float weight, float k)
        {
            // If nothing animated this bone since last frame, undo our previous offset so it doesn't accumulate.
            if (l.hasLast && Quaternion.Angle(l.t.localRotation, l.lastSet) < 0.01f) l.t.localRotation = l.baseLocal;
            l.baseLocal = l.t.localRotation;

            Quaternion want = Quaternion.identity;
            if (tgt != null)
            {
                Vector3 cur = l.t.up, to = (tgt.position - l.t.position).normalized;
                Vector3 limited = Vector3.RotateTowards(cur, to, maxAngle * Mathf.Deg2Rad, 0f);
                want = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(cur, limited), weight);
            }
            l.offset = Quaternion.Slerp(l.offset, want, k);
            l.t.rotation = l.offset * l.t.rotation;
            l.lastSet = l.t.localRotation;
            l.hasLast = true;
        }
    }
}
