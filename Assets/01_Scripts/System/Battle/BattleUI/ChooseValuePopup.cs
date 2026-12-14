using System;
using Cysharp.Text;
using DiceHero.GameSystem.Dice;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// "내 맘대로 주사위" 눈 선택 팝업: 화살표로 눈 구성 중 하나를 고르고 [선택]을 누르면 굴림이 시작된다.
    /// ROLL을 누른 뒤 굴림 팝업 위에 작게 뜬다.
    /// </summary>
    public sealed class ChooseValuePopup : MonoBehaviour
    {
        [SerializeField] private GameObject _root;
        [SerializeField] private TMP_Text _valueLabel;
        [SerializeField] private Button _prevButton;
        [SerializeField] private Button _nextButton;
        [SerializeField] private Button _confirmButton;
        [SerializeField] private Button _cancelButton;   // 선택 사항 (밖을 눌러 닫는 대신)

        private DiceDefinition _definition;
        private Action<int> _onConfirm;
        private int _index;

        public bool IsOpen => _root.activeSelf;

        private void Awake()
        {
            _prevButton.onClick.AddListener(OnPrev);
            _nextButton.onClick.AddListener(OnNext);
            _confirmButton.onClick.AddListener(OnConfirm);
            if (_cancelButton != null) _cancelButton.onClick.AddListener(Close);
            _root.SetActive(false);
        }

        public void Open(DiceDefinition definition, Action<int> onConfirm)
        {
            _definition = definition;
            _onConfirm = onConfirm;
            _index = 0;
            Refresh();
            _root.SetActive(true);
        }

        public void Close()
        {
            _root.SetActive(false);
            _definition = null;
            _onConfirm = null;
        }

        private void OnPrev() { _index = (_index - 1 + _definition.FaceCount) % _definition.FaceCount; Refresh(); }
        private void OnNext() { _index = (_index + 1) % _definition.FaceCount; Refresh(); }

        private void OnConfirm()
        {
            Action<int> callback = _onConfirm;
            int value = _definition.GetFace(_index);
            Close();
            callback?.Invoke(value);
        }

        private void Refresh() => _valueLabel.SetTextFormat("{0}", _definition.GetFace(_index));
    }
}
