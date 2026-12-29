using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using DiceHero.GameSystem.Hotkey;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DiceHero.UI.Tutorial
{
    public enum TutorialTarget : byte { TargetNumber, DiceSlots, Roll, Stop, Totals, Attack, Heal, Counter, Reward }

    /// <summary>
    /// 튜토리얼 오버레이 (순수 화면 담당). 강조할 영역만 밝게 두고 주변을 어둡게 가리며, "신" 대사 상자 / "n / 5" / 건너뛰기를 보여 준다.
    ///
    /// 씬 구성 (전체 화면 Canvas 맨 위):
    ///   _root(전체 늘림) ─ _dimTop/_dimBottom/_dimLeft/_dimRight (어두운 Image 4장) + _dimFull (전체 Image 1장)
    ///                    ─ _holeBlocker (투명 Image, 밝은 영역 위 클릭 흡수용) ─ _frame (강조 테두리)
    ///                    ─ _dialogue(_speaker, _body, _clickHint) ─ _stageLabel ─ _skipButton
    /// 이미지가 없으면 Awake에서 검정 반투명 Image를 붙인다. 강조 대상(RectTransform)은 전투 화면의 해당 오브젝트를 연결한다.
    /// </summary>
    public sealed class TutorialView : MonoBehaviour
    {
        [SerializeField] private RectTransform _root;

        [Header("딤")]
        [SerializeField] private RectTransform _dimTop;
        [SerializeField] private RectTransform _dimBottom;
        [SerializeField] private RectTransform _dimLeft;
        [SerializeField] private RectTransform _dimRight;
        [SerializeField] private RectTransform _dimFull;
        [SerializeField] private RectTransform _holeBlocker;
        [SerializeField] private RectTransform _frame;
        [SerializeField] private Color _dimColor = new Color(0f, 0f, 0f, 0.75f);
        [SerializeField, Min(0f)] private float _padding = 4f;

        [Header("대사")]
        [SerializeField] private GameObject _dialogue;
        [SerializeField] private TMP_Text _speaker;
        [SerializeField] private TMP_Text _body;
        [SerializeField] private GameObject _clickHint;
        [SerializeField] private string _speakerName = "신";

        [Header("상단")]
        [SerializeField] private TMP_Text _stageLabel;
        [SerializeField] private string _stageFormat = "{0} / {1}";
        [SerializeField] private Button _skipButton;

        [Header("강조 대상 (전투 화면의 오브젝트)")]
        [SerializeField] private RectTransform _targetNumber;
        [SerializeField] private RectTransform _diceSlots;
        [SerializeField] private RectTransform _rollButton;
        [SerializeField] private RectTransform _stopButton;
        [SerializeField] private RectTransform _totals;
        [SerializeField] private RectTransform _attackCard;
        [SerializeField] private RectTransform _healCard;
        [SerializeField] private RectTransform _counterCard;
        [SerializeField] private RectTransform _rewardArea;

        public event Action SkipPressed;

        private readonly Vector3[] _corners = new Vector3[4];
        private bool _clickEnabled;
        private bool _clicked;
        private TutorialTarget[] _targets;   // 지금 강조 중인 대상 (매 프레임 위치를 다시 읽는다)
        private bool _holeShown;

        private void Awake()
        {
            PrepareDim(_dimTop, true);
            PrepareDim(_dimBottom, true);
            PrepareDim(_dimLeft, true);
            PrepareDim(_dimRight, true);
            PrepareDim(_dimFull, true);
            PrepareDim(_holeBlocker, false);
            if (_dialogue != null) AddRelay(_dialogue);
            if (_skipButton != null) _skipButton.onClick.AddListener(() => SkipPressed?.Invoke());
            _root.gameObject.SetActive(false);
        }

        // 주사위 칸 / 행동 카드는 등장 연출·레이아웃 갱신 중에 위치가 바뀌므로 매 프레임 구멍을 다시 맞춘다.
        private void LateUpdate()
        {
            if (!_root.gameObject.activeInHierarchy) return;

            // 선택된 버튼이 Enter / Space로 눌리지 않게 선택을 계속 비운다
            EventSystem es = EventSystem.current;
            if (es != null && es.currentSelectedGameObject != null) es.SetSelectedGameObject(null);

            if (_targets != null) RefreshHole();
        }

        private void Update()
        {
            if (!_clickEnabled || !_root.gameObject.activeInHierarchy) return;
            if (HotkeyInput.DownRaw(HotkeyAction.Submit)) _clicked = true;   // Enter / Space
        }

        // ───────────────────────── 공개 ─────────────────────────

        public void Open() => _root.gameObject.SetActive(true);

        public void Close()
        {
            _targets = null;
            _clickEnabled = false;
            _root.gameObject.SetActive(false);
        }

        public void SetStage(int stage, int total)
        {
            if (_stageLabel != null) _stageLabel.SetText(_stageFormat, stage, total);
        }

        public void SetSkipVisible(bool visible)
        {
            if (_skipButton != null) _skipButton.gameObject.SetActive(visible);
        }

        /// <summary>
        /// 대사 + 강조 한 번. line이 비면 대사 상자를 숨긴다. targets가 없으면 화면 전체를 어둡게 한다.
        /// advanceByClick이면 클릭 / Enter / Space로 넘어가고 (밝은 영역도 클릭이 막힌다), 아니면 밝은 영역만 눌린다.
        /// </summary>
        public void Present(string line, bool advanceByClick, params TutorialTarget[] targets)
        {
            _clicked = false;
            _clickEnabled = advanceByClick;

            bool hasLine = !string.IsNullOrEmpty(line);
            if (_dialogue != null) _dialogue.SetActive(hasLine);
            if (hasLine)
            {
                if (_speaker != null) _speaker.SetText(_speakerName);
                if (_body != null) _body.SetText(line);
            }
            if (_clickHint != null) _clickHint.SetActive(hasLine && advanceByClick);

            _targets = targets != null && targets.Length > 0 ? targets : null;
            _holeShown = false;
            ShowDim(false, _dimColor);   // 대상 위치가 잡히기 전에는 전체를 가려 둔다
            if (_holeBlocker != null) _holeBlocker.gameObject.SetActive(false);
            if (_targets != null) RefreshHole();
        }

        private void RefreshHole()
        {
            if (!TryGetUnion(_targets, out Rect union) || union.width < 1f || union.height < 1f)
            {
                if (_holeShown)
                {
                    _holeShown = false;
                    ShowDim(false, _dimColor);
                    if (_holeBlocker != null) _holeBlocker.gameObject.SetActive(false);
                }
                return;
            }

            LayoutDim(union);
            if (!_holeShown)
            {
                _holeShown = true;
                ShowDim(true, _dimColor);
            }
            if (_holeBlocker != null) _holeBlocker.gameObject.SetActive(_clickEnabled);
        }

        /// <summary>대사 없이 입력만 막는 상태 (굴림 연출 / 판정 연출을 기다리는 동안).</summary>
        public void Wait()
        {
            _targets = null;
            _holeShown = false;
            _clicked = false;
            _clickEnabled = false;
            if (_dialogue != null) _dialogue.SetActive(false);
            if (_clickHint != null) _clickHint.SetActive(false);
            if (_holeBlocker != null) _holeBlocker.gameObject.SetActive(false);
            if (_frame != null) _frame.gameObject.SetActive(false);
            ShowDim(false, new Color(0f, 0f, 0f, 0f));
        }

        public async UniTask WaitClickAsync(CancellationToken ct)
        {
            _clicked = false;
            while (!_clicked) await UniTask.Yield(PlayerLoopTiming.Update, ct);
            _clicked = false;
        }

        // ───────────────────────── 내부 ─────────────────────────

        private void PrepareDim(RectTransform rt, bool visible)
        {
            if (rt == null) return;
            if (!rt.TryGetComponent(out Graphic g))
                g = rt.gameObject.AddComponent<Image>();
            g.raycastTarget = true;
            g.color = visible ? _dimColor : new Color(0f, 0f, 0f, 0f);
            AddRelay(rt.gameObject);
        }

        private void AddRelay(GameObject go)
        {
            if (!go.TryGetComponent(out ClickRelay relay)) relay = go.AddComponent<ClickRelay>();
            relay.Owner = this;
        }

        private void OnRelayClick()
        {
            if (_clickEnabled) _clicked = true;
        }

        private void ShowDim(bool hole, Color color)
        {
            SetActive(_dimTop, hole);
            SetActive(_dimBottom, hole);
            SetActive(_dimLeft, hole);
            SetActive(_dimRight, hole);
            SetActive(_dimFull, !hole);
            if (_frame != null) _frame.gameObject.SetActive(hole);

            if (_dimFull != null && _dimFull.TryGetComponent(out Graphic g)) g.color = color;
            if (hole)
            {
                SetColor(_dimTop, color);
                SetColor(_dimBottom, color);
                SetColor(_dimLeft, color);
                SetColor(_dimRight, color);
            }
        }

        private static void SetActive(RectTransform rt, bool active)
        {
            if (rt != null) rt.gameObject.SetActive(active);
        }

        private static void SetColor(RectTransform rt, Color c)
        {
            if (rt != null && rt.TryGetComponent(out Graphic g)) g.color = c;
        }

        private RectTransform Get(TutorialTarget t)
        {
            switch (t)
            {
                case TutorialTarget.TargetNumber: return _targetNumber;
                case TutorialTarget.DiceSlots: return _diceSlots;
                case TutorialTarget.Roll: return _rollButton;
                case TutorialTarget.Stop: return _stopButton;
                case TutorialTarget.Totals: return _totals;
                case TutorialTarget.Attack: return _attackCard;
                case TutorialTarget.Heal: return _healCard;
                case TutorialTarget.Counter: return _counterCard;
                case TutorialTarget.Reward: return _rewardArea;
                default: return null;
            }
        }

        // 대상들의 합집합 (_root 로컬 좌표). 켜져 있지 않은 대상은 건너뛴다.
        private bool TryGetUnion(TutorialTarget[] targets, out Rect union)
        {
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            bool any = false;

            for (int i = 0; i < targets.Length; i++)
            {
                RectTransform rt = Get(targets[i]);
                if (rt == null || !rt.gameObject.activeInHierarchy) continue;

                // 주사위 칸 묶음은 컨테이너가 칸보다 넓을 수 있어 켜진 칸 자체의 범위를 쓴다
                if (targets[i] == TutorialTarget.DiceSlots && AddChildren(rt, ref min, ref max)) { any = true; continue; }

                AddRect(rt, ref min, ref max);
                any = true;
            }

            union = any ? Rect.MinMaxRect(min.x - _padding, min.y - _padding, max.x + _padding, max.y + _padding) : default;
            return any;
        }

        private void AddRect(RectTransform rt, ref Vector2 min, ref Vector2 max)
        {
            rt.GetWorldCorners(_corners);
            for (int c = 0; c < 4; c++)
            {
                Vector3 p = _root.InverseTransformPoint(_corners[c]);
                if (p.x < min.x) min.x = p.x;
                if (p.y < min.y) min.y = p.y;
                if (p.x > max.x) max.x = p.x;
                if (p.y > max.y) max.y = p.y;
            }
        }

        private bool AddChildren(RectTransform parent, ref Vector2 min, ref Vector2 max)
        {
            bool any = false;
            for (int i = 0; i < parent.childCount; i++)
            {
                if (parent.GetChild(i) is RectTransform child && child.gameObject.activeSelf)
                {
                    AddRect(child, ref min, ref max);
                    any = true;
                }
            }
            return any;
        }

        private void LayoutDim(Rect hole)
        {
            Rect r = _root.rect;
            float w = r.width, h = r.height;
            float x0 = Mathf.Clamp(hole.xMin - r.xMin, 0f, w);
            float x1 = Mathf.Clamp(hole.xMax - r.xMin, 0f, w);
            float y0 = Mathf.Clamp(hole.yMin - r.yMin, 0f, h);
            float y1 = Mathf.Clamp(hole.yMax - r.yMin, 0f, h);

            Place(_dimBottom, 0f, 0f, w, y0);
            Place(_dimTop, 0f, y1, w, h - y1);
            Place(_dimLeft, 0f, y0, x0, y1 - y0);
            Place(_dimRight, x1, y0, w - x1, y1 - y0);
            Place(_holeBlocker, x0, y0, x1 - x0, y1 - y0);
            Place(_frame, x0, y0, x1 - x0, y1 - y0);
        }

        private static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            if (rt == null) return;
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(Mathf.Max(0f, w), Mathf.Max(0f, h));
        }

        private sealed class ClickRelay : MonoBehaviour, IPointerClickHandler
        {
            public TutorialView Owner;
            public void OnPointerClick(PointerEventData eventData) => Owner?.OnRelayClick();
        }
    }
}
