using UnityEngine;

namespace Navigation
{
    /// <summary>
    /// Реалистичная физика автомобиля для вида сверху.
    ///
    /// Машина не телепортируется и не получает скорость напрямую: скрипт считает
    /// импульсы тяги, торможения и сцепления шин и прикладывает их к осям через
    /// Rigidbody2D. За счёт этого вес и момент инерции тела реально влияют на движение,
    /// а столкновения со стенами обрабатывает физический движок.
    ///
    /// Модель простая, «велосипедная» (две оси):
    /// - передние колёса повёрнуты на угол руля, задние всегда смотрят вдоль кузова;
    /// - шины гасят боковую скорость осей, пока хватает сцепления, поэтому машина
    ///   катится туда, куда направлены колёса, а не скользит боком;
    /// - на месте машина не вращается: без движения колёса не создают момент поворота;
    /// - если машина упёрлась в угол, шины не дают осям смещаться вбок, поэтому кузов
    ///   не проворачивается вокруг точки касания.
    ///
    /// Оси координат: нос машины смотрит вдоль transform.right, левый борт — вдоль transform.up.
    /// Руль: +1 — влево (против часовой стрелки), -1 — вправо.
    /// Газ: +1 — вперёд, -1 — назад (при движении вперёд сначала тормозит).
    /// </summary>
    [DefaultExecutionOrder(100)] // выполняется после контроллеров (CarWasd, автопилота), задающих управление
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class CarMovement : MonoBehaviour
    {
        private const float GravityAcceleration = 9.81f;
        private const float DirectionSwitchSpeed = 0.05f;
        private const int TireSolverIterations = 8;

        [Header("Двигатель и тормоза")]
        [SerializeField, Min(0f), Tooltip("Максимальная скорость вперёд, м/с")]
        private float maxSpeed = 3f;
        [SerializeField, Min(0f), Tooltip("Максимальная скорость заднего хода, м/с")]
        private float maxReverseSpeed = 1.5f;
        [SerializeField, Min(0f), Tooltip("Максимальное ускорение двигателя, м/с²")]
        private float acceleration = 2f;
        [SerializeField, Min(0f), Tooltip("Замедление при торможении, м/с²")]
        private float brakeDeceleration = 4f;
        [SerializeField, Min(0f), Tooltip("Замедление при движении накатом, м/с²")]
        private float coastDeceleration = 0.8f;

        [Header("Руль и геометрия")]
        [SerializeField, Range(5f, 60f), Tooltip("Максимальный угол поворота передних колёс, градусы")]
        private float maxSteerAngle = 30f;
        [SerializeField, Min(0f), Tooltip("Скорость поворота руля, градусы в секунду")]
        private float steerRate = 90f;
        [SerializeField, Min(0f), Tooltip("Скорость возврата руля в центр, градусы в секунду")]
        private float steerReturnRate = 120f;
        [SerializeField, Min(0.05f), Tooltip("Расстояние между передней и задней осью, м")]
        private float wheelBase = 0.8f;

        [Header("Вес и сцепление шин")]
        [SerializeField, Range(0.1f, 0.9f), Tooltip("Доля веса машины на передней оси")]
        private float frontAxleWeight = 0.5f;
        [SerializeField, Min(0.05f), Tooltip("Коэффициент сцепления шин с дорогой (1 — сухой асфальт)")]
        private float tireGrip = 1f;
        [SerializeField, Range(0f, 1f), Tooltip("Трение корпуса о стены (чтобы машина не застревала углами)")]
        private float bodyFriction = 0.05f;

        private Rigidbody2D body;
        private Vector2 initialPosition;
        private float initialRotation;

        // Постоянные команды: действуют, пока их не изменят или не сбросят.
        private float throttleInput;
        private float brakeInput;
        private float steeringInput;

        // Разовые команды CarWasd: копятся до шага физики и затем сбрасываются.
        private Vector2 command;

        private float steerAngle;

        public event System.Action PositionReset;

        /// <summary>Максимальная скорость вперёд, м/с.</summary>
        public float MaxSpeed => maxSpeed;

        /// <summary>Максимальная скорость заднего хода, м/с.</summary>
        public float MaxReverseSpeed => maxReverseSpeed;

        /// <summary>Максимальный угол поворота передних колёс, градусы.</summary>
        public float MaxSteerAngle => maxSteerAngle;

        /// <summary>Расстояние между осями, м.</summary>
        public float WheelBase => wheelBase;

        /// <summary>Текущая скорость вдоль кузова, м/с (отрицательная — задний ход).</summary>
        public float ForwardSpeed => body != null ? Vector2.Dot(body.linearVelocity, transform.right) : 0f;

        /// <summary>Текущий угол поворота передних колёс, градусы (+ влево).</summary>
        public float SteerAngle => steerAngle;

        /// <summary>Задаёт газ: -1 — полный назад, 0 — нет тяги, +1 — полный вперёд.</summary>
        public void SetThrottle(float value)
        {
            throttleInput = Mathf.Clamp(value, -1f, 1f);
        }

        /// <summary>Задаёт тормоз: 0 — отпущен, 1 — максимальное торможение.</summary>
        public void SetBrake(float value)
        {
            brakeInput = Mathf.Clamp01(value);
        }

        /// <summary>Задаёт руль: -1 — до упора вправо, 0 — прямо, +1 — до упора влево.</summary>
        public void SetSteering(float value)
        {
            steeringInput = Mathf.Clamp(value, -1f, 1f);
        }

        /// <summary>Одновременно задаёт газ и руль (удобно для автопилота).</summary>
        public void SetControls(float throttle, float steering)
        {
            SetThrottle(throttle);
            SetSteering(steering);
        }

        /// <summary>Сбрасывает газ, тормоз и руль, не меняя скорость машины.</summary>
        public void ReleaseControls()
        {
            throttleInput = 0f;
            brakeInput = 0f;
            steeringInput = 0f;
            command = Vector2.zero;
        }

        // Разовые команды для отладочного CarWasd: действуют один шаг физики.
        public void Forward() => command.x += 1f;
        public void Back() => command.x -= 1f;
        public void Left() => command.y += 1f;
        public void Right() => command.y -= 1f;

        /// <summary>Мгновенно останавливает машину и сбрасывает управление.</summary>
        public void StopMoving()
        {
            ReleaseControls();
            steerAngle = 0f;

            if (body == null)
                return;

            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        /// <summary>Возвращает машину в стартовую позицию и останавливает её.</summary>
        public void ResetPosition()
        {
            StopMoving();
            body.position = initialPosition;
            body.rotation = initialRotation;
            PositionReset?.Invoke();
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            // Вид сверху: гравитация не тянет машину вниз по экрану,
            // а вес учитывается в сцеплении шин.
            body.gravityScale = 0f;
            initialPosition = body.position;
            initialRotation = body.rotation;

            // Корпус скользит по стенам почти без трения: за сцепление отвечают шины,
            // а трение корпуса только мешало бы выбираться из углов.
            if (TryGetComponent(out Collider2D bodyCollider))
            {
                bodyCollider.sharedMaterial = new PhysicsMaterial2D("CarBodyLowFriction")
                {
                    friction = bodyFriction,
                    bounciness = 0f
                };
            }
        }

        private void FixedUpdate()
        {
            // 1. Берём управление на этот шаг физики.
            float throttle = Mathf.Clamp(throttleInput + command.x, -1f, 1f);
            float steering = Mathf.Clamp(steeringInput + command.y, -1f, 1f);
            float brake = Mathf.Clamp01(brakeInput);
            command = Vector2.zero;

            float deltaTime = Time.fixedDeltaTime;
            UpdateSteeringAngle(steering, deltaTime);

            // 2. Геометрия и инерционные характеристики машины.
            float mass = Mathf.Max(body.mass, 0.0001f);
            // Момент инерции берётся у Rigidbody2D (считается по коллайдеру и массе).
            // Запасное значение нужно только на случай некорректно настроенного тела.
            float inertia = body.inertia > 0.0001f ? body.inertia : mass * wheelBase * wheelBase * 0.25f;

            Vector2 forward = transform.right;
            Vector2 left = transform.up;
            Vector2 centerOfMass = body.worldCenterOfMass;
            Vector2 frontPosition = body.position + forward * (wheelBase * 0.5f);
            Vector2 rearPosition = body.position - forward * (wheelBase * 0.5f);
            Vector2 frontWheelForward = Rotate(forward, steerAngle);
            Vector2 frontWheelLeft = Perp(frontWheelForward);

            float speedForward = Vector2.Dot(body.linearVelocity, forward);

            // 3. Газ в противоположную сторону движения сначала работает как тормоз,
            //    и только после остановки включает задний ход.
            float engineInput = 0f;
            float braking = brake;
            if (!Mathf.Approximately(throttle, 0f))
            {
                bool movingOpposite = (throttle > 0f && speedForward < -DirectionSwitchSpeed)
                                   || (throttle < 0f && speedForward > DirectionSwitchSpeed);
                if (movingOpposite)
                    braking = Mathf.Clamp01(braking + Mathf.Abs(throttle));
                else
                    engineInput = throttle;
            }

            if ((!Mathf.Approximately(engineInput, 0f) || braking > 0f) && body.IsSleeping())
                body.WakeUp();

            // 4. Предельный импульс сцепления каждой оси за шаг.
            //    Вес машины = масса * g, он распределён между осями.
            float weight = mass * GravityAcceleration;
            float frontShare = Mathf.Clamp01(frontAxleWeight);
            float rearShare = 1f - frontShare;

            Axle front = new Axle
            {
                Position = frontPosition,
                Forward = frontWheelForward,
                Lateral = frontWheelLeft,
                Offset = frontPosition - centerOfMass,
                Grip = tireGrip * weight * frontShare * deltaTime
            };
            Axle rear = new Axle
            {
                Position = rearPosition,
                Forward = forward,
                Lateral = left,
                Offset = rearPosition - centerOfMass,
                Grip = tireGrip * weight * rearShare * deltaTime
            };

            // 5. Продольные импульсы: тяга задней оси, тормоз или сопротивление качению.
            //    Считаем их на копии скорости, чтобы потом одним набором импульсов
            //    отдать результат физическому движку.
            Vector2 velocity = body.linearVelocity;
            float angularVelocity = body.angularVelocity * Mathf.Deg2Rad;

            if (!Mathf.Approximately(engineInput, 0f))
            {
                float speedLimit = engineInput > 0f ? maxSpeed : maxReverseSpeed;
                float speedAlongEngine = speedForward * Mathf.Sign(engineInput);
                // Тяга плавно убывает при приближении к максимальной скорости.
                float headroom = speedLimit > 0f
                    ? Mathf.Clamp01(1f - Mathf.Max(0f, speedAlongEngine) / speedLimit)
                    : 0f;
                // Задний привод: тяга приложена к задней оси.
                rear.Longitudinal += mass * engineInput * acceleration * headroom * deltaTime;
            }

            if (braking > 0f)
            {
                float deceleration = brakeDeceleration * braking;
                front.Longitudinal += ResistanceImpulse(velocity, angularVelocity, front.Offset, front.Forward,
                    mass, inertia, frontShare, deceleration, deltaTime);
                rear.Longitudinal += ResistanceImpulse(velocity, angularVelocity, rear.Offset, rear.Forward,
                    mass, inertia, rearShare, deceleration, deltaTime);
            }
            else if (Mathf.Approximately(engineInput, 0f))
            {
                // Накат: если водитель ничего не нажимает, машина постепенно замедляется.
                front.Longitudinal += ResistanceImpulse(velocity, angularVelocity, front.Offset, front.Forward,
                    mass, inertia, frontShare, coastDeceleration, deltaTime);
                rear.Longitudinal += ResistanceImpulse(velocity, angularVelocity, rear.Offset, rear.Forward,
                    mass, inertia, rearShare, coastDeceleration, deltaTime);
            }

            // Тяга и торможение не могут превысить сцепление шины с дорогой.
            front.Longitudinal = Mathf.Clamp(front.Longitudinal, -front.Grip, front.Grip);
            rear.Longitudinal = Mathf.Clamp(rear.Longitudinal, -rear.Grip, rear.Grip);

            // 6. Прикладываем продольные импульсы к расчётной скорости.
            ApplyImpulse(ref velocity, ref angularVelocity, front.Offset, front.Forward * front.Longitudinal, mass, inertia);
            ApplyImpulse(ref velocity, ref angularVelocity, rear.Offset, rear.Forward * rear.Longitudinal, mass, inertia);

            // 7. Боковое сцепление. На него остаётся только часть сцепления шины,
            //    не потраченная на тягу и торможение (так называемый круг трения).
            front.LateralLimit = Mathf.Sqrt(Mathf.Max(0f, front.Grip * front.Grip - front.Longitudinal * front.Longitudinal));
            rear.LateralLimit = Mathf.Sqrt(Mathf.Max(0f, rear.Grip * rear.Grip - rear.Longitudinal * rear.Longitudinal));

            // Несколько итераций: импульс на передней оси меняет скорость задней через
            // вращение кузова, поэтому оси «договариваются» о повороте за несколько проходов.
            for (int iteration = 0; iteration < TireSolverIterations; iteration++)
            {
                SolveLateralConstraint(ref velocity, ref angularVelocity, ref front, mass, inertia);
                SolveLateralConstraint(ref velocity, ref angularVelocity, ref rear, mass, inertia);
            }

            // 8. Отдаём готовые импульсы Rigidbody2D. Дальше движок сам двигает машину
            //    и разрешает столкновения со стенами.
            ApplyAxleImpulse(front);
            ApplyAxleImpulse(rear);
        }

        private void UpdateSteeringAngle(float steering, float deltaTime)
        {
            float targetAngle = Mathf.Clamp(steering, -1f, 1f) * maxSteerAngle;
            // Руль возвращается в центр быстрее, чем поворачивается до упора.
            float rate = Mathf.Approximately(steering, 0f) ? steerReturnRate : steerRate;
            steerAngle = Mathf.MoveTowards(steerAngle, targetAngle, rate * deltaTime);
        }

        /// <summary>
        /// Импульс торможения или сопротивления качению для одной оси.
        /// Он стремится остановить колесо, но не больше предела замедления и не меняет знак скорости.
        /// </summary>
        private static float ResistanceImpulse(Vector2 velocity, float angularVelocity, Vector2 offset,
            Vector2 wheelForward, float mass, float inertia, float weightShare, float deceleration, float deltaTime)
        {
            float speedAlongWheel = Vector2.Dot(PointVelocity(velocity, angularVelocity, offset), wheelForward);
            if (Mathf.Abs(speedAlongWheel) < 0.0001f)
                return 0f;

            float effectiveMass = EffectiveMass(mass, inertia, offset, wheelForward);
            // Каждая ось берёт на себя только свою долю замедления,
            // чтобы вместе они не «перетормозили» машину через ноль.
            float impulseToStop = -speedAlongWheel * effectiveMass * weightShare;
            float maxImpulse = mass * deceleration * weightShare * deltaTime;
            return Mathf.Clamp(impulseToStop, -maxImpulse, maxImpulse);
        }

        /// <summary>
        /// Гасит боковую скорость оси, насколько позволяет оставшееся сцепление.
        /// Накопленный импульс хранится в axle.LateralImpulse, чтобы ограничение работало
        /// и между итерациями решателя.
        /// </summary>
        private static void SolveLateralConstraint(ref Vector2 velocity, ref float angularVelocity,
            ref Axle axle, float mass, float inertia)
        {
            float lateralSpeed = Vector2.Dot(PointVelocity(velocity, angularVelocity, axle.Offset), axle.Lateral);
            float effectiveMass = EffectiveMass(mass, inertia, axle.Offset, axle.Lateral);

            // Импульс, который полностью гасит боковую скорость оси...
            float deltaImpulse = -lateralSpeed * effectiveMass;

            // ...но не больше предела сцепления шины.
            float nextImpulse = Mathf.Clamp(axle.LateralImpulse + deltaImpulse, -axle.LateralLimit, axle.LateralLimit);
            float appliedImpulse = nextImpulse - axle.LateralImpulse;
            axle.LateralImpulse = nextImpulse;

            ApplyImpulse(ref velocity, ref angularVelocity, axle.Offset, axle.Lateral * appliedImpulse, mass, inertia);
        }

        private void ApplyAxleImpulse(Axle axle)
        {
            Vector2 impulse = axle.Forward * axle.Longitudinal + axle.Lateral * axle.LateralImpulse;
            if (impulse.sqrMagnitude > 1e-12f)
                body.AddForceAtPosition(impulse, axle.Position, ForceMode2D.Impulse);
        }

        /// <summary>Скорость точки твёрдого тела: скорость центра плюс вращение вокруг центра.</summary>
        private static Vector2 PointVelocity(Vector2 velocity, float angularVelocity, Vector2 offset)
        {
            return velocity + angularVelocity * Perp(offset);
        }

        /// <summary>Применяет импульс к расчётной скорости кузова в точке со смещением offset от центра масс.</summary>
        private static void ApplyImpulse(ref Vector2 velocity, ref float angularVelocity,
            Vector2 offset, Vector2 impulse, float mass, float inertia)
        {
            velocity += impulse / mass;
            angularVelocity += Cross(offset, impulse) / inertia;
        }

        /// <summary>
        /// Импульс в точке с плечом не только двигает кузов, но и раскручивает его,
        /// поэтому «эффективная масса» точки вдоль направления меньше обычной массы.
        /// </summary>
        private static float EffectiveMass(float mass, float inertia, Vector2 offset, Vector2 direction)
        {
            float arm = Cross(offset, direction);
            return 1f / (1f / mass + arm * arm / inertia);
        }

        private static Vector2 Rotate(Vector2 value, float degrees)
        {
            float radians = degrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(radians);
            float sin = Mathf.Sin(radians);
            return new Vector2(value.x * cos - value.y * sin, value.x * sin + value.y * cos);
        }

        private static Vector2 Perp(Vector2 value) => new Vector2(-value.y, value.x);

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private void OnDisable()
        {
            StopMoving();
        }

        private void OnDrawGizmosSelected()
        {
            Vector2 forward = transform.right;
            Vector2 center = transform.position;
            Vector2 frontPosition = center + forward * (wheelBase * 0.5f);
            Vector2 rearPosition = center - forward * (wheelBase * 0.5f);

            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(rearPosition, frontPosition);

            // Передние колёса показываем под текущим углом руля.
            Vector2 frontWheelForward = Rotate(forward, steerAngle);
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(frontPosition + frontWheelForward * 0.25f, frontPosition - frontWheelForward * 0.25f);

            if (Application.isPlaying && body != null)
            {
                Gizmos.color = Color.green;
                Gizmos.DrawLine(body.position, body.position + body.linearVelocity);
            }
        }

        private struct Axle
        {
            public Vector2 Position;       // точка приложения импульса в мире
            public Vector2 Forward;        // направление качения колеса
            public Vector2 Lateral;        // перпендикуляр влево от направления колеса
            public Vector2 Offset;         // от центра масс до оси
            public float Grip;             // максимальный импульс сцепления за шаг
            public float LateralLimit;     // сколько из него осталось на боковую силу
            public float Longitudinal;     // продольный импульс за шаг
            public float LateralImpulse;   // накопленный боковой импульс за шаг
        }
    }
}
