using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DiceHero.GameSystem.Hotkey
{
    /// <summary>
    /// "지금 키보드로 조작하는 패널"을 알려주는 표시. 패널 / 팝업 루트에 붙인다.
    /// - 켜지면 안의 첫 버튼에 포커스, 꺼지면 이전 선택으로 복귀
    /// - 켜져 있는 스코프 중 우선순위가 가장 높은 것(같으면 나중에 켜진 것)만 활성
    /// - Modal이면 방향키로 스코프 밖 UI로 나가지 못한다
    /// - _onCancel에 이벤트를 연결하면 Esc가 설정창보다 먼저 이 팝업의 닫기로 쓰인다
    /// 권장 우선순위: 기본 패널 0 / 행동 카드 10 / 팝업(값 선택·보상·교체) 20 + Modal / 설정창 100 + Modal
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HotkeyFocusScope : MonoBehaviour
    {
        [SerializeField] private int _priority;
        [SerializeField] private bool _modal;
        [Tooltip("켜질 때 자동으로 포커스를 줄지. 마우스 전용 상시 패널은 꺼도 된다.")]
        [SerializeField] private bool _focusOnEnable = true;
        [Tooltip("비워두면 안쪽 첫 번째 조작 가능한 버튼.")]
        [SerializeField] private Selectable _firstSelected;
        [Tooltip("연결하면 Esc = 이 팝업 닫기 (설정창이 열려 있지 않을 때).")]
        [SerializeField] private UnityEvent _onCancel;

        private static readonly List<HotkeyFocusScope> Scopes = new List<HotkeyFocusScope>(8);
        private static readonly List<Selectable> Buffer = new List<Selectable>(32);
        private static int _orderCounter;

        private int _order;
        private bool _needFocus;
        private bool _pushedCancel;
        private GameObject _previous;
        private GameObject _last;

        public bool Modal => _modal;
        public int Priority => _priority;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Scopes.Clear();
            _orderCounter = 0;
        }

        /// <summary>지금 키보드가 조작 중인 스코프. 없으면 null.</summary>
        public static HotkeyFocusScope Active
        {
            get
            {
                HotkeyFocusScope best = null;
                for (int i = 0; i < Scopes.Count; i++)
                {
                    var s = Scopes[i];
                    if (best == null || s._priority > best._priority ||
                        (s._priority == best._priority && s._order > best._order))
                        best = s;
                }
                return best;
            }
        }

        public bool Contains(GameObject go) => go != null && go.transform.IsChildOf(transform);

        /// <summary>활성 스코프에 포커스. 스코프가 없으면 씬의 첫 조작 가능한 Selectable.</summary>
        public static void FocusActive()
        {
            var s = Active;
            if (s != null) { s.FocusDefault(); return; }

            var all = Selectable.allSelectablesArray;
            for (int i = 0; i < all.Length; i++)
            {
                if (Usable(all[i])) { Select(all[i].gameObject); return; }
            }
        }

        private void OnEnable()
        {
            _order = ++_orderCounter;
            Scopes.Add(this);

            var es = EventSystem.current;
            _previous = es != null ? es.currentSelectedGameObject : null;
            _last = null;
            _needFocus = _focusOnEnable;

            if (_onCancel != null && _onCancel.GetPersistentEventCount() > 0)
            {
                HotkeyManager.PushCancel(HandleCancel);
                _pushedCancel = true;
            }
        }

        private void OnDisable()
        {
            bool wasActive = Active == this;
            Scopes.Remove(this);

            if (_pushedCancel)
            {
                HotkeyManager.PopCancel(HandleCancel);
                _pushedCancel = false;
            }

            var es = EventSystem.current;
            if (es == null || !wasActive) return;

            // 내 안에 있던 선택(또는 이미 사라진 선택)만 되돌린다. 다른 곳을 고른 상태면 건드리지 않는다.
            var sel = es.currentSelectedGameObject;
            if (sel != null && !Contains(sel) && sel.activeInHierarchy) return;

            if (_previous != null && _previous.activeInHierarchy && !Contains(_previous))
            {
                var prev = _previous.GetComponent<Selectable>();
                if (prev == null || prev.IsInteractable()) { es.SetSelectedGameObject(_previous); return; }
            }

            var next = Active;
            if (next != null) next._needFocus = true;
        }

        private void Update()
        {
            if (Active != this) return;

            var es = EventSystem.current;
            if (es == null) return;

            if (_needFocus) { _needFocus = false; FocusDefault(); return; }

            var sel = es.currentSelectedGameObject;
            if (sel == null) return;   // 비어 있는 건 허용 (마우스로 빈 곳 클릭). 키를 누르면 HotkeyManager가 다시 잡는다.

            if (Contains(sel))
            {
                _last = sel;
                if (!sel.activeInHierarchy || !IsInteractable(sel)) FocusDefault();
            }
            else if (!sel.activeInHierarchy || !IsInteractable(sel))
            {
                FocusDefault();   // 선택된 버튼이 사라졌다 (품절 등)
            }
        }

        private void HandleCancel() => _onCancel?.Invoke();

        /// <summary>마지막 선택 → 지정한 첫 선택 → 안쪽 첫 조작 가능 버튼 순서.</summary>
        public void FocusDefault()
        {
            if (_last != null && _last.activeInHierarchy && IsInteractable(_last)) { Select(_last); return; }
            if (Usable(_firstSelected) && Contains(_firstSelected.gameObject)) { Select(_firstSelected.gameObject); return; }

            GetComponentsInChildren(false, Buffer);
            for (int i = 0; i < Buffer.Count; i++)
            {
                if (Usable(Buffer[i])) { Select(Buffer[i].gameObject); Buffer.Clear(); return; }
            }
            Buffer.Clear();
        }

        private static bool Usable(Selectable s) => s != null && s.isActiveAndEnabled && s.IsInteractable();

        private static bool IsInteractable(GameObject go)
        {
            var s = go.GetComponent<Selectable>();
            return s == null || s.IsInteractable();
        }

        private static void Select(GameObject go)
        {
            var es = EventSystem.current;
            if (es != null) es.SetSelectedGameObject(go);
        }
    }
}
