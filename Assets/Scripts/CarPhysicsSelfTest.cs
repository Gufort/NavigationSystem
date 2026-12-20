using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Navigation
{
    /// <summary>
    /// Автоматическая проверка физики машины в Play Mode.
    ///
    /// Запуск:
    /// - меню Navigation > Проверить физику машины (входит в Play Mode и выходит после проверки);
    /// - либо добавить компонент на любой объект сцены и нажать Play.
    ///
    /// Проверки идут на отдельных временных объектах далеко от игрового поля,
    /// поэтому не мешают сцене и удаляются после завершения.
    /// </summary>
    public sealed class CarPhysicsSelfTest : MonoBehaviour
    {
        public const string MenuRequestKey = "Navigation.CarPhysicsSelfTestRequested";

        private const string LogPrefix = "[CarPhysicsSelfTest]";
        private static readonly Vector2 TestOrigin = new Vector2(1000f, 1000f);

        private readonly List<string> failures = new List<string>();
        private Rigidbody2D testBody;
        private CarMovement testCar;
        private int passed;
        private bool autoExit;
        private bool quitApplication;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            bool requested = false;
            bool quitAfterRun = false;

#if UNITY_EDITOR
            if (UnityEditor.SessionState.GetBool(MenuRequestKey, false))
            {
                UnityEditor.SessionState.SetBool(MenuRequestKey, false);
                requested = true;
            }
#endif

            if (!requested)
            {
                string[] arguments = System.Environment.GetCommandLineArgs();
                for (int i = 0; i < arguments.Length; i++)
                {
                    if (arguments[i] != "-carPhysicsSelfTest")
                        continue;

                    requested = true;
                    quitAfterRun = true;
                    break;
                }
            }

            if (!requested)
                return;

            GameObject runnerObject = new GameObject("CarPhysicsSelfTestRunner");
            DontDestroyOnLoad(runnerObject);
            CarPhysicsSelfTest runner = runnerObject.AddComponent<CarPhysicsSelfTest>();
            runner.autoExit = true;
            runner.quitApplication = quitAfterRun;
        }

        private void Start()
        {
            StartCoroutine(RunAll());
        }

        private IEnumerator RunAll()
        {
            CreateTestCar();
            yield return null;

            yield return StartCoroutine(TestStandstillSteering());
            yield return StartCoroutine(TestAccelerationAndInertia());
            yield return StartCoroutine(TestBraking());
            yield return StartCoroutine(TestReverse());
            yield return StartCoroutine(TestTurningAndGrip());
            yield return StartCoroutine(TestSidewaysGrip());
            yield return StartCoroutine(TestCornerContact());

            DestroyTestCar();
            Finish();
        }

        private void CreateTestCar()
        {
            GameObject carObject = new GameObject("CarPhysicsSelfTestCar");
            carObject.transform.position = TestOrigin;

            testBody = carObject.AddComponent<Rigidbody2D>();
            testBody.gravityScale = 0f;
            testBody.linearDamping = 0f;
            testBody.angularDamping = 0.05f;

            BoxCollider2D carCollider = carObject.AddComponent<BoxCollider2D>();
            carCollider.size = new Vector2(1.34f, 0.82f);

            testCar = carObject.AddComponent<CarMovement>();
        }

        private void DestroyTestCar()
        {
            if (testCar != null)
                Destroy(testCar.gameObject);
        }

        private IEnumerator TestStandstillSteering()
        {
            ResetCar(TestOrigin);
            float startRotation = testBody.rotation;
            Vector2 startPosition = testBody.position;

            testCar.SetControls(0f, 1f); // руль до упора влево, газ не нажат
            yield return StartCoroutine(WaitSteps(100));

            float rotationDelta = Mathf.Abs(Mathf.DeltaAngle(startRotation, testBody.rotation));
            float displacement = (testBody.position - startPosition).magnitude;
            Check("Не вращается на месте",
                rotationDelta < 0.05f && displacement < 0.001f && testCar.SteerAngle > testCar.MaxSteerAngle * 0.95f,
                $"поворот {rotationDelta:F3}°, смещение {displacement:F4} м, колёса {testCar.SteerAngle:F1}°");
        }

        private IEnumerator TestAccelerationAndInertia()
        {
            ResetCar(TestOrigin);
            testCar.SetControls(1f, 0f);
            yield return StartCoroutine(WaitSteps(1));
            float speedAfterOneStep = testCar.ForwardSpeed;

            yield return StartCoroutine(WaitSteps(249)); // всего 5 секунд
            float speed = testCar.ForwardSpeed;
            float rotation = Mathf.Abs(Mathf.DeltaAngle(0f, testBody.rotation));

            bool gradualStart = speedAfterOneStep > 0.001f && speedAfterOneStep < testCar.MaxSpeed * 0.2f;
            bool reachesMax = speed > testCar.MaxSpeed * 0.9f && speed <= testCar.MaxSpeed + 0.05f;
            Check("Плавный разгон с инерцией",
                gradualStart && reachesMax && rotation < 0.5f,
                $"за шаг {speedAfterOneStep:F3} м/с, за 5 с {speed:F2} м/с (максимум {testCar.MaxSpeed:F2}), поворот {rotation:F2}°");
        }

        private IEnumerator TestBraking()
        {
            ResetCar(TestOrigin);
            testCar.SetControls(1f, 0f);
            yield return StartCoroutine(WaitSteps(150)); // 3 секунды разгона
            float speedBefore = testCar.ForwardSpeed;

            testCar.SetThrottle(0f);
            testCar.SetBrake(1f);
            yield return StartCoroutine(WaitSteps(60)); // 1.2 секунды торможения
            float speedAfter = testCar.ForwardSpeed;
            Vector2 positionAfterStop = testBody.position;

            yield return StartCoroutine(WaitSteps(25));
            float creep = (testBody.position - positionAfterStop).magnitude;

            Check("Торможение останавливает машину",
                speedBefore > 1.5f && Mathf.Abs(speedAfter) < 0.02f && Mathf.Abs(testCar.ForwardSpeed) < 0.02f && creep < 0.01f,
                $"до {speedBefore:F2} м/с, после {speedAfter:F3} м/с, откат {creep:F4} м");
        }

        private IEnumerator TestReverse()
        {
            ResetCar(TestOrigin);
            testCar.SetControls(-1f, 0f);
            yield return StartCoroutine(WaitSteps(150));
            float speed = testCar.ForwardSpeed;
            float rotation = Mathf.Abs(Mathf.DeltaAngle(0f, testBody.rotation));
            Check("Задний ход",
                speed < -testCar.MaxReverseSpeed * 0.85f
                && speed >= -(testCar.MaxReverseSpeed + 0.05f)
                && rotation < 0.5f,
                $"скорость {speed:F2} м/с (максимум назад {testCar.MaxReverseSpeed:F2}), поворот {rotation:F2}°");

            ResetCar(TestOrigin);
            testCar.SetControls(-1f, 1f); // назад с рулём влево: корпус должен поворачивать вправо (по часовой)
            yield return StartCoroutine(WaitSteps(75));
            float reverseTurn = Mathf.DeltaAngle(0f, testBody.rotation);
            Check("Руль на заднем ходу работает зеркально",
                reverseTurn < -1f,
                $"поворот {reverseTurn:F1}° (ожидается отрицательный)");
        }

        private IEnumerator TestTurningAndGrip()
        {
            ResetCar(TestOrigin);
            testCar.SetControls(1f, 1f);
            yield return StartCoroutine(WaitSteps(200)); // руль до упора, скорость и поворот установились

            float maxLateralError = 0f;
            float maxKinematicError = 0f;
            float maxRadiusError = 0f;
            float yawSum = 0f;

            for (int i = 0; i < 25; i++)
            {
                yield return new WaitForFixedUpdate();

                Vector2 forward = testCar.transform.right;
                Vector2 left = testCar.transform.up;
                float halfBase = testCar.WheelBase * 0.5f;
                Vector2 frontPosition = testBody.position + forward * halfBase;
                Vector2 rearPosition = testBody.position - forward * halfBase;
                Vector2 frontVelocity = testBody.GetPointVelocity(frontPosition);
                Vector2 rearVelocity = testBody.GetPointVelocity(rearPosition);

                float steerRadians = testCar.SteerAngle * Mathf.Deg2Rad;
                Vector2 frontForward = forward * Mathf.Cos(steerRadians) + left * Mathf.Sin(steerRadians);
                Vector2 frontLeft = new Vector2(-frontForward.y, frontForward.x);

                // Боковая скорость колёс должна быть почти нулевой — машина не скользит боком.
                float rearLateral = Mathf.Abs(Vector2.Dot(rearVelocity, left));
                float frontLateral = Mathf.Abs(Vector2.Dot(frontVelocity, frontLeft));
                maxLateralError = Mathf.Max(maxLateralError, Mathf.Max(rearLateral, frontLateral));

                // Для поворота без скольжения omega = v * tan(угол руля) / база.
                float yawRate = testBody.angularVelocity * Mathf.Deg2Rad;
                float rearForwardSpeed = Vector2.Dot(rearVelocity, forward);
                float expectedYawRate = rearForwardSpeed * Mathf.Tan(steerRadians) / testCar.WheelBase;
                maxKinematicError = Mathf.Max(maxKinematicError, Mathf.Abs(yawRate - expectedYawRate));
                yawSum += yawRate;

                if (Mathf.Abs(yawRate) > 0.01f)
                {
                    float radius = Mathf.Abs(rearForwardSpeed / yawRate);
                    float expectedRadius = testCar.WheelBase / Mathf.Tan(Mathf.Abs(steerRadians));
                    maxRadiusError = Mathf.Max(maxRadiusError, Mathf.Abs(radius - expectedRadius));
                }
            }

            Check("Поворот без бокового скольжения",
                yawSum > 0f && maxLateralError < 0.15f && maxKinematicError < 0.05f && maxRadiusError < 0.08f
                && testCar.SteerAngle > testCar.MaxSteerAngle * 0.95f,
                $"боковая скорость осей ≤ {maxLateralError:F3} м/с, ошибка угл. скорости ≤ {maxKinematicError:F3} рад/с, " +
                $"ошибка радиуса ≤ {maxRadiusError:F3} м, колёса {testCar.SteerAngle:F1}°");
        }

        private IEnumerator TestSidewaysGrip()
        {
            ResetCar(TestOrigin);
            testBody.linearVelocity = testCar.transform.up * 1.5f; // толкаем машину боком
            yield return StartCoroutine(WaitSteps(40));

            float sideSpeed = Vector2.Dot(testBody.linearVelocity, testCar.transform.up);
            float forwardSpeed = Vector2.Dot(testBody.linearVelocity, testCar.transform.right);
            float rotation = Mathf.Abs(Mathf.DeltaAngle(0f, testBody.rotation));

            Check("Шины гасят боковое скольжение",
                Mathf.Abs(sideSpeed) < 0.05f && Mathf.Abs(forwardSpeed) < 0.05f && rotation < 3f,
                $"боковая скорость {sideSpeed:F3} м/с, продольная {forwardSpeed:F3} м/с, поворот {rotation:F2}°");
        }

        private IEnumerator TestCornerContact()
        {
            Vector2 cornerOrigin = TestOrigin + new Vector2(0f, -20f);
            GameObject walls = new GameObject("CarPhysicsSelfTestWalls");

            // Угол из двух стен: вертикальная впереди (грань x = +0.8) и горизонтальная снизу (грань y = -0.45).
            CreateBox(walls.transform, cornerOrigin + new Vector2(1.0f, 0f), new Vector2(0.4f, 4f));
            CreateBox(walls.transform, cornerOrigin + new Vector2(0f, -0.7f), new Vector2(4f, 0.5f));

            ResetCar(cornerOrigin);
            testCar.SetControls(1f, -1f); // газ вперёд и руль вправо: упираемся в угол
            yield return StartCoroutine(WaitSteps(100)); // 2 секунды
            float rotationAtTwoSeconds = testBody.rotation;
            yield return StartCoroutine(WaitSteps(50)); // ещё 1 секунда

            float settledRotation = Mathf.Abs(Mathf.DeltaAngle(0f, testBody.rotation));
            float lateRotation = Mathf.Abs(Mathf.DeltaAngle(rotationAtTwoSeconds, testBody.rotation));
            float angularSpeed = Mathf.Abs(testBody.angularVelocity);
            Vector2 offset = testBody.position - cornerOrigin;
            bool insideNook = offset.x < 0.3f && offset.y > -0.12f;

            Check("Угол не проворачивает машину вокруг точки касания",
                settledRotation < 25f && lateRotation < 2f && angularSpeed < 15f && insideNook,
                $"поворот {settledRotation:F2}°, доворот за последнюю секунду {lateRotation:F2}°, " +
                $"угловая скорость {angularSpeed:F1}°/с, смещение ({offset.x:F3}; {offset.y:F3})");

            walls.SetActive(false);
            Destroy(walls);
        }

        private static void CreateBox(Transform parent, Vector2 position, Vector2 size)
        {
            GameObject boxObject = new GameObject("Wall");
            boxObject.transform.SetParent(parent, false);
            boxObject.transform.position = position;
            BoxCollider2D box = boxObject.AddComponent<BoxCollider2D>();
            box.size = size;
        }

        private void ResetCar(Vector2 position)
        {
            testCar.StopMoving();
            testBody.position = position;
            testBody.rotation = 0f;
            testBody.linearVelocity = Vector2.zero;
            testBody.angularVelocity = 0f;
            Physics2D.SyncTransforms();
        }

        private static IEnumerator WaitSteps(int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                // Один WaitForFixedUpdate — ровно один шаг физики (0.02 с в настройках проекта).
                yield return new WaitForFixedUpdate();
            }
        }

        private void Check(string name, bool condition, string details)
        {
            if (condition)
            {
                passed++;
                Debug.Log($"{LogPrefix} PASS: {name} ({details})");
                return;
            }

            failures.Add(name);
            Debug.LogError($"{LogPrefix} FAIL: {name} ({details})");
        }

        private void Finish()
        {
            int total = passed + failures.Count;
            if (failures.Count == 0)
            {
                Debug.Log($"{LogPrefix} Все проверки пройдены: {passed}/{total}.");
            }
            else
            {
                Debug.LogError($"{LogPrefix} Провалено {failures.Count} из {total}: {string.Join(", ", failures)}");
            }

            if (autoExit)
            {
#if UNITY_EDITOR
                if (Application.isEditor)
                    UnityEditor.EditorApplication.isPlaying = false;
#endif
                if (quitApplication && !Application.isEditor)
                    Application.Quit(failures.Count == 0 ? 0 : 1);
            }

            Destroy(gameObject);
        }
    }
}
