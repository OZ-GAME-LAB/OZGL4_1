using UnityEngine;

namespace DiceHero.GameSystem.Hotkey
{
    /// <summary>
    /// 이 버튼은 단축키 선택이 "자동으로" 잡힐 때 건너뛴다 (예: 전투 화면의 설정 버튼).
    /// 선택이 없는 상태에서 키를 누르거나 패널이 열려 첫 버튼을 고를 때만 해당하고, 방향키로 직접 가는 것은 그대로 된다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HotkeyNoAutoFocus : MonoBehaviour
    {
    }
}
