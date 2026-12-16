using UnityEngine;
using UnityEngine.InputSystem;

namespace Navigation
{
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class CarWasd : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float speed = 3f;
        [SerializeField, Min(0f)] private float turnSpeed = 120f;
        [SerializeField, Range(0f, 45f)] private float maxSlideAngle = 35f;
        [SerializeField, Min(0f)] private float wallAlignSpeed = 180f;
        [SerializeField, Range(0f, 1f)] private float wallFriction = 0.15f;
        [SerializeField, Range(0.05f, 1f)] private float turnIntoWallFactor = 0.35f;

        private Rigidbody2D body;
        private Vector2 initialPosition;
        private float initialRotation;
        private Vector2 held;
        private Vector2 pressed;
        private readonly ContactPoint2D[] contacts = new ContactPoint2D[8];

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            body.gravityScale = 0f;
            initialPosition = body.position;
            initialRotation = body.rotation;

            if (TryGetComponent<Collider2D>(out var col))
            {
                col.sharedMaterial = new PhysicsMaterial2D("CarLightFriction")
                {
                    friction = wallFriction,
                    bounciness = 0f
                };
            }
        }

        public void ResetPosition()
        {
            StopMoving();
            body.position = initialPosition;
            body.rotation = initialRotation;
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                held = pressed = Vector2.zero;
                return;
            }

            held.x = keyboard.wKey.ReadValue() - keyboard.sKey.ReadValue();
            held.y = keyboard.aKey.ReadValue() - keyboard.dKey.ReadValue();

            if (keyboard.wKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame)
                pressed.x = (keyboard.wKey.wasPressedThisFrame ? 1 : 0) - (keyboard.sKey.wasPressedThisFrame ? 1 : 0);
            if (keyboard.aKey.wasPressedThisFrame || keyboard.dKey.wasPressedThisFrame)
                pressed.y = (keyboard.aKey.wasPressedThisFrame ? 1 : 0) - (keyboard.dKey.wasPressedThisFrame ? 1 : 0);
        }

        private void FixedUpdate()
        {
            float drive = held.x != 0f ? held.x : pressed.x;
            float turn = held.y != 0f ? held.y : pressed.y;
            pressed = Vector2.zero;

            if ((drive != 0f || turn != 0f) && body.IsSleeping())
                body.WakeUp();

            if (Mathf.Approximately(drive, 0f))
            {
                body.linearVelocity = Vector2.zero;
                body.angularVelocity = 0f;
                return;
            }

            Vector2 moveDir = (Vector2)transform.right * Mathf.Sign(drive);
            float effectiveTurn = drive < 0f ? -turn : turn;
            float angularVel = effectiveTurn * turnSpeed;

            Vector2 finalVelocity = moveDir * (Mathf.Abs(drive) * speed);

            if (ProcessWallContact(moveDir, effectiveTurn, ref angularVel, ref finalVelocity))
            {
                body.linearVelocity = finalVelocity;
                body.angularVelocity = angularVel;
                return;
            }

            body.linearVelocity = finalVelocity;
            body.angularVelocity = angularVel;
        }

        private bool ProcessWallContact(Vector2 moveDir, float effectiveTurn, ref float angularVel, ref Vector2 velocity)
        {
            int count = body.GetContacts(contacts);
            if (count == 0)
                return false;

            for (int i = 0; i < count; i++)
            {
                Vector2 normal = contacts[i].normal;
                float intoWallDot = Vector2.Dot(moveDir, -normal);
                if (intoWallDot <= -0.05f)
                    continue;

                Vector2 tangent1 = new Vector2(-normal.y, normal.x);
                Vector2 tangent2 = -tangent1;
                Vector2 wallDir = Vector2.Dot(moveDir, tangent1) >= Vector2.Dot(moveDir, tangent2) ? tangent1 : tangent2;

                float angleToWall = Vector2.Angle(moveDir, wallDir);
                float signedToWall = Vector2.SignedAngle(moveDir, wallDir);

                bool isSteering = !Mathf.Approximately(effectiveTurn, 0f);
                bool steeringIntoWall = isSteering && Mathf.Sign(effectiveTurn) != Mathf.Sign(signedToWall);

                if (angleToWall > maxSlideAngle)
                {
                    velocity = Vector2.zero;
                    if (steeringIntoWall)
                        angularVel *= turnIntoWallFactor;
                    return true;
                }

                if (!isSteering)
                {
                    angularVel = Mathf.Clamp(signedToWall * 8f, -wallAlignSpeed, wallAlignSpeed);
                }
                else if (steeringIntoWall)
                {
                    angularVel *= turnIntoWallFactor;
                }

                float slideSpeed = velocity.magnitude * Mathf.Cos(angleToWall * Mathf.Deg2Rad) * (1f - wallFriction * 0.5f);
                velocity = wallDir * slideSpeed;
                return true;
            }

            return false;
        }

        private void OnDisable()
        {
            StopMoving();
        }

        private void StopMoving()
        {
            held = pressed = Vector2.zero;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }
    }
}
