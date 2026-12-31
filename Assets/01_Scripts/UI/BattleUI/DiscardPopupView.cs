using System;
using Core;
using Data;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Inventory;
using DiceHero.UI.Common;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 주사위 교체(버리기) 팝업. 슬롯이 꽉 찬 상태에서 새 주사위를 받을 때 버릴 칸을 고른다.
    ///  1) 지금 가진 주사위를 칸 순서대로 보여 준다 (마우스를 올리면 설명 말풍선)
    ///  2) 칸 클릭 → "○○를 버리시겠습니까?" [예] [아니요]
    ///  3) [예] → onConfirm(칸 번호). 성공하면 부른 쪽이 Close()한다. 실패하면 다시 고르게 한다.
    ///  4) [다시 고르기] → 팝업을 닫고 onCancel (보상 선택으로 돌아가기)
    /// 보상 화면(RewardPopupView)과 상점 화면이 같이 쓴다. 보상/상점 로직은 모르고 콜백만 부른다.
    /// 이 스크립트는 항상 켜져 있는 Discard_Confirm에 붙이고, 보이는 부분은 _root로 켜고 끈다.
    /// 작성자: RMS
    /// </summary>
    public sealed class DiscardPopupView : MonoBehaviour
    {
        [SerializeField] private GameObject _root;

        [Header("주사위 칸 (최대 슬롯 수만큼, 왼쪽부터)")]
        [Tooltip("칸마다 Button. 같은 오브젝트에 TooltipTarget을 붙이면 주사위 설명이 뜬다.")]
        [SerializeField] private Button[] _slotButtons;
        [SerializeField] private Image[] _slotIcons;
        [Tooltip("고른 칸 표시 (선택 사항). 칸 수와 같은 순서.")]
        [SerializeField] private GameObject[] _selectedMarks;
        [SerializeField] private DiceIconLibrary _icons;

        [Header("확인")]
        [SerializeField] private GameObject _confirmGroup;   // 확인 문구 + [예] [아니요]
        [SerializeField] private TMP_Text _confirmLabel;
        [SerializeField] private Button _yesButton;
        [SerializeField] private Button _noButton;
        [SerializeField] private Button _backButton;         // [다시 고르기]

        private string[] _ids;
        private Func<int, bool> _onConfirm;
        private Action _onCancel;
        private int _picked = -1;

        public bool IsOpen => _root.activeSelf;

        private void Awake()
        {
            _ids = new string[_slotButtons.Length];
            for (int i = 0; i < _slotButtons.Length; i++)
            {
                int index = i;
                _slotButtons[i].onClick.AddListener(() => OnSlotClicked(index));
                TooltipTarget tip = _slotButtons[i].GetComponent<TooltipTarget>();
                if (tip != null) tip.TextProvider = () => DiceInfoText.Build(_ids[index]);
            }
            _yesButton.onClick.AddListener(OnYes);
            _noButton.onClick.AddListener(OnNo);
            _backButton.onClick.AddListener(OnBack);
            _root.SetActive(false);
        }

        /// <param name="inventory">지금 가진 주사위 (DiceRollPanel.Inventory)</param>
        /// <param name="onConfirm">버릴 칸이 정해졌다. 교체에 성공하면 true (부른 쪽이 Close)</param>
        /// <param name="onCancel">[다시 고르기]로 나갔다</param>
        public void Open(DiceInventory inventory, Func<int, bool> onConfirm, Action onCancel)
        {
            _onConfirm = onConfirm;
            _onCancel = onCancel;
            _picked = -1;

            for (int i = 0; i < _slotButtons.Length; i++)
            {
                DiceSlot slot = inventory != null ? inventory.GetSlot(i) : null;
                bool on = slot != null;
                _ids[i] = on ? slot.Definition.Id : null;
                _slotButtons[i].gameObject.SetActive(on);
                if (on && i < _slotIcons.Length) _slotIcons[i].sprite = _icons != null ? _icons.Get(_ids[i]) : null;
            }

            _root.SetActive(true);
            Refresh();
        }

        public void Close()
        {
            _root.SetActive(false);
            _onConfirm = null;
            _onCancel = null;
            _picked = -1;
        }

        private void OnSlotClicked(int index)
        {
            _picked = index;
            DiceData data = GameData.GetDice(_ids[index]);
            string name = data != null ? data.name : _ids[index];
            _confirmLabel.text = name + "를 버리시겠습니까?";   // 주사위 이름은 모두 "~주사위"라 "를"
            Refresh();
            Select(_yesButton);   // 단축키 선택을 [예]로 옮긴다 (누르지는 않는다)
        }

        private void OnYes()
        {
            if (_picked < 0 || _onConfirm == null) return;
            _yesButton.interactable = false;   // 연타 방지
            if (!_onConfirm(_picked))
            {
                Utils.LogWarning("[DiscardPopup] 주사위를 교체하지 못했습니다. 다시 골라 주세요.");
                _picked = -1;
                Refresh();
            }
            // 성공하면 부른 쪽이 Close()한다
        }

        private void OnNo()
        {
            int last = _picked;
            _picked = -1;
            Refresh();
            if (last >= 0) Select(_slotButtons[last]);   // 고르던 칸으로 돌아간다
        }

        private static void Select(Selectable target)
        {
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(target.gameObject);
        }

        private void OnBack()
        {
            Action cancel = _onCancel;
            Close();
            cancel?.Invoke();
        }

        private void Refresh()
        {
            bool picked = _picked >= 0;
            _confirmGroup.SetActive(picked);
            _yesButton.interactable = picked;
            if (_selectedMarks != null)
                for (int i = 0; i < _selectedMarks.Length; i++)
                    if (_selectedMarks[i] != null) _selectedMarks[i].SetActive(i == _picked);
        }
    }
}