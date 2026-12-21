using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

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
        [SerializeField, Range(0f, 1f)] private float wallFriction = 0.15f;

        private Rigidbody2D body;
        private Vector2 initialPosition;
        private float initialRotation;
        private Vector2 command;
        private float brakeCommand;
        private BoxCollider2D hull;
        private readonly List<Collider2D> nearby = new(8);

        public event System.Action PositionReset;

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            body.gravityScale = 0f;
            initialPosition = body.position;
            initialRotation = body.rotation;

            if (TryGetComponent(out hull))
            {
                hull.sharedMaterial = new PhysicsMaterial2D("CarLightFriction")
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

        public void Forward() => Forward(1);
        public void Back() => Back(1);
        public void Left() => Left(1);
        public void Right() => Right(1);
        public void Forward(float power) => command.x += Mathf.Clamp01(power);
        public void Back(float power) => command.x -= Mathf.Clamp01(power);
        public void Left(float power) => command.y += Mathf.Clamp01(power);
        public void Right(float power) => command.y -= Mathf.Clamp01(power);
        public void Brake(float power) => brakeCommand = Mathf.Max(brakeCommand, Mathf.Clamp01(power));
        public float CurrentSpeed => body.linearVelocity.magnitude;

        private void FixedUpdate()
        {
            float brake = brakeCommand;
            float drive = Mathf.Clamp(command.x, -1f, 1f);
            float turn = Mathf.Clamp(command.y, -1f, 1f);
            command = Vector2.zero;
            brakeCommand = 0;

            if ((drive != 0 || turn != 0 || brake != 0) && body.IsSleeping())
                body.WakeUp();

            float heading = body.rotation * Mathf.Deg2Rad;
            Vector2 forward = new Vector2(Mathf.Cos(heading), Mathf.Sin(heading));
            float currentSpeed = Vector2.Dot(body.linearVelocity, forward);
            float nextSpeed = CalculateSpeed(currentSpeed, drive, brake, Time.fixedDeltaTime);
            if (nextSpeed == 0f)
            {
                StopMoving();
                return;
            }

            Vector2 velocity = forward * nextSpeed;
            float angularSpeed = turn * nextSpeed / turnRadius * Mathf.Rad2Deg;
            float fraction = FreeStep(forward, velocity * Time.fixedDeltaTime, angularSpeed * Time.fixedDeltaTime);
            // Если упирается только свес, ограничиваем выворот колёс до
            // доступного угла. Направление поступательного движения не меняем.
            if (fraction < 1f && angularSpeed != 0f && FreeStep(forward, velocity * Time.fixedDeltaTime, 0) >= 1f)
            {
                float low = 0f, high = 1f;
                for (int i = 0; i < 5; i++)
                {
                    float middle = (low + high) * .5f;
                    if (FreeStep(forward, velocity * Time.fixedDeltaTime, angularSpeed * Time.fixedDeltaTime * middle) >= 1f)
                        low = middle;
                    else
                        high = middle;
                }
                angularSpeed *= low;
                fraction = 1f;
            }

            // Руль меняет направление только на пройденном участке пути.
            body.linearVelocity = velocity * fraction;
            body.angularVelocity = angularSpeed * fraction;
        }

        private float CalculateSpeed(float currentSpeed, float drive, float brake, float deltaTime)
        {
            // Сильный тормоз подавляет тягу. Слабый снижает целевую скорость.
            if (brake >= .65f || (drive == 0 && brake > 0))
                return Mathf.MoveTowards(currentSpeed, 0, Mathf.Lerp(coastDeceleration, braking, brake) * deltaTime);

            drive *= 1 - brake;
            if (drive == 0f)
                return Mathf.MoveTowards(currentSpeed, 0f, coastDeceleration * deltaTime);

            if (drive * currentSpeed < 0f)
                return Mathf.MoveTowards(currentSpeed, 0f, braking * deltaTime);

            float targetSpeed = drive * (drive > 0f ? speed : reverseSpeed);
            return Mathf.MoveTowards(currentSpeed, targetSpeed, Mathf.Lerp(acceleration, braking, brake) * deltaTime);
        }

        public float ReverseClearance(float distance, float steering)
        {
            Vector2 forward = transform.right;
            return distance * FreeStep(forward, -forward * distance,
                -distance * steering / turnRadius * Mathf.Rad2Deg);
        }

        // Сколько из первых сантиметров пути можно пройти до касания кузовом.
        // Проверяем начало манёвра из текущей позы, включая вынос углов.
        public float ForwardClearance(float distance)
        {
            Vector2 forward = transform.right;
            Vector2 step = forward * distance;
            float straight = FreeStep(forward, step, 0);
            if (straight >= 1f) return distance;
            // После дефаззификации крутой поворот даёт около 0.9, а не 1.
            float angle = .9f * distance / turnRadius * Mathf.Rad2Deg;
            return distance * Mathf.Max(straight, Mathf.Max(
                FreeStep(forward, step, angle), FreeStep(forward, step, -angle)));
        }

        private float FreeStep(Vector2 axisX, Vector2 displacement, float rotation)
        {
            if (hull == null || !hull.enabled) return 1f;

            // Учитываем и движение центра, и вынос угла кузова при повороте.
            Bounds bounds = hull.bounds;
            const float margin = .001f;
            float reach = displacement.magnitude + bounds.extents.magnitude * Mathf.Abs(rotation * Mathf.Deg2Rad);
            Vector2 size = (Vector2)bounds.size + Vector2.one * (2f * (reach + margin + 2f * Physics2D.defaultContactOffset));
            var filter = new ContactFilter2D { useTriggers = false };
            filter.SetLayerMask(Physics2D.GetLayerCollisionMask(hull.gameObject.layer));
            int count = gameObject.scene.GetPhysicsScene2D().OverlapBox(bounds.center, size, 0f, filter, nearby);

            Vector2 center = (Vector2)bounds.center - body.position;
            Vector2 axisY = Vector2.Perpendicular(axisX);
            Vector2 half = Vector2.Scale(hull.size, transform.lossyScale) * .5f;
            float radians = rotation * Mathf.Deg2Rad;
            float sin = Mathf.Sin(radians);
            float cos = Mathf.Cos(radians);
            float allowed = 1f;
            for (int i = 0; i < count; i++)
            {
                Collider2D wall = nearby[i];
                if (wall.attachedRigidbody == body || Physics2D.GetIgnoreCollision(hull, wall)) continue;

                var current = hull.Distance(wall);
                if (!current.isValid || current.distance > margin + reach) continue;

                // Нормаль направлена от стены к машине. Проверяем все четыре
                // угла относительно разделяющей плоскости ближайшего контакта.
                Vector2 normal = current.normal;
                float clearance = Mathf.Max(0, current.distance - margin);
                // У параллельной стены нормаль может отличаться на доли градуса.
                float travel = Mathf.Abs(Vector2.Dot(axisX, normal)) < .0002f
                    ? 0f : Vector2.Dot(displacement, normal);
                // Даже при сближении центра со стеной край кузова может
                // отойти от неё за счёт поворота. Проверяем движение углов.
                float extent = Mathf.Abs(Vector2.Dot(axisX, normal) * half.x)
                             + Mathf.Abs(Vector2.Dot(axisY, normal) * half.y);
                for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                {
                    Vector2 corner = center + axisX * (half.x * x) + axisY * (half.y * y);
                    Vector2 delta = corner * (cos - 1f) + Vector2.Perpendicular(corner) * sin;
                    float approach = -travel - Vector2.Dot(delta, normal);
                    if (approach <= 1e-6f) continue;
                    float offset = extent + Vector2.Dot(corner - center, normal);
                    float available = clearance + Mathf.Max(0f, offset);
                    allowed = Mathf.Min(allowed, available / approach);
                }
            }
            return allowed;
        }

        private void OnDisable()
        {
            StopMoving();
        }

        public void StopMoving()
        {
            command = Vector2.zero;
            brakeCommand = 0;
            if (body != null)
            {
                body.linearVelocity = Vector2.zero;
                body.angularVelocity = 0f;
            }
        }
    }
}
