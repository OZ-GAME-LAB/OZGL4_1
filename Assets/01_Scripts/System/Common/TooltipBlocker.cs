using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// 말풍선 크기만큼만 클릭/호버를 막는 투명 차단막. TooltipView가 시작할 때 말풍선 Root의 자식으로 만든다 (씬 작업 필요 없음).
    /// 아무것도 그리지 않으므로 드로우콜/메시 비용이 없고, Root를 따라 켜지고 꺼진다.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class TooltipBlocker : Graphic, IPointerExitHandler
    {
        // 그리지 않는 Graphic: 레이캐스트만 받는다
        public override void SetMaterialDirty() { }
        public override void SetVerticesDirty() { }
        protected override void OnPopulateMesh(VertexHelper vh) => vh.Clear();

        // 차단막 위를 벗어나면 말풍선을 닫는다 (대상으로 돌아가면 대상의 Enter가 다시 띄운다)
        public void OnPointerExit(PointerEventData eventData)
        {
            TooltipView view = TooltipView.Instance;
            if (view != null) view.Hide();
        }

        /// <summary>root 전체를 덮는 차단막을 만들어 돌려준다. 레이아웃 그룹은 무시하고, 가장 위에 놓는다.</summary>
        public static GameObject Create(RectTransform root)
        {
            var go = new GameObject("Blocker", typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(root, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.SetAsLastSibling();

            var le = go.AddComponent<LayoutElement>();
            le.ignoreLayout = true;

            var blocker = go.AddComponent<TooltipBlocker>();
            blocker.raycastTarget = true;
            return go;
        }
    }
}
