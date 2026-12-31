using System;
using Core;
using Cysharp.Text;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Flow;
using DiceHero.GameSystem.Items;
using DiceHero.GameSystem.Shop;
using DiceHero.UI.Common;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 유물 교체 팝업. 유물 칸이 꽉 찬 상태에서 새 유물을 받을 때 버릴 유물을 고른다. 주사위 버리기 팝업(DiscardPopupView)과 같은 구성이다.
    ///  1) 지금 가진 유물을 보여 준다 (마우스를 올리면 설명 말풍선)
    ///  2) 유물 클릭 → "○○를 버리시겠습니까?" [예] [아니요]
    ///  3) [예] → 교체 확정, [재선택] → 팝업을 닫고 보상 / 상점으로 돌아가기
    /// 보상: RewardPopupView가 Open을 부르고, 끝나면 Close한다.
    /// 상점: 여기서 ShopItemReplaceRequiredEvent를 직접 받아 처리한다 (ShopPopupView는 몰라도 된다).
    /// 이 스크립트는 항상 켜져 있는 Item_Replace에 붙이고, 보이는 부분은 _root로 켜고 끈다.
    /// 작성자: RMS
    /// </summary>
    public sealed class ItemReplacePopup : MonoBehaviour
    {
        [SerializeField] private GameObject _root;
        [Tooltip("\"[부활] 대신 버릴 유물 선택\" 문구 (선택 사항)")]
        [SerializeField] private TMP_Text _titleLabel;

        [Header("유물 칸 (최대 5칸, 왼쪽부터)")]
        [Tooltip("칸마다 Button. 같은 오브젝트에 TooltipTarget을 붙이면 유물 설명이 뜬다.")]
        [SerializeField] private Button[] _slotButtons;
        [SerializeField] private Image[] _slotIcons;
        [Tooltip("고른 칸 표시 (선택 사항). 칸 수와 같은 순서.")]
        [SerializeField] private GameObject[] _selectedMarks;
        [SerializeField] private ItemIconLibrary _itemIcons;

        [Header("확인")]
        [SerializeField] private GameObject _confirmGroup;   // 확인 문구 + [예] [아니요]
        [SerializeField] private TMP_Text _confirmLabel;
        [SerializeField] private Button _yesButton;
        [SerializeField] private Button _noButton;
        [SerializeField] private Button _backButton;         // [재선택]

        private ItemDefinition[] _items;
        private Func<int, bool> _onConfirm;
        private Action _onCancel;
        private int _picked = -1;
        private bool _fromShop;
        private GameFlowCoordinator _coordinator;   // 상점 흐름을 얻는 곳. 씬에 있어서 프리팹에 연결할 수 없어 처음 쓸 때 찾는다

        public bool IsOpen => _root.activeSelf;

        private void Awake()
        {
            _items = new ItemDefinition[_slotButtons.Length];
            for (int i = 0; i < _slotButtons.Length; i++)
            {
                int index = i;
                _slotButtons[i].onClick.AddListener(() => OnSlotClicked(index));
                TooltipTarget tip = _slotButtons[i].GetComponent<TooltipTarget>();
                if (tip != null) tip.TextProvider = () => ItemInfoText.Full(_items[index]);
            }
            _yesButton.onClick.AddListener(OnYes);
            _noButton.onClick.AddListener(OnNo);
            _backButton.onClick.AddListener(OnBack);
            _root.SetActive(false);
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<ShopItemReplaceRequiredEvent>(OnShopReplaceRequired);
            SystemEventBus.Subscribe<ShopReplaceClosedEvent>(OnShopReplaceClosed);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<ShopItemReplaceRequiredEvent>(OnShopReplaceRequired);
            SystemEventBus.Unsubscribe<ShopReplaceClosedEvent>(OnShopReplaceClosed);
        }

        /// <param name="newItem">새로 받을 유물 (제목에 이름을 보여 준다)</param>
        /// <param name="onConfirm">버릴 칸이 정해졌다. 교체에 성공하면 true (부른 쪽이 Close)</param>
        /// <param name="onCancel">[재선택]으로 나갔다</param>
        public void Open(ItemDefinition newItem, Func<int, bool> onConfirm, Action onCancel)
        {
            _onConfirm = onConfirm;
            _onCancel = onCancel;
            _picked = -1;
            _fromShop = false;

            RunState run = Data.Run.HasRun ? Data.Run.Current : null;
            for (int i = 0; i < _slotButtons.Length; i++)
            {
                ItemDefinition item = ItemInventory.Get(run, i);
                _items[i] = item;
                _slotButtons[i].gameObject.SetActive(item != null);
                if (item != null && i < _slotIcons.Length)
                    _slotIcons[i].sprite = _itemIcons != null ? _itemIcons.Get(item) : null;
            }
            if (_titleLabel != null && newItem != null)
                _titleLabel.text = ZString.Concat("[", newItem.Name, "] 대신 버릴 유물 선택");

            _root.SetActive(true);
            Refresh();
        }

        public void Close()
        {
            _root.SetActive(false);
            _onConfirm = null;
            _onCancel = null;
            _picked = -1;
            _fromShop = false;
        }

        // ================= 상점 =================

        private void OnShopReplaceRequired(in ShopItemReplaceRequiredEvent e)
        {
            if (ShopFlow == null)
            {
                Utils.LogError("[ItemReplacePopup] 상점 흐름(GameFlowCoordinator)을 찾지 못했습니다.");
                return;
            }
            Open(ItemCatalog.Get(e.ItemId), TryReplaceInShop, () => ShopFlow?.TryCancelReplace());
            _fromShop = true;
        }

        // 교체가 끝나거나 취소되면 ShopFlow가 보낸다 (주사위 교체 때도 오므로 상점에서 연 경우만 닫는다)
        private void OnShopReplaceClosed(in ShopReplaceClosedEvent e)
        {
            if (_fromShop) Close();
        }

        private bool TryReplaceInShop(int slot)
        {
            ShopFlow flow = ShopFlow;
            return flow != null && flow.TryConfirmItemReplace(slot, out ShopError _);
        }

        private ShopFlow ShopFlow
        {
            get
            {
                if (_coordinator == null) _coordinator = FindAnyObjectByType<GameFlowCoordinator>();
                return _coordinator != null && _coordinator.Shop != null ? _coordinator.Shop.Flow : null;
            }
        }

        // ================= 입력 =================

        private void OnSlotClicked(int index)
        {
            if (_items[index] == null) return;
            _picked = index;
            string name = _items[index].Name;
            _confirmLabel.text = ZString.Concat(name, HasFinalConsonant(name) ? "을" : "를", " 버리시겠습니까?");
            Refresh();
            Select(_yesButton);   // 단축키 선택을 [예]로 옮긴다 (누르지는 않는다)
        }

        private void OnYes()
        {
            if (_picked < 0 || _onConfirm == null) return;
            _yesButton.interactable = false;   // 연타 방지
            if (!_onConfirm(_picked))
            {
                Utils.LogWarning("[ItemReplacePopup] 유물을 교체하지 못했습니다. 다시 골라 주세요.");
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

        /// <summary>마지막 글자에 받침이 있는지 (을 / 를 고르기).</summary>
        private static bool HasFinalConsonant(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            char c = text[text.Length - 1];
            return c >= '가' && c <= '힣' && (c - '가') % 28 != 0;
        }
    }
}
