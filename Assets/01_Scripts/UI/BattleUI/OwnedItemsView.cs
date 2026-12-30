using Cysharp.Text;
using Data;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Items;
using DiceHero.UI.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 플레이어 옆에 소지 유물 아이콘을 세로로 보여 준다 (몬스터 주사위 아이콘과 같은 방식).
    ///  - 마우스를 올리면 [이름] + 설명, 쿨타임 중이면 남은 노드 수도 보여 준다
    ///  - 쿨타임 중인 유물은 어둡게 + 남은 노드 수 (Cooldown Labels, 선택 사항)
    ///  - 전투 중 발동하면 아이콘이 커졌다 돌아온다
    /// 빈칸은 숨긴다. 항상 켜져 있는 Player_Side에 붙인다.
    /// 작성자: RMS
    /// </summary>
    public sealed class OwnedItemsView : MonoBehaviour
    {
        [Tooltip("위에서부터 5칸. 같은 오브젝트에 TooltipTarget을 붙이면 설명이 뜬다.")]
        [SerializeField] private Image[] _icons;
        [Tooltip("쿨타임 남은 노드 수 (선택 사항). 아이콘과 같은 순서.")]
        [SerializeField] private TMP_Text[] _cooldownLabels;
        [SerializeField] private ItemIconLibrary _itemIcons;
        [Tooltip("쿨타임 중인 유물의 색")]
        [SerializeField] private Color _cooldownColor = new Color(0.35f, 0.35f, 0.4f, 1f);

        [Header("발동 연출")]
        [SerializeField] private float _punchScale = 0.4f;
        [SerializeField] private float _punchSeconds = 0.35f;

        private bool _inShop;

        private static RunState Run => Data.Run.HasRun ? Data.Run.Current : null;

        private void Awake()
        {
            for (int i = 0; i < _icons.Length; i++)
            {
                int index = i;
                TooltipTarget tip = _icons[i].GetComponent<TooltipTarget>();
                if (tip != null) tip.TextProvider = () => BuildTooltip(index);
            }
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<RunStartedEvent>(OnRunStarted);
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<ItemInventoryChangedEvent>(OnItemsChanged);
            SystemEventBus.Subscribe<ItemTriggeredEvent>(OnItemTriggered);
            Refresh();
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<RunStartedEvent>(OnRunStarted);
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<ItemInventoryChangedEvent>(OnItemsChanged);
            SystemEventBus.Unsubscribe<ItemTriggeredEvent>(OnItemTriggered);
        }

        private void OnRunStarted(in RunStartedEvent e) => Refresh();

        private void OnItemsChanged(in ItemInventoryChangedEvent e) => Refresh();

        // 노드가 바뀌면 쿨타임이 줄어든다. 상점에서는 상점 화면과 겹치지 않게 숨긴다
        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            _inShop = e.Encounter.Type == NodeType.Shop;
            Refresh();
        }

        private void OnItemTriggered(in ItemTriggeredEvent e)
        {
            Refresh();   // 발동하면서 쿨타임이 시작됐을 수 있다
            if ((uint)e.SlotIndex >= (uint)_icons.Length) return;
            Transform icon = _icons[e.SlotIndex].transform;
            if (!icon.gameObject.activeInHierarchy) return;
            icon.DOKill();
            icon.localScale = Vector3.one;
            icon.DOPunchScale(Vector3.one * _punchScale, _punchSeconds, 6, 0.5f).SetUpdate(true).SetLink(icon.gameObject);
        }

        private void Refresh()
        {
            RunState run = Run;
            for (int i = 0; i < _icons.Length; i++)
            {
                ItemDefinition item = _inShop ? null : ItemInventory.Get(run, i);
                _icons[i].gameObject.SetActive(item != null);
                if (item == null) continue;

                int cooldown = run.GetItemCooldown(i);
                _icons[i].sprite = _itemIcons != null ? _itemIcons.Get(item) : null;
                _icons[i].color = cooldown > 0 ? _cooldownColor : Color.white;

                if (_cooldownLabels == null || i >= _cooldownLabels.Length || _cooldownLabels[i] == null) continue;
                _cooldownLabels[i].gameObject.SetActive(cooldown > 0);
                if (cooldown > 0) _cooldownLabels[i].SetTextFormat("{0}", cooldown);
            }
        }

        private static string BuildTooltip(int slot)
        {
            RunState run = Run;
            ItemDefinition item = ItemInventory.Get(run, slot);
            if (item == null) return null;
            string text = ItemInfoText.Full(item);
            int cooldown = run.GetItemCooldown(slot);
            return cooldown > 0 ? ZString.Concat(text, "\n", TooltipText.Highlight(ZString.Concat("*쿨타임 ", cooldown, "노드 남음"))) : text;
        }
    }
}
