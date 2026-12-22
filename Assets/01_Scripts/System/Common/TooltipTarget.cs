using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// 마우스를 올리면 설명 말풍선을 띄운다. 문구는 올렸을 때 만들어지므로(TextProvider) 평소 비용이 없다.
    /// 버튼이 비활성화돼도 그래픽의 Raycast Target이 켜져 있으면 계속 동작한다 (쓴 주사위 설명 유지).
    /// 작게 표시(_compact): 짧은 한 줄 설명용. 말풍선을 글자 폭에 맞춰 줄이고 가운데 정렬한다 (RMS, 선공 마크).
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class TooltipTarget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        /// <summary>null이거나 빈 문구를 돌려주면 말풍선을 띄우지 않는다.</summary>
        public Func<string> TextProvider;

        [Tooltip("켜면 이 대상의 툴팁만 글자 폭에 맞춰 작게, 가운데 정렬로 뜬다 (짧은 한 줄 설명용)")]
        [SerializeField] private bool _compact;

        private RectTransform _rect;

        private void Awake() => _rect = (RectTransform)transform;

        public void OnPointerEnter(PointerEventData eventData)
        {
            TooltipView view = TooltipView.Instance;
            if (view == null || TextProvider == null) return;
            view.Show(TextProvider(), _rect, _compact);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            // 말풍선이 대상 위로 겹쳐 뜬 경우: 포인터가 말풍선 차단막으로 넘어간 것이므로 닫지 않는다 (닫으면 깜빡인다).
            // 차단막 위를 벗어나면 TooltipBlocker가 닫는다.
            TooltipView view = TooltipView.Instance;
            if (view != null && view.IsBlocker(eventData.pointerCurrentRaycast.gameObject)) return;
            Hide();
        }

        private void OnDisable() => Hide();

        private static void Hide()
        {
            TooltipView view = TooltipView.Instance;
            if (view != null) view.Hide();
        }
    }
}
