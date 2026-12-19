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
        [SerializeField, Min(0.01f), Tooltip("Радиус поворота в метрах")]
        private float turnRadius = 1.4323945f;
        [SerializeField, Range(0f, 45f)] private float maxSlideAngle = 35f;
        [SerializeField, Min(0f)] private float wallAlignSpeed = 180f;
        [SerializeField, Range(0f, 1f)] private float wallFriction = 0.15f;
        [SerializeField, Range(0.05f, 1f)] private float turnIntoWallFactor = 0.35f;

        private Rigidbody2D body;
        private Vector2 initialPosition;
        private float initialRotation;
        private Vector2 command;
        private float navigationDrive;
        private float navigationTurnRate;
        private bool navigationRequested;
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

        public float MaxSpeed => speed;

        public void Navigate(float drive, float turnRate)
        {
            navigationDrive = Mathf.Clamp(drive, -1f, 1f);
            navigationTurnRate = turnRate;
            navigationRequested = true;
        }

        public void StopNavigating()
        {
            navigationRequested = false;
            navigationDrive = 0f;
            navigationTurnRate = 0f;
        }

        private void FixedUpdate()
        {
            bool navigating = navigationRequested;
            navigationRequested = false;
            float drive = navigating ? navigationDrive : Mathf.Clamp(command.x, -1f, 1f);
            float turn = Mathf.Clamp(command.y, -1f, 1f);
            command = Vector2.zero;

            if ((drive != 0f || turn != 0f || navigationTurnRate != 0f) && body.IsSleeping())
                body.WakeUp();

            Vector2 forward = transform.right;
            float currentSpeed = Vector2.Dot(body.linearVelocity, forward);
            float nextSpeed = CalculateSpeed(currentSpeed, drive, Time.fixedDeltaTime);

            // Останавливаемся только если реально нет команды.
            // При переключении вперёд/назад через ноль не сбрасываем навигацию.
            if (nextSpeed == 0f && Mathf.Abs(drive) < 0.001f && Mathf.Abs(turn) < 0.001f
                && Mathf.Abs(navigationTurnRate) < 0.001f)
            {
                StopMoving();
                return;
            }

            Vector2 moveDir = forward * Mathf.Sign(nextSpeed);
            float effectiveTurn;
            float angularVel;

            if (navigating)
            {
                float turnSpeed = Mathf.Max(Mathf.Abs(nextSpeed), 1.5f);
                float maxTurnRate = turnSpeed / turnRadius * Mathf.Rad2Deg;
                angularVel = Mathf.Clamp(navigationTurnRate, -maxTurnRate, maxTurnRate);
                effectiveTurn = Mathf.Abs(angularVel) < 0.01f ? 0f : Mathf.Sign(angularVel);
            }
            else
            {
                effectiveTurn = nextSpeed < 0f ? -turn : turn;
                angularVel = turn * (nextSpeed / turnRadius) * Mathf.Rad2Deg;
            }

            Vector2 finalVelocity = forward * nextSpeed;

            ProcessWallContact(moveDir, effectiveTurn, ref angularVel, ref finalVelocity);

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
            if (moveDir.sqrMagnitude < 1e-6f)
                return;

            int count = body.GetContacts(contacts);
            if (count == 0)
                return;

            for (int i = 0; i < count; i++)
            {
                Vector2 normal = contacts[i].normal;
                Vector2 intoWall = -normal;
                if (Vector2.Dot(moveDir, intoWall) <= -0.05f)
                    continue;

                bool isSteering = Mathf.Abs(effectiveTurn) > 0.001f;
                float crossInto = moveDir.x * intoWall.y - moveDir.y * intoWall.x;
                bool steeringIntoWall = isSteering && effectiveTurn * crossInto > 0.01f;

                Vector2 tangentCCW = new Vector2(-normal.y, normal.x);
                float along = Vector2.Dot(velocity, tangentCCW);
                float speedMag = velocity.magnitude;

                Vector2 wallDir;
                if (Mathf.Abs(along) > 0.05f)
                    wallDir = along > 0f ? tangentCCW : -tangentCCW;
                else if (isSteering)
                    wallDir = effectiveTurn > 0f ? -tangentCCW : tangentCCW;
                else
                    wallDir = tangentCCW;

                float angleToWall = Vector2.Angle(moveDir, wallDir);
                if (angleToWall > maxSlideAngle)
                {
                    velocity = Vector2.zero;
                    if (steeringIntoWall)
                        angularVel *= turnIntoWallFactor;
                    return;
                }

                if (!isSteering)
                {
                    float signedToWall = Vector2.SignedAngle(moveDir, wallDir);
                    angularVel = Mathf.Clamp(signedToWall * 8f, -wallAlignSpeed, wallAlignSpeed);
                }
                else if (steeringIntoWall)
                {
                    angularVel *= turnIntoWallFactor;
                }

                float slideSpeed = speedMag * Mathf.Cos(angleToWall * Mathf.Deg2Rad) * (1f - wallFriction * 0.5f);
                if (slideSpeed < 0.05f && !steeringIntoWall && isSteering)
                    slideSpeed = 0.15f;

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
            navigationRequested = false;
            navigationDrive = 0f;
            navigationTurnRate = 0f;
            if (body != null)
            {
                body.linearVelocity = Vector2.zero;
                body.angularVelocity = 0f;
            }
        }
    }
}
