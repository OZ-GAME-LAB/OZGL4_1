using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// 마우스를 올리면 설명 말풍선을 띄운다. 문구는 올렸을 때 만들어지므로(TextProvider) 평소 비용이 없다.
    /// 버튼이 비활성화돼도 그래픽의 Raycast Target이 켜져 있으면 계속 동작한다 (쓴 주사위 설명 유지).
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class TooltipTarget : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        /// <summary>null이거나 빈 문구를 돌려주면 말풍선을 띄우지 않는다.</summary>
        public Func<string> TextProvider;

        private RectTransform _rect;

        private void Awake() => _rect = (RectTransform)transform;

        public void OnPointerEnter(PointerEventData eventData)
        {
            TooltipView view = TooltipView.Instance;
            if (view == null || TextProvider == null) return;
            view.Show(TextProvider(), _rect);
        }

        public void OnPointerExit(PointerEventData eventData) => Hide();

        private void OnDisable() => Hide();

        private static void Hide()
        {
            TooltipView view = TooltipView.Instance;
            if (view != null) view.Hide();
        }
    }
}
