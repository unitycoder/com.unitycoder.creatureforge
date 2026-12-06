// Creature Forge — demo mover. Wanders around its start point, or drive it with WASD / arrow keys.
// Animation components (procedural or Mecanim driver) pick the speed up from the movement automatically.
using UnityEngine;

namespace UnityCoder.CreatureForge
{
    [AddComponentMenu("Creature Forge/Creature Wander (demo)")]
    public class CreatureWander : MonoBehaviour
    {
        public bool keyboardControl = false;
        public float speed = 0.7f;
        public float turnSpeed = 140f;

        [Header("Wander")]
        public float radius = 4f;
        public Vector2 pauseSeconds = new Vector2(1f, 3.5f);

        [Header("Ground")]
        public bool snapToGround = true;
        public LayerMask groundMask = ~0;

        Vector3 home, goal;
        float pause;

        void Start()
        {
            home = transform.position;
            PickGoal();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (keyboardControl)
            {
                Vector2 i = ReadInput();
                transform.Rotate(0f, i.x * turnSpeed * dt, 0f, Space.World);
                transform.position += transform.forward * (i.y * speed * dt);
            }
            else if (pause > 0f) pause -= dt;
            else
            {
                Vector3 to = goal - transform.position; to.y = 0f;
                if (to.magnitude < 0.2f) { pause = Random.Range(pauseSeconds.x, pauseSeconds.y); PickGoal(); }
                else
                {
                    var look = Quaternion.LookRotation(to.normalized, Vector3.up);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, look, turnSpeed * dt);
                    float facing = Mathf.Clamp01(Vector3.Dot(transform.forward, to.normalized)); // slow down while turning
                    transform.position += transform.forward * (speed * facing * dt);
                }
            }

            if (snapToGround && Physics.Raycast(transform.position + Vector3.up * 2f, Vector3.down, out var hit, 10f, groundMask, QueryTriggerInteraction.Ignore))
                transform.position = new Vector3(transform.position.x, hit.point.y, transform.position.z);
        }

        void PickGoal()
        {
            Vector2 r = Random.insideUnitCircle * radius;
            goal = home + new Vector3(r.x, 0f, r.y);
        }

        static Vector2 ReadInput()
        {
#if CF_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            var k = UnityEngine.InputSystem.Keyboard.current;
            if (k == null) return Vector2.zero;
            float x = (k.dKey.isPressed || k.rightArrowKey.isPressed ? 1f : 0f) - (k.aKey.isPressed || k.leftArrowKey.isPressed ? 1f : 0f);
            float y = (k.wKey.isPressed || k.upArrowKey.isPressed ? 1f : 0f) - (k.sKey.isPressed || k.downArrowKey.isPressed ? 1f : 0f);
            return new Vector2(x, y);
#else
            return new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
#endif
        }

        void OnDrawGizmosSelected()
        {
            if (keyboardControl) return;
            Gizmos.color = new Color(0.65f, 0.9f, 0.2f, 0.6f);
            Gizmos.DrawWireSphere(Application.isPlaying ? home : transform.position, radius);
            if (Application.isPlaying) Gizmos.DrawLine(transform.position, goal);
        }
    }
}
