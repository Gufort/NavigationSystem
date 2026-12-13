using UnityEngine;
using UnityEngine.InputSystem;

namespace Navigation
{
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class CarWasd : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float speed = 3f;
        [SerializeField, Min(0f)] private float turnSpeed = 120f;

        private Rigidbody2D body;
        private Vector2 initialPosition;
        private float initialRotation;
        private float drive;
        private float turn;

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            initialPosition = body.position;
            initialRotation = body.rotation;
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
                drive = turn = 0f;
                return;
            }

            drive = keyboard.wKey.ReadValue() - keyboard.sKey.ReadValue();
            turn = keyboard.aKey.ReadValue() - keyboard.dKey.ReadValue();
        }

        private void FixedUpdate()
        {
            body.linearVelocity = (Vector2)transform.right * (drive * speed);
            body.angularVelocity = turn * turnSpeed;
        }

        private void OnDisable()
        {
            StopMoving();
        }

        private void StopMoving()
        {
            drive = turn = 0f;
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }
    }
}
