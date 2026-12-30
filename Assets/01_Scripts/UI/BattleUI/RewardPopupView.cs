using System.Threading;
using Core;
using Cysharp.Threading.Tasks;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Reward;
using DiceHero.UI.Common;
using DiceHero.UI.Events;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 보상 화면 (UI 가이드 "보상 화면").
    ///  1) RewardOffersGeneratedEvent → 카드 최대 3장 표시, 동시에 뒤집기
    ///  2) 카드 클릭 = 고르기 (고른 카드는 올라가고 나머지는 어두워짐, 다른 카드를 누르면 바로 바뀜)
    ///  3) [다음] = RewardFlow.TryChoose로 확정 → RewardClaimedEvent → 화면 닫힘 (다음 노드 진행은 흐름 관리 코드)
    ///  4) 슬롯이 꽉 찬 주사위 보상 → RewardReplaceRequiredEvent → 버리기 팝업(DiscardPopupView)
    ///     [예] = TryReplaceSlot (바로 다음 노드), [다시 고르기] = TryCancelReplace (보상 선택으로)
    ///     유물 칸이 꽉 찬 유물 보상 → RewardItemReplaceRequiredEvent → 유물 교체 팝업(ItemReplacePopup)
    ///  5) [리롤] = RewardRerollButton(성우님)이 RewardFlow.TryReroll 호출 → 새 후보로 1)부터 다시.
    ///     카드가 뒤집히는 동안과 확정을 기다리는 동안에는 여기서 버튼을 잠근다 (연타하면 뒤집기가 겹친다)
    /// 이 스크립트는 항상 켜져 있는 Reward_Popup에 붙이고, 보이는 부분은 _root로 켜고 끈다.
    /// 작성자: RMS
    /// </summary>
    public sealed class RewardPopupView : MonoBehaviour
    {
        [SerializeField] private GameObject _root;
        [SerializeField] private RewardCardView[] _cards;   // 3장
        [Tooltip("보상 화면이 떠 있는 동안 숨길 것 (L1_HUD의 Node_Progress). 보상 화면에는 어두운 배경에 맞춘 노드 줄이 따로 있어서 겹쳐 보이지 않게 한다")]
        [SerializeField] private GameObject _hideWhileOpen;

        [Header("버튼")]
        [FormerlySerializedAs("_skipButton")]
        [SerializeField] private Button _nextButton;    // [다음]
        [Tooltip("[리롤] 버튼에 붙인 Canvas Group (선택). 카드가 뒤집히는 동안 잠근다")]
        [SerializeField] private CanvasGroup _rerollGroup;

        [Header("주사위 교체 (슬롯이 꽉 찼을 때)")]
        [SerializeField] private DiscardPopupView _discard;
        [Tooltip("지금 가진 주사위 목록을 읽는 곳 (L1_HUD의 DiceRollPanel)")]
        [SerializeField] private DiceRollPanel _dicePanel;

        [Header("유물 교체 (유물 칸이 꽉 찼을 때)")]
        [SerializeField] private ItemReplacePopup _itemReplace;

        /// <summary>보상 종류 하나의 등급별 아이콘. 비어 있는 등급은 Common 아이콘을 쓴다.</summary>
        [System.Serializable]
        private struct GradeIcons
        {
            public string label;   // 자동으로 채워짐. 인스펙터에서 Element 대신 종류 이름이 보이게
            public Sprite common;
            public Sprite rare;
            public Sprite epic;
            public Sprite legend;

            public Sprite Get(Grade grade)
            {
                Sprite s = grade == Grade.Legend ? legend
                    : grade == Grade.Epic ? epic
                    : grade == Grade.Rare ? rare
                    : common;
                return s != null ? s : common;
            }
        }

        [Header("아이콘")]
        [Tooltip("주사위 보상은 여기서 주사위 ID별 아이콘을 가져온다.")]
        [SerializeField] private DiceIconLibrary _diceIcons;
        [Tooltip("유물 보상은 여기서 유물별 아이콘을 가져온다. 비워 두면 아래 Item 칸의 등급별 아이콘을 쓴다.")]
        [SerializeField] private ItemIconLibrary _itemIcons;
        [Tooltip("RewardType 순서: Dice(비워 둠), SlotUp, AtkUp, MaxHpUp, Gold, CounterUp, Heal, RerollUp, HealUp, ItemSlotUp, Item(유물). 종류마다 일반/희귀/영웅/전설 아이콘.")]
        [SerializeField] private GradeIcons[] _typeIcons = new GradeIcons[11];

        private RewardFlow _flow;
        private int _count;
        private int _picked = -1;
        private bool _flipping;
        private bool _submitting;   // [다음]을 누르고 결과를 기다리는 중 (교체 팝업 포함)
        private bool _waitingOpen;   // 후보는 정해졌고, DP 연출이 끝나기를 기다리는 중

        /// <summary>보상 흐름(RewardFlow)을 가진 쪽(흐름 관리 코드)이 넘겨 준다.</summary>
        public void Init(RewardFlow flow) => _flow = flow;

        private void Awake()
        {
            for (int i = 0; i < _cards.Length; i++) _cards[i].Init(i, OnCardClicked);
            // ?. 는 Unity의 null 검사를 건너뛰므로 쓰지 않는다
            if (_nextButton != null) _nextButton.onClick.AddListener(OnNext);
            else Utils.LogError("[RewardPopup] [다음] 버튼 연결이 비어 있습니다. 버튼 오브젝트에 Button 컴포넌트가 있는지 확인하세요.");
            _root.SetActive(false);
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<RewardOffersGeneratedEvent>(OnOffers);
            SystemEventBus.Subscribe<RewardReplaceRequiredEvent>(OnReplaceRequired);
            SystemEventBus.Subscribe<RewardItemReplaceRequiredEvent>(OnItemReplaceRequired);
            SystemEventBus.Subscribe<RewardClaimedEvent>(OnClaimed);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<RewardOffersGeneratedEvent>(OnOffers);
            SystemEventBus.Unsubscribe<RewardReplaceRequiredEvent>(OnReplaceRequired);
            SystemEventBus.Unsubscribe<RewardItemReplaceRequiredEvent>(OnItemReplaceRequired);
            SystemEventBus.Unsubscribe<RewardClaimedEvent>(OnClaimed);
        }

        // ================= 이벤트 =================

        private void OnOffers(in RewardOffersGeneratedEvent e)
        {
            _count = Mathf.Min(e.Count, _cards.Length);
            RunState run = Data.Run.HasRun ? Data.Run.Current : null;

            for (int i = 0; i < _cards.Length; i++)
            {
                bool used = i < _count;
                _cards[i].gameObject.SetActive(used);
                if (!used) continue;

                RewardOffer offer = e.Get(i);
                RewardData reward = offer.Reward;
                bool ownedItem = offer.IsItem && DiceHero.GameSystem.Items.ItemInventory.Owns(run, offer.itemId);   // 똑같은 유물은 못 고른다
                bool available = offer.IsDice || (!ownedItem && reward != null && run != null && RewardRoller.IsUseful(reward, run));
                _cards[i].Bind(offer, IconFor(offer, reward), available);
            }

            _picked = -1;
            _submitting = false;
            _waitingOpen = true;
            DpGainView.WhenFinished(Open);   // 처치 DP 연출이 끝난 뒤에 연다 (연출 중이 아니면 바로)
        }

        private void Open()
        {
            if (!_waitingOpen) return;   // 기다리는 사이 보상이 이미 끝난 경우
            _waitingOpen = false;
            SetOpen(true);
            UIEventBus.Publish(new RewardPopupOpenedEvent());
            FlipAllAsync().Forget();
        }

        private void OnReplaceRequired(in RewardReplaceRequiredEvent e)
        {
            if (_discard == null || _dicePanel == null || _dicePanel.Inventory == null)
            {
                Utils.LogWarning("[RewardPopup] 버리기 팝업 연결이 비어 있어 선택을 취소합니다 (Discard / Dice Panel 확인).");
                _flow?.TryCancelReplace(out RewardError _);
                _submitting = false;
                ClearPick();
                return;
            }

            _discard.Open(_dicePanel.Inventory, TryReplace, OnReplaceCancelled);
        }

        private void OnItemReplaceRequired(in RewardItemReplaceRequiredEvent e)
        {
            if (_itemReplace == null)
            {
                // 유물 교체 팝업이 연결되지 않았으면 멈추지 않게 취소하고 다른 보상을 고르게 한다
                Utils.LogWarning("[RewardPopup] 유물 교체 팝업(Item Replace) 연결이 비어 있어 선택을 취소합니다.");
                OnReplaceCancelled();
                if ((uint)e.OfferIndex < (uint)_count) _cards[e.OfferIndex].ShowNotice("유물 칸이\n가득 찼다!");
                return;
            }

            _itemReplace.Open(e.Offer.Item, TryReplaceItem, OnReplaceCancelled);
        }

        private void OnClaimed(in RewardClaimedEvent e)
        {
            if (_discard != null && _discard.IsOpen) _discard.Close();
            if (_itemReplace != null && _itemReplace.IsOpen) _itemReplace.Close();
            _waitingOpen = false;
            SetOpen(false);
            _picked = -1;
            _submitting = false;
        }

        private void SetOpen(bool open)
        {
            _root.SetActive(open);
            if (_hideWhileOpen != null) _hideWhileOpen.SetActive(!open);
        }

        // ================= 연출 =================

        private async UniTaskVoid FlipAllAsync()
        {
            CancellationToken ct = this.GetCancellationTokenOnDestroy();
            _flipping = true;
            RefreshButtons();

            var tasks = new UniTask[_count];
            for (int i = 0; i < _count; i++) tasks[i] = _cards[i].PlayFlipAsync(ct);   // 세 장 동시에
            await UniTask.WhenAll(tasks);

            _flipping = false;
            RefreshButtons();
        }

        // ================= 입력 =================

        private void OnCardClicked(int index)
        {
            if (_flipping || _submitting) return;
            _picked = index;   // 다른 카드를 누르면 바로 바뀐다
            for (int i = 0; i < _count; i++)
            {
                _cards[i].SetSelected(i == index);
                _cards[i].SetDimmed(i != index);
            }
            RefreshButtons();

            // 단축키 선택을 [다음]으로 옮긴다 (누르지는 않는다. 다시 고르려면 방향키로 카드에 돌아간다)
            if (_nextButton != null && _nextButton.IsInteractable() && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(_nextButton.gameObject);
        }

        /// <summary>선택 해제. 보상을 받을 수 없거나 버리기 팝업에서 [다시 고르기]로 돌아왔을 때.</summary>
        private void ClearPick()
        {
            if (_submitting) return;
            _picked = -1;
            for (int i = 0; i < _count; i++)
            {
                _cards[i].SetSelected(false);
                _cards[i].SetDimmed(false);
            }
            RefreshButtons();
        }

        private void OnNext()
        {
            if (_picked < 0 || _submitting) return;
            if (_flow == null)
            {
                Utils.LogWarning("[RewardPopup] RewardFlow가 연결되지 않았습니다 (Init 호출 필요).");
                return;
            }

            _submitting = true;   // 연타 방지
            RefreshButtons();

            if (!_flow.TryChoose(_picked, out RewardError error))
            {
                Utils.LogWarning($"[RewardPopup] 보상을 받을 수 없음: {error}");
                _submitting = false;
                ClearPick();
            }
            // 성공하면 RewardClaimedEvent(→ 닫힘) 또는 RewardReplaceRequiredEvent(→ 버리기 팝업)가 온다
        }

        // ================= 주사위 / 유물 교체 =================

        private bool TryReplace(int slotIndex)
        {
            if (_flow == null) return false;
            if (_flow.TryReplaceSlot(slotIndex, out RewardError error)) return true;   // RewardClaimedEvent → 닫힘
            Utils.LogWarning($"[RewardPopup] 교체 실패: {error}");
            return false;
        }

        private bool TryReplaceItem(int slotIndex)
        {
            if (_flow == null) return false;
            if (_flow.TryReplaceItemSlot(slotIndex, out RewardError error)) return true;   // RewardClaimedEvent → 닫힘
            Utils.LogWarning($"[RewardPopup] 유물 교체 실패: {error}");
            return false;
        }

        private void OnReplaceCancelled()
        {
            _flow?.TryCancelReplace(out RewardError _);
            _submitting = false;
            ClearPick();   // 보상 선택으로 돌아가 다시 고르기
        }

        private void RefreshButtons()
        {
            // [다음]은 카드를 고른 뒤에만 (다시 고르려면 다른 카드를 누르면 된다)
            if (_nextButton != null) _nextButton.interactable = !_flipping && !_submitting && _picked >= 0;
            // 남은 횟수에 따른 잠금은 RewardRerollButton이 한다. 여기서는 연출 중에만 막는다
            if (_rerollGroup != null) _rerollGroup.interactable = !_flipping && !_submitting;
        }

        private Sprite IconFor(RewardOffer offer, RewardData reward)
        {
            if (offer.IsDice) return _diceIcons != null ? _diceIcons.Get(offer.diceId) : null;
            if (offer.IsItem && _itemIcons != null)
            {
                Sprite itemIcon = _itemIcons.Get(offer.itemId);
                if (itemIcon != null) return itemIcon;
            }
            if (reward == null || _typeIcons == null) return null;
            int t = (int)reward.type;
            return t >= 0 && t < _typeIcons.Length ? _typeIcons[t].Get(reward.grade) : null;
        }

#if UNITY_EDITOR
        // 인스펙터에서 각 칸에 종류 이름이 보이도록 (Element 0 → "Dice (비워 둠)")
        private void OnValidate()
        {
            if (_typeIcons == null) return;
            string[] names = System.Enum.GetNames(typeof(RewardType));
            for (int i = 0; i < _typeIcons.Length; i++)
                _typeIcons[i].label = i < names.Length ? (i == 0 ? names[i] + " (비워 둠)" : names[i]) : "(안 씀)";
        }
#endif
    }
}
