using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// 설명 말풍선 하나(씬에 1개). 항상 켜져 있는 오브젝트에 붙이고, 실제 말풍선 UI(_root)는 자식으로 둔다.
    /// 스크린 스페이스 오버레이 캔버스 기준으로 anchor 위(자리가 없으면 아래)에 띄우고 화면 밖으로 나가지 않게 보정한다.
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
            float anchorTop = p.y + anchor.rect.height * (1f - anchor.pivot.y) * anchorScale.y;
            float anchorBottom = p.y - anchor.rect.height * anchor.pivot.y * anchorScale.y;
            float height = _root.rect.height * scale.y;
            float margin = _margin * scale.y;

            p.y = anchorTop + margin + height <= Screen.height ? anchorTop + margin : anchorBottom - margin - height;

            float halfWidth = _root.rect.width * scale.x * 0.5f;
            p.x = Mathf.Clamp(p.x, halfWidth, Mathf.Max(halfWidth, Screen.width - halfWidth));

            _root.position = p;
        }

        public void Hide() => _root.gameObject.SetActive(false);
    }
}
