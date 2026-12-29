using DiceHero.GameSystem.Tutorial;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace DiceHero.GameSystem.Hotkey
{
    public enum HotkeyAction : byte { Left, Right, Up, Down, Submit, Cancel }

    /// <summary>
    /// 키 입력 읽기 한 곳. 프로젝트가 새 Input System / 기존 Input Manager 어느 쪽이든 컴파일된다.
    /// (둘 다 켜져 있으면 새 Input System 우선.) 키 배치를 바꿀 때는 이 파일만 고친다.
    ///   이동: WASD / 방향키, 선택: Enter(텐키 Enter 포함), 취소·설정: Esc
    /// </summary>
    public static class HotkeyInput
    {
        /// <summary>마우스 커서 화면 좌표 (없으면 zero).</summary>
        public static Vector2 PointerPosition
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var m = Mouse.current;
                return m != null ? m.position.ReadValue() : Vector2.zero;
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.mousePosition;
#else
                return Vector2.zero;
#endif
            }
        }

        /// <summary>이번 프레임에 마우스 버튼을 눌렀는지.</summary>
        public static bool PointerPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                var m = Mouse.current;
                return m != null && (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame);
#elif ENABLE_LEGACY_INPUT_MANAGER
                return Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1);
#else
                return false;
#endif
            }
        }

        /// <summary>이번 프레임에 눌렀는지. 튜토리얼 중에는 항상 false (단축키 차단).</summary>
        public static bool Down(HotkeyAction a) => !TutorialGate.Active && DownRaw(a);

        /// <summary>튜토리얼 중에도 읽는다. 튜토리얼 대사 넘기기처럼 차단 대상이 아닌 곳에서만 쓴다.</summary>
        public static bool DownRaw(HotkeyAction a)
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k == null) return false;
            switch (a)
            {
                case HotkeyAction.Left:   return k.aKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame;
                case HotkeyAction.Right:  return k.dKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame;
                case HotkeyAction.Up:     return k.wKey.wasPressedThisFrame || k.upArrowKey.wasPressedThisFrame;
                case HotkeyAction.Down:   return k.sKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame;
                case HotkeyAction.Submit: return k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame;
                case HotkeyAction.Cancel: return k.escapeKey.wasPressedThisFrame;
            }
            return false;
#elif ENABLE_LEGACY_INPUT_MANAGER
            switch (a)
            {
                case HotkeyAction.Left:   return Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow);
                case HotkeyAction.Right:  return Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow);
                case HotkeyAction.Up:     return Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow);
                case HotkeyAction.Down:   return Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow);
                case HotkeyAction.Submit: return Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space);
                case HotkeyAction.Cancel: return Input.GetKeyDown(KeyCode.Escape);
            }
            return false;
#else
            return false;
#endif
        }

        public static bool Held(HotkeyAction a) => !TutorialGate.Active && HeldRaw(a);

        public static bool HeldRaw(HotkeyAction a)
        {
#if ENABLE_INPUT_SYSTEM
            var k = Keyboard.current;
            if (k == null) return false;
            switch (a)
            {
                case HotkeyAction.Left:   return k.aKey.isPressed || k.leftArrowKey.isPressed;
                case HotkeyAction.Right:  return k.dKey.isPressed || k.rightArrowKey.isPressed;
                case HotkeyAction.Up:     return k.wKey.isPressed || k.upArrowKey.isPressed;
                case HotkeyAction.Down:   return k.sKey.isPressed || k.downArrowKey.isPressed;
                case HotkeyAction.Submit: return k.enterKey.isPressed || k.numpadEnterKey.isPressed || k.spaceKey.isPressed;
                case HotkeyAction.Cancel: return k.escapeKey.isPressed;
            }
            return false;
#elif ENABLE_LEGACY_INPUT_MANAGER
            switch (a)
            {
                case HotkeyAction.Left:   return Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow);
                case HotkeyAction.Right:  return Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow);
                case HotkeyAction.Up:     return Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow);
                case HotkeyAction.Down:   return Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow);
                case HotkeyAction.Submit: return Input.GetKey(KeyCode.Return) || Input.GetKey(KeyCode.KeypadEnter) || Input.GetKey(KeyCode.Space);
                case HotkeyAction.Cancel: return Input.GetKey(KeyCode.Escape);
            }
            return false;
#else
            return false;
#endif
        }
    }
}
