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
    /// </summary>
    public sealed class TooltipView : MonoBehaviour
    {
        public static TooltipView Instance { get; private set; }

        [SerializeField] private RectTransform _root;
        [SerializeField] private TMP_Text _label;
        [SerializeField] private float _margin = 4f;

        private void Awake()
        {
            Instance = this;
            _root.pivot = new Vector2(0.5f, 0f);
            _root.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void Show(string text, RectTransform anchor)
        {
            if (string.IsNullOrEmpty(text) || anchor == null) return;

            _label.text = text;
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
    }
}