using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.GameSystem.Hotkey
{
    /// <summary>
    /// 이 버튼은 단축키 선택이 "자동으로" 잡힐 때 건너뛴다 (예: 전투 화면의 설정 버튼).
    /// 선택이 없는 상태에서 키를 누르거나 패널이 열려 첫 버튼을 고를 때만 해당하고, 방향키로 직접 가는 것은 그대로 된다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HotkeyNoAutoFocus : MonoBehaviour
    {
        [Tooltip("방향키로 이 버튼에 올 때 먼저 거칠 버튼 (선택 사항). 예: 설정 버튼에 도감 버튼을 넣으면 도감을 거쳐야 설정으로 간다.")]
        [SerializeField] private Selectable _via;

        /// <summary>from에서 이 버튼으로 올 때 대신 고를 버튼. 바로 와도 되면 null (비어 있음 / 꺼짐 / 잠김 / 이미 거쳐 옴).</summary>
        public GameObject Detour(GameObject from) =>
            _via != null && _via.gameObject != from && _via.isActiveAndEnabled && _via.IsInteractable() ? _via.gameObject : null;
    }
}
