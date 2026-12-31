using System;
using DG.Tweening;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Hotkey;
using DiceHero.UI.Common;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 주사위 슬롯 칸 하나. 열리지 않은 칸은 자물쇠, 쓴 주사위는 비활성화(설명 말풍선은 계속 볼 수 있음),
    /// 봉인된 칸(속박의 마녀)은 별도 표시.
    /// 연출:
    ///  - 마우스를 올리면 주사위 그림이 커서 쪽으로 살짝 따라가고, 벗어나면 제자리로 부드럽게 돌아간다
    ///  - 선택되는 순간 통통 튀며 살짝 눌렸다 펴진다 (선택하는 방법은 마우스 / Enter 모두 동일)
    /// 단축키로 가리킬 때 슬롯 전체가 올라가는 효과는 HotkeyManager가 맡는다.
    /// </summary>
    public sealed class DiceSlotView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler
    {
        [SerializeField] private Button _button;
        [SerializeField] private Image _icon;
        [SerializeField] private GameObject _lockIcon;
        [SerializeField] private GameObject _usedOverlay;
        [SerializeField] private GameObject _sealedOverlay;
        [SerializeField] private GameObject _selectedFrame;
        [SerializeField] private TooltipTarget _tooltip;

        [Header("연출 (기준 해상도 단위)")]
        [SerializeField, Min(0f)] private float _followRange = 3f;        // 그림이 커서를 따라 움직이는 최대 거리
        [SerializeField, Min(0f)] private float _followStrength = 0.3f;   // 커서가 중심에서 떨어진 거리 대비 이동 비율
        [SerializeField, Min(1f)] private float _followSharpness = 18f;   // 클수록 빨리 따라온다
        [SerializeField, Min(0f)] private float _hopHeight = 5f;          // 선택 시 튀는 높이
        [SerializeField, Min(0.05f)] private float _hopSeconds = 0.4f;    // 튀는 시간 (2번 튀며 잦아든다)
        [SerializeField, Min(0f)] private float _punchScale = 0.2f;

        private int _index;
        private string _diceId = "";
        private DiceSlot _slot;   // 말풍선에 바뀐 눈금(성장·쇠퇴)을 보여 주려고 들고 있는다 (RMS)

        private IDiceSlotDragHandler _drag;
        private bool _dragging;
        private Color _iconColor = Color.white;

        private RectTransform _rect;
        private RectTransform _iconRect;
        private Vector2 _iconBase;
        private Camera _cam;
        private bool _hover;
        private Vector2 _follow;
        private float _hop;
        private bool _needApply;      // 튀는 값이 바뀐 직후 한 번은 위치를 반영한다 (끝에서 0으로 돌아오는 프레임 포함)
        private bool _wasSelected;
        private Tween _hopTween;
        private TweenCallback<float> _hopSetter;

        private void Awake()
        {
            _rect = transform as RectTransform;
            _iconRect = _icon != null ? _icon.rectTransform : null;
            if (_iconRect != null) _iconBase = _iconRect.anchoredPosition;
            if (_icon != null) _iconColor = _icon.color;

            var canvas = GetComponentInParent<Canvas>();
            _cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;

            _hopSetter = SetHop;   // 델리게이트를 한 번만 만들어 매 선택마다 할당하지 않는다
        }

        private void OnDisable()
        {
            if (_hopTween != null && _hopTween.IsActive()) _hopTween.Kill();
            _hopTween = null;
            _hover = false;
            _follow = Vector2.zero;
            _hop = 0f;
            _wasSelected = false;
            _dragging = false;
            if (_icon != null) _icon.color = _iconColor;
            if (_iconRect != null)
            {
                _iconRect.DOKill();
                _iconRect.anchoredPosition = _iconBase;
                _iconRect.localScale = Vector3.one;
            }
        }

        public void Init(int index, Action<int> onClick)
        {
            _index = index;
            _button.onClick.AddListener(() => onClick(_index));
            if (_tooltip != null) _tooltip.TextProvider = () => DiceInfoText.Build(_diceId, _slot);
        }

        /// <summary>드래그 앤 드롭으로 칸을 바꾸는 쪽(DiceRollPanel)을 연결한다. 연결하지 않으면 드래그는 동작하지 않는다.</summary>
        public void SetDragHandler(IDiceSlotDragHandler handler) => _drag = handler;

        /// <summary>지금 그려진 주사위 그림 (드래그 중 따라다니는 그림을 만들 때 쓴다).</summary>
        public Sprite IconSprite => _icon != null ? _icon.sprite : null;
        public RectTransform IconRect => _iconRect;

        /// <summary>드래그 중에는 원래 자리의 그림을 흐리게 해서 "들고 있다"는 것을 보여 준다.</summary>
        public void SetDragSource(bool on)
        {
            if (_icon != null) _icon.color = on ? new Color(_iconColor.r, _iconColor.g, _iconColor.b, _iconColor.a * 0.35f) : _iconColor;
        }

        /// <param name="slot">null이면 빈칸 (locked면 무시)</param>
        public void Set(bool locked, DiceSlot slot, DiceIconLibrary icons, bool used, bool selected, bool selectable)
        {
            _lockIcon.SetActive(locked);

            bool filled = !locked && slot != null;
            _icon.enabled = filled;
            _diceId = filled ? slot.Definition.Id : "";
            _slot = filled ? slot : null;
            if (filled) _icon.sprite = icons != null ? icons.Get(_diceId) : null;

            _usedOverlay.SetActive(filled && used);
            _sealedOverlay.SetActive(filled && slot.Sealed);
            _selectedFrame.SetActive(filled && selected);
            _button.interactable = filled && selectable;

            bool nowSelected = filled && selected;
            if (nowSelected && !_wasSelected) PlayHop();
            _wasSelected = nowSelected;
        }

        // ───────────────────────── 연출 ─────────────────────────

        public void OnPointerEnter(PointerEventData e) => _hover = true;
        public void OnPointerExit(PointerEventData e) => _hover = false;

        // ───────────────────────── 드래그 앤 드롭 (자리 바꾸기) ─────────────────────────

        public void OnBeginDrag(PointerEventData e)
        {
            _dragging = _drag != null && _icon != null && _icon.enabled && _drag.CanBeginDrag(_index);
            if (_dragging) _drag.BeginDrag(_index, this, e);
        }

        public void OnDrag(PointerEventData e)
        {
            if (_dragging) _drag.Drag(e);
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (!_dragging) return;
            _dragging = false;
            _drag.EndDrag(e);
        }

        // 다른 칸에서 끌어온 주사위를 이 칸 위에 놓았다 (빈칸 / 잠긴 칸도 받는다 → 패널이 판단)
        public void OnDrop(PointerEventData e) => _drag?.Drop(_index);

        private void Update()
        {
            // 따라가는 중 / 돌아오는 중 / 튀는 중일 때만 계산한다
            if (_iconRect == null || !(_hover || _needApply || _follow.sqrMagnitude > 0.0004f || _hop != 0f)) return;
            _needApply = false;

            Vector2 target = Vector2.zero;
            if (_hover && _button.interactable &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(_rect, HotkeyInput.PointerPosition, _cam, out Vector2 local))
            {
                target = Vector2.ClampMagnitude((local - _rect.rect.center) * _followStrength, _followRange);
            }

            _follow = Vector2.Lerp(_follow, target, 1f - Mathf.Exp(-_followSharpness * Time.unscaledDeltaTime));
            if (!_hover && _follow.sqrMagnitude < 0.0004f) _follow = Vector2.zero;

            _iconRect.anchoredPosition = _iconBase + _follow + new Vector2(0f, _hop);
        }

        private void PlayHop()
        {
            if (_iconRect == null) return;

            if (_hopTween != null && _hopTween.IsActive()) _hopTween.Kill();
            _hopTween = DOVirtual.Float(0f, 1f, _hopSeconds, _hopSetter)
                .SetEase(Ease.Linear).SetUpdate(true).SetLink(gameObject);

            _iconRect.DOComplete();
            _iconRect.DOPunchScale(Vector3.one * _punchScale, _hopSeconds, 6, 0.6f)
                .SetUpdate(true).SetLink(gameObject);
        }

        // t: 0 → 1. 두 번 튀며 점점 낮아진다 (끝에서 0)
        private void SetHop(float t)
        {
            _hop = Mathf.Abs(Mathf.Sin(t * Mathf.PI * 2f)) * (1f - t) * _hopHeight;
            _needApply = true;
        }
    }

    /// <summary>주사위 칸 드래그 앤 드롭을 처리하는 쪽 (DiceRollPanel)이 구현한다.</summary>
    public interface IDiceSlotDragHandler
    {
        /// <summary>이 칸을 끌어도 되는지 (주사위가 있고, 지금 순서를 바꿀 수 있는 때).</summary>
        bool CanBeginDrag(int index);
        void BeginDrag(int index, DiceSlotView view, PointerEventData e);
        void Drag(PointerEventData e);
        void EndDrag(PointerEventData e);
        /// <summary>끌던 주사위를 toIndex 칸 위에 놓았다.</summary>
        void Drop(int toIndex);
    }
}