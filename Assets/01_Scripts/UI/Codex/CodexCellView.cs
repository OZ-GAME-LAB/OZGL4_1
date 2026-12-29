using System;
using Cysharp.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DiceHero.UI.Codex
{
    /// <summary>
    /// 도감 목록의 한 줄 (Codex_Cell 프리팹). 누르거나 단축키로 옮기면 오른쪽 정보창이 바뀐다.
    /// 배치와 크기는 프리팹에서 고친다. 색은 CodexPopupView가 정한다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CodexCellView : MonoBehaviour, ISelectHandler
    {
        [SerializeField] private Button _button;
        [Tooltip("줄 배경. 고른 줄은 밝게 칠한다.")]
        [SerializeField] private Image _background;
        [Tooltip("왼쪽의 등급 색 막대.")]
        [SerializeField] private Image _gradeBar;
        [SerializeField] private Image _icon;
        [Tooltip("도감 번호 (No.01). 비우면 번호 없음.")]
        [SerializeField] private TMP_Text _numberLabel;
        [SerializeField] private TMP_Text _nameLabel;

        private int _index;
        private Action<int> _onSelected;

        public Button Button => _button;

        public void Init(int index, Action<int> onSelected)
        {
            _index = index;
            if (_numberLabel != null) _numberLabel.SetTextFormat("No.{0:00}", index + 1);
            _onSelected = onSelected;
        }

        public void Set(Sprite icon, Color iconColor, string displayName, Color nameColor, Color gradeColor)
        {
            _icon.sprite = icon;
            _icon.color = iconColor;
            _icon.enabled = icon != null;
            _nameLabel.text = displayName;
            _nameLabel.color = nameColor;
            _gradeBar.color = gradeColor;
        }

        public void SetBackground(Color color) => _background.color = color;

        // 마우스로 눌러도 선택되므로 클릭과 단축키 이동이 모두 여기로 온다
        public void OnSelect(BaseEventData eventData) => _onSelected?.Invoke(_index);
    }
}
