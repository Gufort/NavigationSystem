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
        private Vector2 held;
        private Vector2 pressed;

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

            body.linearVelocity = (Vector2)transform.right * (drive * speed);
            body.angularVelocity = turn * turnSpeed;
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
