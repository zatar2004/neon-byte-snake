using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NeonByte
{
    /// <summary>Reads keyboard, gamepad and mouse through the Input System and produces an InputState.</summary>
    public sealed class GameInput
    {
        const float RepeatDelay = 0.38f;
        const float RepeatRate = 0.085f;

        Vector2 lastMouse = new Vector2(-1f, -1f);
        bool stickUp, stickDown, stickLeft, stickRight;
        int heldNav = -1;
        float heldTime, repeatTimer;
        bool suppressRepeat;

        /// <summary>
        /// Call when the screen changes: a key that was already held (e.g. steering into a wall) must not
        /// auto-repeat through the menu that just opened. Repeat resumes after the key is released.
        /// </summary>
        public void SuppressRepeatUntilRelease()
        {
            suppressRepeat = true;
            heldTime = 0f;
            repeatTimer = 0f;
        }

        public InputState Read(float dt, Func<Vector2, Vector2> screenToCanvas)
        {
            var s = new InputState();
            var kb = Keyboard.current;
            var gp = Gamepad.current;
            var ms = Mouse.current;

            bool up = false, down = false, left = false, right = false;
            bool holdUp = false, holdDown = false, holdLeft = false, holdRight = false;

            if (kb != null)
            {
                up |= kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame;
                down |= kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame;
                left |= kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame;
                right |= kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame;
                holdUp |= kb.upArrowKey.isPressed || kb.wKey.isPressed;
                holdDown |= kb.downArrowKey.isPressed || kb.sKey.isPressed;
                holdLeft |= kb.leftArrowKey.isPressed || kb.aKey.isPressed;
                holdRight |= kb.rightArrowKey.isPressed || kb.dKey.isPressed;

                // Alt+Enter is left to the Windows player itself (it already toggles fullscreen);
                // it just must not also count as "confirm".
                bool alt = kb.leftAltKey.isPressed || kb.rightAltKey.isPressed;
                bool enter = kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame;
                s.ToggleFullscreen |= kb.f11Key.wasPressedThisFrame;
                s.Confirm |= (enter && !alt) || kb.spaceKey.wasPressedThisFrame;
                s.Back |= kb.escapeKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame;
                s.Pause |= kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame;
                s.Any |= kb.anyKey.wasPressedThisFrame;
            }

            if (gp != null)
            {
                up |= gp.dpad.up.wasPressedThisFrame;
                down |= gp.dpad.down.wasPressedThisFrame;
                left |= gp.dpad.left.wasPressedThisFrame;
                right |= gp.dpad.right.wasPressedThisFrame;
                holdUp |= gp.dpad.up.isPressed;
                holdDown |= gp.dpad.down.isPressed;
                holdLeft |= gp.dpad.left.isPressed;
                holdRight |= gp.dpad.right.isPressed;

                Vector2 st = gp.leftStick.ReadValue();
                bool su = st.y > 0.6f, sd = st.y < -0.6f, sl = st.x < -0.6f, sr = st.x > 0.6f;
                if (su && !stickUp) up = true;
                if (sd && !stickDown) down = true;
                if (sl && !stickLeft) left = true;
                if (sr && !stickRight) right = true;
                stickUp = su; stickDown = sd; stickLeft = sl; stickRight = sr;
                holdUp |= su; holdDown |= sd; holdLeft |= sl; holdRight |= sr;

                s.Confirm |= gp.buttonSouth.wasPressedThisFrame;
                s.Back |= gp.buttonEast.wasPressedThisFrame;
                s.Pause |= gp.startButton.wasPressedThisFrame;
                s.Any |= gp.buttonSouth.wasPressedThisFrame || gp.startButton.wasPressedThisFrame;
            }

            if (up) s.AddDir(Dir.Up);
            if (right) s.AddDir(Dir.Right);
            if (down) s.AddDir(Dir.Down);
            if (left) s.AddDir(Dir.Left);
            s.Up = up; s.Down = down; s.Left = left; s.Right = right;
            s.Any |= up || down || left || right;

            // Key repeat for menu navigation and sliders.
            int held = holdUp ? 0 : holdDown ? 1 : holdLeft ? 2 : holdRight ? 3 : -1;
            if (held != heldNav)
            {
                heldNav = held;
                heldTime = 0f;
                repeatTimer = 0f;
                suppressRepeat = false;
            }
            else if (held >= 0 && !suppressRepeat)
            {
                heldTime += dt;
                if (heldTime > RepeatDelay)
                {
                    repeatTimer -= dt;
                    if (repeatTimer <= 0f)
                    {
                        repeatTimer = RepeatRate;
                        if (held == 0) s.Up = true;
                        else if (held == 1) s.Down = true;
                        else if (held == 2) s.Left = true;
                        else s.Right = true;
                    }
                }
            }

            if (ms != null)
            {
                Vector2 p = ms.position.ReadValue();
                s.MouseValid = true;
                s.Mouse = screenToCanvas != null ? screenToCanvas(p) : p;
                s.MouseMoved = lastMouse.x >= 0f && (p - lastMouse).sqrMagnitude > 0.25f;
                lastMouse = p;
                s.Click = ms.leftButton.wasPressedThisFrame;
                s.Any |= s.Click;
            }
            return s;
        }
    }
}
