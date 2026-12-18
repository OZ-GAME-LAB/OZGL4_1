using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// 마우스가 이 UI에 들어오고 나가는 것을 알려 주기만 하는 작은 중계기.
    /// 연출은 구독하는 쪽(ActionCardsPanel 등)이 맡는다. 코드에서 AddComponent로 붙여도 되고 프리팹에 붙여도 된다.
    /// 오브젝트가 꺼질 때는 PointerExit가 오지 않을 수 있으니, 구독하는 쪽이 숨길 때 상태를 직접 정리한다.
    /// 작성자: RMS
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PointerHoverRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        /// <summary>true = 들어옴, false = 나감.</summary>
        public event Action<bool> HoverChanged;

        public void OnPointerEnter(PointerEventData eventData) => HoverChanged?.Invoke(true);
        public void OnPointerExit(PointerEventData eventData) => HoverChanged?.Invoke(false);
    }
}
