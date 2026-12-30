using System.Collections.Generic;
using Core;
using Cysharp.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.UI;

namespace DiceHero.GameSystem.Hotkey
{
    /// <summary>
    /// "지금 키보드로 조작하는 패널"을 알려주는 표시. 패널 / 팝업 루트에 붙인다.
    /// - "화면에 보이는 상태"가 되면 안의 첫 버튼에 포커스, 안 보이게 되면 이전 선택으로 복귀
    ///   · Content를 연결하면 그 오브젝트가 켜져 있을 때만 보이는 것으로 본다 (권장)
    ///   · 비워 두면 안쪽에 켜져 있는 Selectable(버튼 등)이 하나라도 있을 때만 보이는 것으로 본다
    ///     → 항상 켜져 있는 부모에 붙이고 안쪽 Root만 껐다 켜는 구조도 동작한다
    /// - 보이는 스코프 중 우선순위가 가장 높은 것(같으면 나중에 보인 것)만 키보드 조작 대상
    /// - Modal이면 방향키로 스코프 밖 UI로 나가지 못한다
    /// - HotkeyNoAutoFocus가 붙은 버튼은 자동으로 고르지 않는다 (방향키로 가는 것은 가능)
    /// - _onCancel에 이벤트를 연결하면 Esc가 설정창보다 먼저 이 팝업의 닫기로 쓰인다
    /// 권장 우선순위: 기본 전투 화면 0 (Modal 끔) / 행동 카드 10 / 팝업(값 선택·보상·상점·확인) 20 + Modal / 게임 오버 30 + Modal / 설정창 100 + Modal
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
        [Tooltip("이 오브젝트가 켜져 있을 때만 스코프가 활성. 비우면 안쪽에 켜진 버튼이 있을 때 활성.")]
        [SerializeField] private GameObject _content;
        [Tooltip("연결하면 Esc = 이 팝업 닫기 (설정창이 열려 있지 않을 때).")]
        [SerializeField] private UnityEvent _onCancel;

        private static readonly List<HotkeyFocusScope> Scopes = new List<HotkeyFocusScope>(8);
        private static readonly List<Selectable> Buffer = new List<Selectable>(32);
        private static Selectable[] _all = new Selectable[64];
        private static int _allCount;
        private static int _allFrame = -1;
        private static int _orderCounter;

        private int _order;
        private bool _wasShown;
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
            _allFrame = -1;
        }

        // ───────────────────────── 보임 판정 ─────────────────────────

        // 프레임당 한 번만 씬의 켜진 Selectable을 모은다 (할당 없음)
        private static void RefreshSelectables()
        {
            int frame = Time.frameCount;
            if (_allFrame == frame) return;
            _allFrame = frame;

            int count = Selectable.allSelectableCount;
            if (_all.Length < count) _all = new Selectable[count * 2];
            _allCount = Selectable.AllSelectablesNoAlloc(_all);
        }

        private bool IsShown
        {
            get
            {
                if (!isActiveAndEnabled) return false;
                if (_content != null) return _content.activeInHierarchy;

                RefreshSelectables();
                for (int i = 0; i < _allCount; i++)
                {
                    var s = _all[i];
                    if (s != null && s.transform.IsChildOf(transform)) return true;
                }
                return false;
            }
        }

        /// <summary>지금 키보드가 조작 중인 스코프 (보이는 것 중 우선순위 최상). 없으면 null.</summary>
        public static HotkeyFocusScope Active
        {
            get
            {
                HotkeyFocusScope best = null;
                for (int i = 0; i < Scopes.Count; i++)
                {
                    var s = Scopes[i];
                    if (!s.IsShown) continue;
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
            if (s != null)
            {
                if (!s.FocusDefault())
                    Utils.LogWarning(ZString.Format("[Hotkey] 스코프 '{0}'(우선순위 {1}) 안에 조작 가능한 버튼이 없습니다.", s.name, s._priority));
                return;
            }

            RefreshSelectables();
            bool skipped = false;
            for (int i = 0; i < _allCount; i++)
            {
                if (Usable(_all[i])) { Select(_all[i].gameObject); return; }
                if (_all[i] != null && AutoFocusOff(_all[i])) skipped = true;
            }
            if (skipped) return;   // 자동 선택 제외 버튼만 남은 상태 (적 턴 등)는 정상이다
            Utils.LogWarning("[Hotkey] 포커스할 버튼이 씬에 없습니다 (Interactable / 활성 상태 확인).");
        }

        // ───────────────────────── 수명 ─────────────────────────

        private void OnEnable()
        {
            Scopes.Add(this);
            _wasShown = false;   // 다음 Update에서 "보임"으로 전환되며 포커스가 잡힌다
        }

        private void OnDisable()
        {
            Scopes.Remove(this);
            if (_wasShown) OnHidden();
            _wasShown = false;
        }

        private void OnShown()
        {
            _order = ++_orderCounter;

            var es = EventSystem.current;
            _previous = es != null ? es.currentSelectedGameObject : null;
            _last = null;
            _needFocus = _focusOnEnable;

            if (_onCancel != null && _onCancel.GetPersistentEventCount() > 0 && !_pushedCancel)
            {
                HotkeyManager.PushCancel(HandleCancel);
                _pushedCancel = true;
            }
        }

        private void OnHidden()
        {
            if (_pushedCancel)
            {
                HotkeyManager.PopCancel(HandleCancel);
                _pushedCancel = false;
            }

            var es = EventSystem.current;
            if (es == null) return;

            // 내 안에 있던 선택(또는 이미 사라진 선택)만 되돌린다. 다른 곳을 고른 상태면 건드리지 않는다.
            var sel = es.currentSelectedGameObject;
            if (sel != null && !Contains(sel) && sel.activeInHierarchy) return;

            if (_previous != null && _previous.activeInHierarchy && !Contains(_previous))
            {
                var prev = _previous.GetComponent<Selectable>();
                if (prev == null || prev.IsInteractable()) { es.SetSelectedGameObject(_previous); return; }
            }

            var next = Active;
            if (next != null && next != this) next._needFocus = true;
        }

        private void Update()
        {
            bool shown = IsShown;
            if (shown != _wasShown)
            {
                _wasShown = shown;
                if (shown) OnShown(); else OnHidden();
            }
            if (!shown || Active != this) return;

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
                FocusDefault();   // 선택된 버튼이 사라졌다 (품절 / 비활성 등)
            }
        }

        private void HandleCancel() => _onCancel?.Invoke();

        /// <summary>마지막 선택 → 지정한 첫 선택 → 안쪽 첫 조작 가능 버튼 순서. 대상이 없으면 false.</summary>
        public bool FocusDefault()
        {
            if (_last != null && _last.activeInHierarchy && IsInteractable(_last)) { Select(_last); return true; }
            if (Usable(_firstSelected) && Contains(_firstSelected.gameObject)) { Select(_firstSelected.gameObject); return true; }

            GetComponentsInChildren(false, Buffer);
            bool found = false;
            for (int i = 0; i < Buffer.Count; i++)
            {
                if (Usable(Buffer[i])) { Select(Buffer[i].gameObject); found = true; break; }
            }
            Buffer.Clear();
            return found;
        }

        /// <summary>
        /// from에서 dir 방향으로 가장 가까운 스코프 안의 버튼 (없으면 null). 계산은 Unity 자동 이동(Selectable.FindSelectable)과 같고, 후보만 안쪽으로 좁힌다.
        /// 팝업 뒤의 버튼이 더 가까워 이동이 막힐 때 쓴다.
        /// </summary>
        public GameObject FindInside(GameObject from, Vector2 dir)
        {
            if (from == null || !(from.transform is RectTransform origin)) return null;

            Vector2 edge = dir / Mathf.Max(Mathf.Abs(dir.x), Mathf.Abs(dir.y));
            Rect r = origin.rect;
            Vector3 pos = origin.TransformPoint(r.center + Vector2.Scale(r.size, edge * 0.5f));
            Vector3 worldDir = origin.rotation * (Vector3)dir;

            GetComponentsInChildren(false, Buffer);
            GameObject best = null;
            float bestScore = 0f;
            for (int i = 0; i < Buffer.Count; i++)
            {
                Selectable s = Buffer[i];
                if (s.gameObject == from || !s.isActiveAndEnabled || !s.IsInteractable()) continue;
                if (s.navigation.mode == Navigation.Mode.None) continue;

                Vector3 center = s.transform is RectTransform rt ? rt.TransformPoint(rt.rect.center) : s.transform.position;
                Vector3 to = center - pos;
                float dot = Vector3.Dot(worldDir, to);
                if (dot <= 0f) continue;

                float score = dot / to.sqrMagnitude;   // 가깝고 방향이 맞을수록 크다
                if (score > bestScore) { bestScore = score; best = s.gameObject; }
            }
            Buffer.Clear();
            return best;
        }

        private static bool Usable(Selectable s) => s != null && s.isActiveAndEnabled && s.IsInteractable() && !AutoFocusOff(s);

        private static bool AutoFocusOff(Selectable s) => s.TryGetComponent(out HotkeyNoAutoFocus _);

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
