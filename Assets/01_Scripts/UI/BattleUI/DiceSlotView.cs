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
    public sealed class DiceSlotView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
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
            if (_tooltip != null) _tooltip.TextProvider = () => DiceInfoText.Build(_diceId);
        }

        /// <param name="slot">null이면 빈칸 (locked면 무시)</param>
        public void Set(bool locked, DiceSlot slot, DiceIconLibrary icons, bool used, bool selected, bool selectable)
        {
            _lockIcon.SetActive(locked);

            bool filled = !locked && slot != null;
            _icon.enabled = filled;
            _diceId = filled ? slot.Definition.Id : "";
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
}
