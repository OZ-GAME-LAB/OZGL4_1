using System;
using System.Collections.Generic;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Settings;
using DiceHero.UI.Events;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DiceHero.GameSystem.Hotkey
{
    /// <summary>
    /// 단축키 전체 담당. 씬에 넣을 필요 없이 게임 시작 때 자동으로 만들어져 씬이 바뀌어도 유지된다.
    ///   WASD / 방향키 : UI 선택 이동 (슬라이더는 좌우로 값 조절, 꾹 누르면 반복)
    ///   Enter         : 선택한 버튼 누르기
    ///   Esc           : 설정창이 열려 있으면 닫기 → 아니면 맨 위 팝업의 취소 → 아니면 설정창 열기
    /// 설정창은 SettingsOpenRequestedEvent를 구독해 열고, 닫을 때 GameSettings.RequestClose()를 불러야 상태가 맞는다.
    /// 반복 입력은 Time.timeScale(게임 배속)과 무관하게 unscaledTime 기준.
    /// </summary>
    public sealed class HotkeyManager : MonoBehaviour
    {
        private const float RepeatDelay = 0.4f;
        private const float RepeatInterval = 0.12f;

        private static HotkeyManager _instance;
        private static bool _settingsOpen;

        /// <summary>true면 단축키 처리를 모두 멈춘다 (테스트 도구 입력칸에 글자를 칠 때 등).</summary>
        public static bool Suspended;
        private static readonly List<Action> CancelStack = new List<Action>(4);

        private const float PointerMoveThreshold = 4f;   // 이 거리(px²)보다 움직이면 마우스 조작으로 본다

        private MoveDirection _repeatDir = MoveDirection.None;
        private float _repeatAt;

        private bool _keyboardMode;      // 마지막 조작이 키보드면 true → 선택 대상을 들어 올린다
        private bool _liftApplied;
        private GameObject _liftSel;
        private Vector2 _lastPointer;
        private bool _pointerInit;

        /// <summary>설정창이 열려 있는지 (열기 / 닫기 이벤트로 추적).</summary>
        public static bool SettingsOpen => _settingsOpen;

        // ───────────────────────── 취소 스택 ─────────────────────────

        /// <summary>팝업이 열릴 때 등록 (Esc가 이 팝업의 닫기가 된다). 닫힐 때 PopCancel 필수.</summary>
        public static void PushCancel(Action onCancel)
        {
            if (onCancel == null) return;
            CancelStack.Remove(onCancel);
            CancelStack.Add(onCancel);
        }

        public static void PopCancel(Action onCancel)
        {
            if (onCancel != null) CancelStack.Remove(onCancel);
        }

        // ───────────────────────── 생성 / 수명 ─────────────────────────

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
            _settingsOpen = false;
            Suspended = false;
            CancelStack.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (_instance != null) return;
            var go = new GameObject("[HotkeyManager]");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<HotkeyManager>();
        }

        private void OnEnable()
        {
            UIEventBus.Subscribe<SettingsOpenRequestedEvent>(OnSettingsOpen);
            SystemEventBus.Subscribe<SettingsCloseRequestedEvent>(OnSettingsClose);
        }

        private void OnDisable()
        {
            UIEventBus.Unsubscribe<SettingsOpenRequestedEvent>(OnSettingsOpen);
            SystemEventBus.Unsubscribe<SettingsCloseRequestedEvent>(OnSettingsClose);
        }

        private static void OnSettingsOpen(in SettingsOpenRequestedEvent e) => _settingsOpen = true;
        private static void OnSettingsClose(in SettingsCloseRequestedEvent e) => _settingsOpen = false;

        // ───────────────────────── 매 프레임 ─────────────────────────

        private void Update()
        {
            var es = EventSystem.current;
            if (es == null) return;

            // 기본 입력 모듈과 이중 처리되지 않도록 이동 / 제출은 여기서만 보낸다
            es.sendNavigationEvents = false;
            if (Suspended) return;

            if (HotkeyInput.Down(HotkeyAction.Cancel)) HandleCancel();

            UpdateInputMode();
            HotkeyLiftFx.Tick();

            var sel = es.currentSelectedGameObject;
            // 입력 필드에 글자를 치는 중이면 WASD / Enter를 건드리지 않는다
            if (sel != null && sel.activeInHierarchy && ExecuteEvents.CanHandleEvent<IUpdateSelectedHandler>(sel))
            {
                SyncLift(es);
                return;
            }

            HandleMove(es);
            HandleSubmit(es);
            SyncLift(es);
        }

        // 마우스를 움직이거나 누르면 마우스 모드, 이동 / 선택 키를 누르면 키보드 모드 (키보드가 우선)
        private void UpdateInputMode()
        {
            Vector2 p = HotkeyInput.PointerPosition;
            if (!_pointerInit) { _lastPointer = p; _pointerInit = true; }
            if ((p - _lastPointer).sqrMagnitude > PointerMoveThreshold || HotkeyInput.PointerPressed) _keyboardMode = false;
            _lastPointer = p;

            if (HotkeyInput.Down(HotkeyAction.Left) || HotkeyInput.Down(HotkeyAction.Right) ||
                HotkeyInput.Down(HotkeyAction.Up) || HotkeyInput.Down(HotkeyAction.Down) ||
                HotkeyInput.Down(HotkeyAction.Submit))
                _keyboardMode = true;
        }

        // 키보드 모드에서 선택이 바뀌었거나 모드가 바뀌었을 때만 들어 올림 효과를 갱신한다
        private void SyncLift(EventSystem es)
        {
            var sel = es.currentSelectedGameObject;
            if (sel != null && !sel.activeInHierarchy) sel = null;
            if (sel == _liftSel && _liftApplied == _keyboardMode) return;

            _liftSel = sel;
            _liftApplied = _keyboardMode;
            HotkeyLiftFx.Apply(_keyboardMode ? sel : null);
        }

        private static void HandleCancel()
        {
            if (_settingsOpen) { GameSettings.RequestClose(); return; }

            if (CancelStack.Count > 0)
            {
                CancelStack[CancelStack.Count - 1].Invoke();   // 닫힐 때 팝업이 스스로 PopCancel
                return;
            }

            UIEventBus.Publish(new SettingsOpenRequestedEvent());
        }

        private void HandleMove(EventSystem es)
        {
            MoveDirection dir = MoveDirection.None;
            if (HotkeyInput.Down(HotkeyAction.Left)) dir = MoveDirection.Left;
            if (HotkeyInput.Down(HotkeyAction.Right)) dir = MoveDirection.Right;
            if (HotkeyInput.Down(HotkeyAction.Up)) dir = MoveDirection.Up;
            if (HotkeyInput.Down(HotkeyAction.Down)) dir = MoveDirection.Down;

            if (dir != MoveDirection.None)
            {
                _repeatDir = dir;
                _repeatAt = Time.unscaledTime + RepeatDelay;
                Move(es, dir);
                return;
            }

            if (_repeatDir == MoveDirection.None) return;

            if (!HotkeyInput.Held(ToAction(_repeatDir))) { _repeatDir = MoveDirection.None; return; }
            if (Time.unscaledTime < _repeatAt) return;

            _repeatAt = Time.unscaledTime + RepeatInterval;
            Move(es, _repeatDir);
        }

        private static void Move(EventSystem es, MoveDirection dir)
        {
            var sel = es.currentSelectedGameObject;
            if (sel == null || !sel.activeInHierarchy)
            {
                HotkeyFocusScope.FocusActive();   // 선택이 없으면 첫 입력은 포커스만 잡는다
                return;
            }

            var data = new AxisEventData(es)
            {
                moveDir = dir,
                moveVector = ToVector(dir),
                selectedObject = sel
            };
            ExecuteEvents.Execute(sel, data, ExecuteEvents.moveHandler);

            // 모달 팝업이면 밖으로 나간 선택은 되돌린다
            var scope = HotkeyFocusScope.Active;
            if (scope != null && scope.Modal)
            {
                var now = es.currentSelectedGameObject;
                if (now != null && !scope.Contains(now)) es.SetSelectedGameObject(sel);
            }
        }

        private static void HandleSubmit(EventSystem es)
        {
            if (!HotkeyInput.Down(HotkeyAction.Submit)) return;

            var sel = es.currentSelectedGameObject;
            if (sel == null || !sel.activeInHierarchy)
            {
                HotkeyFocusScope.FocusActive();
                return;
            }
            ExecuteEvents.Execute(sel, new BaseEventData(es), ExecuteEvents.submitHandler);
        }

        private static HotkeyAction ToAction(MoveDirection d)
        {
            switch (d)
            {
                case MoveDirection.Left: return HotkeyAction.Left;
                case MoveDirection.Right: return HotkeyAction.Right;
                case MoveDirection.Up: return HotkeyAction.Up;
                default: return HotkeyAction.Down;
            }
        }

        private static Vector2 ToVector(MoveDirection d)
        {
            switch (d)
            {
                case MoveDirection.Left: return Vector2.left;
                case MoveDirection.Right: return Vector2.right;
                case MoveDirection.Up: return Vector2.up;
                default: return Vector2.down;
            }
        }
    }
}
