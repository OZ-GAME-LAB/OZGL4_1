using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.UI.Events;
using UnityEngine;

namespace DiceHero.GameSystem.Hotkey
{
    /// <summary>
    /// 설정창을 이벤트로 열고 닫는 연결용 컴포넌트. Esc(HotkeyManager)가 SettingsOpenRequestedEvent를 내보내면 창을 켜고,
    /// GameSettings.RequestClose()가 SettingsCloseRequestedEvent를 내보내면 끈다.
    /// ★ 항상 켜져 있는 오브젝트(예: 팝업들의 부모 Canvas)에 붙이고, 창 오브젝트는 Window에 연결한다.
    ///   창 자신에 붙이면 꺼지는 순간 구독도 사라져 다시 열리지 않는다.
    /// 설정창의 [닫기] 버튼은 GameSettings.RequestClose()를 불러야 한다 (Esc 토글 상태가 맞도록).
    /// </summary>
    public sealed class SettingsWindowToggle : MonoBehaviour
    {
        [SerializeField] private GameObject _window;

        private void OnEnable()
        {
            UIEventBus.Subscribe<SettingsOpenRequestedEvent>(OnOpen);
            SystemEventBus.Subscribe<SettingsCloseRequestedEvent>(OnClose);
        }

        private void OnDisable()
        {
            UIEventBus.Unsubscribe<SettingsOpenRequestedEvent>(OnOpen);
            SystemEventBus.Unsubscribe<SettingsCloseRequestedEvent>(OnClose);
        }

        private void OnOpen(in SettingsOpenRequestedEvent e)
        {
            if (_window != null) _window.SetActive(true);
        }

        private void OnClose(in SettingsCloseRequestedEvent e)
        {
            if (_window != null) _window.SetActive(false);
        }
    }
}
