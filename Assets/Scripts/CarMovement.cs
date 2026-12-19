using UnityEngine;

namespace Navigation
{
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class CarMovement : MonoBehaviour
    {
        [SerializeField, Min(0f), Tooltip("Максимальная скорость вперёд, м/с")]
        private float speed = 3f;
        [SerializeField, Min(0f), Tooltip("Максимальная скорость заднего хода, м/с")]
        private float reverseSpeed = 1.5f;
        [SerializeField, Min(0.01f), Tooltip("Ускорение, м/с²")]
        private float acceleration = 2f;
        [SerializeField, Min(0.01f), Tooltip("Замедление при нажатии противоположной клавиши, м/с²")]
        private float braking = 4f;
        [SerializeField, Min(0.01f), Tooltip("Замедление при движении накатом, м/с²")]
        private float coastDeceleration = 0.8f;
        [SerializeField, Min(0.01f), Tooltip("Радиус поворота при полном повороте руля без скольжения, м")]
        private float turnRadius = 1.4323945f;
        [SerializeField, Min(0.01f), Tooltip("Время от центра до полного поворота руля, с")]
        private float steeringTime = 0.35f;
        [SerializeField, Min(0.01f), Tooltip("Время возврата руля из крайнего положения в центр, с")]
        private float steeringReturnTime = 0.25f;
        [SerializeField, Min(0f), Tooltip("Время затухания бокового скольжения, с. При 0 скольжения нет")]
        private float slipDecayTime = 0.08f;
        [SerializeField, Range(0f, 45f)] private float maxSlideAngle = 35f;
        [SerializeField, Min(0f)] private float wallAlignSpeed = 180f;
        [SerializeField, Range(0f, 1f)] private float wallFriction = 0.15f;
        [SerializeField, Range(0.05f, 1f)] private float turnIntoWallFactor = 0.35f;

        private Rigidbody2D body;
        private Vector2 initialPosition;
        private float initialRotation;
        private Vector2 command;
        private float steering;
        private readonly ContactPoint2D[] contacts = new ContactPoint2D[8];

        public event System.Action PositionReset;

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
            PositionReset?.Invoke();
        }

        public void Forward() => command.x += 1f;
        public void Back() => command.x -= 1f;
        public void Left() => command.y += 1f;
        public void Right() => command.y -= 1f;

        private void FixedUpdate()
        {
            float drive = Mathf.Clamp(command.x, -1f, 1f);
            float turn = Mathf.Clamp(command.y, -1f, 1f);
            command = Vector2.zero;

            if ((drive != 0f || turn != 0f) && body.IsSleeping())
                body.WakeUp();

            float dt = Time.fixedDeltaTime;
            float steeringDuration = turn == 0f ? steeringReturnTime : steeringTime;
            steering = Mathf.MoveTowards(steering, turn, dt / steeringDuration);

            Vector2 forward = transform.right;
            float currentSpeed = Vector2.Dot(body.linearVelocity, forward);
            float nextSpeed = CalculateSpeed(currentSpeed, drive, dt);
            if (nextSpeed == 0f)
            {
                body.linearVelocity = Vector2.zero;
                body.angularVelocity = 0f;
                return;
            }


            Vector2 lateralVelocity = body.linearVelocity - forward * currentSpeed;
            float retention = slipDecayTime > 0f ? Mathf.Exp(-dt / slipDecayTime) : 0f;
            Vector2 finalVelocity = forward * nextSpeed + lateralVelocity * retention;
            float effectiveTurn = nextSpeed < 0f ? -steering : steering;
            float angularVel = steering * (nextSpeed / turnRadius) * Mathf.Rad2Deg;

            ProcessWallContact(finalVelocity.normalized, effectiveTurn, ref angularVel, ref finalVelocity);
            body.linearVelocity = finalVelocity;
            body.angularVelocity = angularVel;
        }

        private float CalculateSpeed(float currentSpeed, float drive, float deltaTime)
        {
            if (drive == 0f)
                return Mathf.MoveTowards(currentSpeed, 0f, coastDeceleration * deltaTime);

            if (drive * currentSpeed < 0f)
                return Mathf.MoveTowards(currentSpeed, 0f, braking * deltaTime);

            float targetSpeed = drive * (drive > 0f ? speed : reverseSpeed);
            return Mathf.MoveTowards(currentSpeed, targetSpeed, acceleration * deltaTime);
        }

        private void ProcessWallContact(Vector2 moveDir, float effectiveTurn, ref float angularVel, ref Vector2 velocity)
        {
            int count = body.GetContacts(contacts);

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
                    return;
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
                return;
            }
        }

        private void OnDisable()
        {
            StopMoving();
        }

        public void StopMoving()
        {
            command = Vector2.zero;
            steering = 0f;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }
    }
}
