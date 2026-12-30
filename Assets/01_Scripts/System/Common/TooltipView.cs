using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// 설명 말풍선 하나(씬에 1개). 항상 켜져 있는 오브젝트에 붙이고, 실제 말풍선 UI(_root)는 자식으로 둔다.
    /// 스크린 스페이스 오버레이 캔버스 기준으로 anchor 위 → 아래 → 오른쪽 → 왼쪽 순서로 자리를 찾고,
    /// 화면 밖으로 나가지 않게 보정한다 (보상 카드처럼 위아래가 꽉 찬 대상은 옆에 뜬다).
    /// 말풍선의 모든 그래픽은 Raycast Target을 끈다 (켜 두면 말풍선이 마우스를 가로채 깜빡인다).
    /// 일반 표시: 폭을 글자에 맞추되 Min~Max Width 안에서만 바뀐다. 더 길면 줄을 바꾼다 (RMS).
    /// 작게 표시(compact): 폭을 글자에 맞추고(짝수 px) 가로세로 가운데 정렬, 프레임 스프라이트 교체(선택). 닫거나 일반 표시 때 원래 모양으로 돌아간다 (RMS).
    /// </summary>
    public sealed class TooltipView : MonoBehaviour
    {
        public static TooltipView Instance { get; private set; }

        [SerializeField] private RectTransform _root;
        [SerializeField] private TMP_Text _label;
        [SerializeField] private float _margin = 4f;

        [Header("일반 표시의 폭 (px, 여백 포함)")]
        [SerializeField, Min(0f)] private float _minWidth = 120f;
        [Tooltip("이보다 길면 줄을 바꾼다")]
        [SerializeField, Min(0f)] private float _maxWidth = 276f;

        [Header("작게 표시 (TooltipTarget의 Compact를 켠 대상만)")]
        [Tooltip("작게 표시할 때 좌우 안쪽 여백 (px)")]
        [SerializeField, Min(0)] private int _compactPaddingX = 20;
        [Tooltip("작게 표시할 때 위아래 안쪽 여백 (px)")]
        [SerializeField, Min(0)] private int _compactPaddingY = 6;
        [Tooltip("비워 두면 일반 툴팁과 같은 프레임. 넣으면 작게 표시할 때만 이 스프라이트로 바뀐다 (얇은 프레임 추천)")]
        [SerializeField] private Sprite _compactFrame;

        // 일반 표시 모양 (프리팹에 설정된 값을 시작할 때 기억해 둔다)
        private HorizontalOrVerticalLayoutGroup _layout;
        private Image _frame;
        private Sprite _normalFrame;
        private RectOffset _normalPadding;
        private TextAnchor _normalChildAlign;
        private TextAlignmentOptions _normalTextAlign;
        private bool _isCompact;

        private void Awake()
        {
            Instance = this;
            _root.pivot = new Vector2(0.5f, 0f);

            _layout = _root.GetComponent<HorizontalOrVerticalLayoutGroup>();
            _frame = _root.GetComponent<Image>();
            if (_frame != null) _normalFrame = _frame.sprite;
            _normalTextAlign = _label.alignment;
            if (_layout != null)
            {
                RectOffset p = _layout.padding;
                _normalPadding = new RectOffset(p.left, p.right, p.top, p.bottom);
                _normalChildAlign = _layout.childAlignment;
            }

            _root.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void Show(string text, RectTransform anchor) => Show(text, anchor, false);

        public void Show(string text, RectTransform anchor, bool compact)
        {
            if (string.IsNullOrEmpty(text) || anchor == null) return;

            _label.text = text;
            ApplyStyle(compact, text);
            _root.gameObject.SetActive(true);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_root);

            Vector3 scale = _root.lossyScale;
            Vector3 anchorScale = anchor.lossyScale;
            Vector3 p = anchor.position;
            Rect r = anchor.rect;
            float anchorTop = p.y + r.height * (1f - anchor.pivot.y) * anchorScale.y;
            float anchorBottom = p.y - r.height * anchor.pivot.y * anchorScale.y;
            float anchorRight = p.x + r.width * (1f - anchor.pivot.x) * anchorScale.x;
            float anchorLeft = p.x - r.width * anchor.pivot.x * anchorScale.x;

            float width = _root.rect.width * scale.x;
            float height = _root.rect.height * scale.y;
            float margin = _margin * scale.y;

            // 위치 고르기 (말풍선 pivot = 아래 가운데): 위 → 아래 → 오른쪽 → 왼쪽
            if (anchorTop + margin + height <= Screen.height)
            {
                p.y = anchorTop + margin;
            }
            else if (anchorBottom - margin - height >= 0f)
            {
                p.y = anchorBottom - margin - height;
            }
            else
            {
                // 위아래 모두 자리가 없으면 옆에 세로 가운데 맞춤
                p.x = anchorRight + margin + width <= Screen.width
                    ? anchorRight + margin + width * 0.5f
                    : anchorLeft - margin - width * 0.5f;
                p.y = (anchorTop + anchorBottom) * 0.5f - height * 0.5f;
            }

            // 화면 안으로 보정
            float halfWidth = width * 0.5f;
            p.x = Mathf.Clamp(p.x, halfWidth, Mathf.Max(halfWidth, Screen.width - halfWidth));
            p.y = Mathf.Clamp(p.y, 0f, Mathf.Max(0f, Screen.height - height));

            // 픽셀 폰트가 번지지 않도록 캔버스 1px(= 화면 scale px) 단위로 맞춘다 (Root 폭은 짝수로)
            float px = scale.x;
            if (px > 0f)
            {
                p.x = Mathf.Round(p.x / px) * px;
                p.y = Mathf.Round(p.y / px) * px;
            }

            _root.position = p;
        }

        public void Hide() => _root.gameObject.SetActive(false);

        // 작게 표시 ↔ 일반 표시 전환. 높이는 ContentSizeFitter(세로)가 그대로 맞춘다.
        private void ApplyStyle(bool compact, string text)
        {
            if (compact)
            {
                if (_layout != null)
                {
                    _layout.padding = new RectOffset(_compactPaddingX, _compactPaddingX, _compactPaddingY, _compactPaddingY);
                    _layout.childAlignment = TextAnchor.MiddleCenter;
                }
                _label.alignment = TextAlignmentOptions.Center;   // 가로세로 가운데 (프레임 최소 높이보다 글자가 낮아도 가운데에 온다)
                if (_frame != null && _compactFrame != null) _frame.sprite = _compactFrame;

                float textWidth = _label.GetPreferredValues(text).x;
                float width = Mathf.Ceil((textWidth + _compactPaddingX * 2) * 0.5f) * 2f;   // 짝수 px
                _root.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
                _isCompact = true;
            }
            else if (_isCompact)
            {
                if (_layout != null)
                {
                    _layout.padding = new RectOffset(_normalPadding.left, _normalPadding.right, _normalPadding.top, _normalPadding.bottom);
                    _layout.childAlignment = _normalChildAlign;
                }
                _label.alignment = _normalTextAlign;
                if (_frame != null) _frame.sprite = _normalFrame;
                _isCompact = false;
            }

            if (!compact) FitWidth(text);
        }

        // 가장 긴 줄에 맞춘 폭 (짝수 px, Min~Max)
        private void FitWidth(string text)
        {
            float padding = _layout != null ? _layout.padding.horizontal : 0f;
            float textWidth = _label.GetPreferredValues(text, float.PositiveInfinity, float.PositiveInfinity).x;
            float width = Mathf.Clamp(Mathf.Ceil((textWidth + padding) * 0.5f) * 2f, _minWidth, Mathf.Max(_minWidth, _maxWidth));
            _root.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
        }
    }
}
