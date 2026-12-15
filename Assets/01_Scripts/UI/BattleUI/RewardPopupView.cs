using System.Threading;
using Core;
using Cysharp.Threading.Tasks;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Reward;
using DiceHero.UI.Common;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 보상 화면 (UI 가이드 "보상 화면").
    ///  1) RewardOffersGeneratedEvent → 카드 최대 3장 표시, 동시에 뒤집기
    ///  2) 카드 클릭 = 후보 고르기 → [선택] = 고른 카드 강조 + 나머지 어둡게, [넘어가기] 켜짐
    ///  3) [돌아가기] = 선택 취소, 다시 고르기
    ///  4) [넘어가기] = RewardFlow.TryChoose로 확정 → RewardClaimedEvent → 화면 닫힘 (다음 노드 진행은 흐름 관리 코드)
    /// 슬롯이 꽉 찬 주사위 보상(교체)은 아직 화면이 없어서, 지금은 취소하고 다시 고르게 한다.
    /// 이 스크립트는 항상 켜져 있는 Reward_Popup에 붙이고, 보이는 부분은 _root로 켜고 끈다.
    /// 작성자: RMS
    /// </summary>
    public sealed class RewardPopupView : MonoBehaviour
    {
        [SerializeField] private GameObject _root;
        [SerializeField] private RewardCardView[] _cards;   // 3장

        [Header("버튼")]
        [SerializeField] private Button _selectButton;   // [선택]
        [SerializeField] private Button _backButton;     // [돌아가기]
        [SerializeField] private Button _skipButton;     // [넘어가기]

        [Header("아이콘")]
        [SerializeField] private DiceIconLibrary _diceIcons;
        [Tooltip("RewardType 순서: Dice, SlotUp, AtkUp, MaxHpUp, Gold, CounterUp, Heal")]
        [SerializeField] private Sprite[] _typeIcons = new Sprite[7];

        private RewardFlow _flow;
        private int _count;
        private int _picked = -1;
        private bool _confirmed;
        private bool _flipping;

        /// <summary>보상 흐름(RewardFlow)을 가진 쪽(흐름 관리 코드)이 넘겨 준다.</summary>
        public void Init(RewardFlow flow) => _flow = flow;

        private void Awake()
        {
            for (int i = 0; i < _cards.Length; i++) _cards[i].Init(i, OnCardClicked);
            _selectButton.onClick.AddListener(OnSelect);
            _backButton.onClick.AddListener(OnBack);
            _skipButton.onClick.AddListener(OnSkip);
            _root.SetActive(false);
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<RewardOffersGeneratedEvent>(OnOffers);
            SystemEventBus.Subscribe<RewardReplaceRequiredEvent>(OnReplaceRequired);
            SystemEventBus.Subscribe<RewardClaimedEvent>(OnClaimed);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<RewardOffersGeneratedEvent>(OnOffers);
            SystemEventBus.Unsubscribe<RewardReplaceRequiredEvent>(OnReplaceRequired);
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
                bool available = offer.IsDice || (reward != null && run != null && RewardRoller.IsUseful(reward, run));
                _cards[i].Bind(reward, IconFor(offer, reward), available);
            }

            _picked = -1;
            _confirmed = false;
            _root.SetActive(true);
            FlipAllAsync().Forget();
        }

        private void OnReplaceRequired(in RewardReplaceRequiredEvent e)
        {
            // TODO: 슬롯 교체 화면(Discard_Confirm). 지금은 취소하고 다른 보상을 고르게 한다.
            Utils.LogWarning("[RewardPopup] 주사위 슬롯이 꽉 찼습니다. 교체 화면이 아직 없어 선택을 취소합니다.");
            _flow?.TryCancelReplace(out RewardError _);
            OnBack();
        }

        private void OnClaimed(in RewardClaimedEvent e)
        {
            _root.SetActive(false);
            _picked = -1;
            _confirmed = false;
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
            if (_flipping || _confirmed) return;
            _picked = index;
            for (int i = 0; i < _count; i++) _cards[i].SetSelected(i == index);
            RefreshButtons();
        }

        private void OnSelect()
        {
            if (_picked < 0) return;
            _confirmed = true;
            for (int i = 0; i < _count; i++)
            {
                _cards[i].SetDimmed(i != _picked);
                _cards[i].SetInteractable(false);
            }
            RefreshButtons();
        }

        private void OnBack()
        {
            _confirmed = false;
            _picked = -1;
            for (int i = 0; i < _count; i++)
            {
                _cards[i].SetSelected(false);
                _cards[i].SetDimmed(false);
                _cards[i].SetInteractable(true);
            }
            RefreshButtons();
        }

        private void OnSkip()
        {
            if (!_confirmed || _picked < 0) return;
            if (_flow == null)
            {
                Utils.LogWarning("[RewardPopup] RewardFlow가 연결되지 않았습니다 (Init 호출 필요).");
                return;
            }

            if (!_flow.TryChoose(_picked, out RewardError error))
            {
                Utils.LogWarning($"[RewardPopup] 보상을 받을 수 없음: {error}");
                OnBack();
            }
            // 성공하면 RewardClaimedEvent(→ 닫힘) 또는 RewardReplaceRequiredEvent가 온다
        }

        private void RefreshButtons()
        {
            _selectButton.interactable = !_flipping && !_confirmed && _picked >= 0;
            _backButton.interactable = _confirmed;
            _skipButton.interactable = _confirmed;   // 가이드: [넘어가기]는 보상을 고른 뒤에만
        }

        private Sprite IconFor(RewardOffer offer, RewardData reward)
        {
            if (offer.IsDice) return _diceIcons != null ? _diceIcons.Get(offer.diceId) : null;
            if (reward == null || _typeIcons == null) return null;
            int t = (int)reward.type;
            return t >= 0 && t < _typeIcons.Length ? _typeIcons[t] : null;
        }
    }
}