#nullable enable

using UnityEngine;
using UnityEngine.InputSystem;

namespace com.heynow.project {
    /// <summary>
    /// Thin null-safe wrapper over Unity's Input System direct device APIs
    /// (Keyboard, Mouse, Touchscreen, Pointer) so gameplay and UI scripts
    /// behave consistently across desktop, WebGL (desktop &amp; mobile browsers),
    /// and mobile without referencing the legacy Input Manager.
    /// </summary>
    public static class ProjectInput {
        public static bool WasKeyPressedThisFrame(Key key) {
            Keyboard? keyboard = Keyboard.current;
            return keyboard != null && keyboard[key].wasPressedThisFrame;
        }

        public static bool WasAnyKeyPressedThisFrame() {
            Keyboard? keyboard = Keyboard.current;
            return keyboard != null && keyboard.anyKey.wasPressedThisFrame;
        }

        public static bool WasPrimaryPointerPressedThisFrame() {
            Mouse? mouse = Mouse.current;
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) {
                return true;
            }
            Touchscreen? touch = Touchscreen.current;
            if (touch != null && touch.primaryTouch.press.wasPressedThisFrame) {
                return true;
            }
            Pointer? pointer = Pointer.current;
            return pointer != null && pointer.press.wasPressedThisFrame;
        }

        public static bool WasRightMousePressedThisFrame() {
            Mouse? mouse = Mouse.current;
            return mouse != null && mouse.rightButton.wasPressedThisFrame;
        }

        public static bool WasMiddleMousePressedThisFrame() {
            Mouse? mouse = Mouse.current;
            return mouse != null && mouse.middleButton.wasPressedThisFrame;
        }

        /// <summary>
        /// True if any touchscreen contact is currently active, began this frame,
        /// or ended this frame.
        /// </summary>
        public static bool HasActiveTouch() {
            Touchscreen? touch = Touchscreen.current;
            if (touch == null) {
                return false;
            }
            var touches = touch.touches;
            for (int i = 0; i < touches.Count; i++) {
                var press = touches[i].press;
                if (press.isPressed || press.wasPressedThisFrame || press.wasReleasedThisFrame) {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Returns the current screen-space pointer position (physical pixels,
        /// bottom-left origin) from an active touch if present, else Pointer.current
        /// or Mouse.current.
        /// </summary>
        public static bool TryGetPointerPosition(out Vector2 position) {
            Touchscreen? touch = Touchscreen.current;
            if (touch != null && HasActiveTouch()) {
                position = touch.primaryTouch.position.ReadValue();
                return true;
            }
            Pointer? pointer = Pointer.current;
            if (pointer != null) {
                position = pointer.position.ReadValue();
                return true;
            }
            Mouse? mouse = Mouse.current;
            if (mouse != null) {
                position = mouse.position.ReadValue();
                return true;
            }
            position = Vector2.zero;
            return false;
        }

        /// <summary>
        /// True on any pointer press/release, active touch, or key press — useful
        /// for unlocking WebGL browser audio on the first user gesture.
        /// </summary>
        public static bool HasAnyUserGesture() {
            Mouse? mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.isPressed
                || mouse.rightButton.isPressed
                || mouse.leftButton.wasPressedThisFrame
                || mouse.leftButton.wasReleasedThisFrame
                || mouse.rightButton.wasPressedThisFrame)) {
                return true;
            }
            if (HasActiveTouch()) {
                return true;
            }
            Pointer? pointer = Pointer.current;
            if (pointer != null && (pointer.press.isPressed
                || pointer.press.wasPressedThisFrame
                || pointer.press.wasReleasedThisFrame)) {
                return true;
            }
            return WasAnyKeyPressedThisFrame();
        }
    }
}
