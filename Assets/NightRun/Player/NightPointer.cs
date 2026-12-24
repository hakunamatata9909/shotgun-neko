using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace ShotgunNeko.Night
{
    internal static class NightPointer
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void NekoPointerCombat(int enabled);
        [DllImport("__Internal")] static extern int NekoPointerLocked();
        [DllImport("__Internal")] static extern int NekoPointerAiming();
        [DllImport("__Internal")] static extern int NekoPointerTakeFire();
        [DllImport("__Internal")] static extern void NekoPointerReadDelta(out float x, out float y);
        [DllImport("__Internal")] static extern void NekoPointerRelease();
        [DllImport("__Internal")] static extern void NekoPointerDispose();
        [DllImport("__Internal")] static extern void NekoFirstFrame(int moved);

        public static void MarkMenu() => NekoFirstFrame(0);
        public static void MarkMove() => NekoFirstFrame(1);

        public static bool Locked => NekoPointerLocked() != 0;
        public static bool AcceptsFire => NekoPointerAiming() != 0;
        public static void SetCombat(bool combat) => NekoPointerCombat(combat ? 1 : 0);
        public static void Release() => NekoPointerRelease();
        public static bool ReadFirePressed() => NekoPointerTakeFire() != 0;
        public static Vector2 ReadLookDelta()
        {
            NekoPointerReadDelta(out float x, out float y);
            return new Vector2(x, y);
        }
        public static void Dispose() => NekoPointerDispose();
#else
        public static void MarkMenu() { }
        public static void MarkMove() { }
        static bool aiming;
        static int armedFrame = -1;
        public static bool Locked => Cursor.lockState == CursorLockMode.Locked;
        public static bool AcceptsFire => aiming && Locked && armedFrame != Time.frameCount;
        public static void SetCombat(bool combat)
        {
            if (combat && (!aiming || !Locked)) armedFrame = Time.frameCount;
            aiming = combat;
            Cursor.lockState = combat ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !combat;
        }
        public static void Release() => SetCombat(false);
        static bool IsInsideGame(Mouse mouse)
        {
            Vector2 p = mouse.position.ReadValue();
            return p.x >= 0 && p.x < Screen.width && p.y >= 0 && p.y < Screen.height;
        }
        public static Vector2 ReadLookDelta()
        {
            var mouse = Mouse.current;
            return aiming && mouse != null && (Locked || IsInsideGame(mouse)) ? mouse.delta.ReadValue() : Vector2.zero;
        }
        public static bool ReadFirePressed()
        {
            var mouse = Mouse.current;
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame || (!Locked && !IsInsideGame(mouse))) return false;
            if (aiming && Locked) return AcceptsFire;
            // Unity can release the cursor when the editor Game view loses focus.
            SetCombat(true);
            return false;
        }
        public static void Dispose() => Release();
#endif
    }
}
