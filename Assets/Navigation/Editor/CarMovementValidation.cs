using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Navigation.Editor
{
    public static class CarMovementValidation
    {
        [MenuItem("Navigation/Validate wall contact")]
        public static void Validate()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Run in Play Mode");
            var scene = SceneManager.CreateScene("WallCheck", new CreateSceneParameters(LocalPhysicsMode.Physics2D));
            try
            {
                var car = new GameObject("Car");
                var wall = new GameObject("Wall");
                SceneManager.MoveGameObjectToScene(car, scene);
                SceneManager.MoveGameObjectToScene(wall, scene);
                var body = car.AddComponent<Rigidbody2D>();
                var hull = car.AddComponent<BoxCollider2D>();
                hull.size = new Vector2(1.34f, .82f);
                var movement = car.AddComponent<CarMovement>();
                wall.transform.position = new Vector3(3, 0, 0);
                wall.transform.localScale = new Vector3(.2f, 40, 1);
                var barrier = wall.AddComponent<BoxCollider2D>();
                Physics2D.SyncTransforms();
                var physics = scene.GetPhysicsScene2D();

                void Step(bool reverse, int steering)
                {
                    if (reverse) movement.Back(); else movement.Forward();
                    if (steering > 0) movement.Left();
                    if (steering < 0) movement.Right();
                    movement.SendMessage("FixedUpdate");
                    physics.Simulate(Time.fixedDeltaTime);
                }

                foreach (float angle in new[] { 0f, 30f, -30f, 65f, -65f, 180f, 150f })
                {
                    bool reverse = angle > 90;
                    movement.StopMoving();
                    body.position = Vector2.zero;
                    body.rotation = angle;
                    for (int i = 0; i < 220; i++) Step(reverse, 0);
                    var position = body.position;
                    float rotation = body.rotation;
                    float gap = hull.Distance(barrier).distance;
                    if (gap < -.001f || gap > .025f || Mathf.Abs(Mathf.DeltaAngle(rotation, angle)) > .01f)
                        throw new Exception($"Approach {angle}: gap {gap}, rotation {rotation}");

                    if (!reverse && movement.ForwardClearance(.15f) > .01f)
                        throw new Exception($"False opening at {angle}");
                    for (int i = 0; i < 150; i++)
                    {
                        Step(reverse, i < 75 ? 1 : -1);
                        if (Vector2.Distance(body.position, position) > .0001f ||
                            Mathf.Abs(Mathf.DeltaAngle(rotation, body.rotation)) > .001f)
                            throw new Exception($"Drift at {angle}: {body.position}, {body.rotation}");
                    }
                    for (int i = 0; i < 30; i++) Step(!reverse, 0);
                    if (body.position.x >= position.x - .05f)
                        throw new Exception($"Unable to retreat at {angle}");
                }
                // При повороте первым упирается угол кузова.
                movement.StopMoving();
                body.position = new Vector2(1.7f, 0);
                body.rotation = 0;
                for (int i = 0; i < 80; i++) Step(false, 1);
                var atWall = body.position;
                float heading = body.rotation;
                if (heading < 1 || hull.Distance(barrier).distance > .01f)
                    throw new Exception("Car did not steer up to the wall");
                for (int i = 0; i < 100; i++) Step(false, 1);
                if (Vector2.Distance(body.position, atWall) > .0001f ||
                    Mathf.Abs(Mathf.DeltaAngle(heading, body.rotation)) > .001f)
                    throw new Exception("Car pivoted on a blocked turn");

                movement.StopMoving();
                body.position = new Vector2(2.469f, 0);
                body.rotation = 90;
                for (int i = 0; i < 50; i++) Step(false, 0);
                if (body.position.y < .8f || Mathf.Abs(body.position.x - 2.469f) > .0001f)
                    throw new Exception("Parallel motion blocked or deflected");
                Debug.Log("PASS: CarMovement wall contact, retreat, turning and parallel motion");
            }
            finally
            {
                SceneManager.UnloadSceneAsync(scene);
            }
        }
    }
}
