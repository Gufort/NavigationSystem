using UnityEngine;
using UnityEngine.InputSystem;

namespace Navigation
{
    [RequireComponent(typeof(CarMovement))]
    public sealed class CarWasd : MonoBehaviour
    {
        private CarMovement movement;
        private Vector2 held;
        private Vector2 pressed;

        private void Awake()
        {
            movement = GetComponent<CarMovement>();
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || Time.timeScale == 0f)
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

            if (drive > 0f)
                movement.Forward();
            else if (drive < 0f)
                movement.Back();

            if (turn > 0f)
                movement.Left();
            else if (turn < 0f)
                movement.Right();
        }

        private void OnDisable()
        {
            held = pressed = Vector2.zero;
        }
    }
}
