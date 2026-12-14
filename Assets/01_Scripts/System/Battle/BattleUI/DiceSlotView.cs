using System;
using DiceHero.GameSystem.Dice;
using DiceHero.UI.Common;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 주사위 슬롯 칸 하나. 열리지 않은 칸은 자물쇠, 쓴 주사위는 비활성화(설명 말풍선은 계속 볼 수 있음),
    /// 봉인된 칸(속박의 마녀)은 별도 표시.
    /// </summary>
    public sealed class DiceSlotView : MonoBehaviour
    {
        [SerializeField] private Button _button;
        [SerializeField] private Image _icon;
        [SerializeField] private GameObject _lockIcon;
        [SerializeField] private GameObject _usedOverlay;
        [SerializeField] private GameObject _sealedOverlay;
        [SerializeField] private GameObject _selectedFrame;
        [SerializeField] private TooltipTarget _tooltip;

        private int _index;
        private string _diceId = "";

        public void Init(int index, Action<int> onClick)
        {
            _index = index;
            _button.onClick.AddListener(() => onClick(_index));
            if (_tooltip != null) _tooltip.TextProvider = () => DiceInfoText.Build(_diceId);
        }

        /// <param name="slot">null이면 빈칸 (locked면 무시)</param>
        public void Set(bool locked, DiceSlot slot, DiceIconLibrary icons, bool used, bool selected, bool selectable)
        {
            _lockIcon.SetActive(locked);

            bool filled = !locked && slot != null;
            _icon.enabled = filled;
            _diceId = filled ? slot.Definition.Id : "";
            if (filled) _icon.sprite = icons != null ? icons.Get(_diceId) : null;

            _usedOverlay.SetActive(filled && used);
            _sealedOverlay.SetActive(filled && slot.Sealed);
            _selectedFrame.SetActive(filled && selected);
            _button.interactable = filled && selectable;
        }
    }
}
