using Cysharp.Text;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.UI.Events;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 총합 공개 연출이 끝나면 뜨는 공격 / 회복 / 카운터 카드.
    /// - 버스트하면 카드가 나오지 않는다.
    /// - 카운터 카드에는 남은 사용 횟수를 표시하고, 쓸 수 없으면(횟수 없음, 상대 버스트, 아바돈 디버프) 비활성화한다.
    /// 남은 횟수는 전투 시작 때 RunState.CounterCount에서 읽고 매 턴 판정 결과로 갱신한다.
    /// </summary>
    public sealed class ActionCardsPanel : MonoBehaviour
    {
        [SerializeField] private GameObject _root;
        [SerializeField] private Button _attackCard;
        [SerializeField] private Button _healCard;
        [SerializeField] private Button _counterCard;
        [SerializeField] private TMP_Text _counterCountLabel;

        private bool _canAct, _canCounter;
        private int _counterLeft;

        private void Awake()
        {
            _attackCard.onClick.AddListener(() => Choose(BattleAction.Attack));
            _healCard.onClick.AddListener(() => Choose(BattleAction.Heal));
            _counterCard.onClick.AddListener(() => Choose(BattleAction.Counter));
            _root.SetActive(false);
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Subscribe<TotalsRevealedEvent>(OnTotalsRevealed);
            SystemEventBus.Subscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Subscribe<TurnResolvedEvent>(OnTurnResolved);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Unsubscribe<TotalsRevealedEvent>(OnTotalsRevealed);
            SystemEventBus.Unsubscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Unsubscribe<TurnResolvedEvent>(OnTurnResolved);
        }

        private void OnBattleStarted(in BattleStartedEvent e)
        {
            _counterLeft = Data.Run.HasRun ? Data.Run.Current.CounterCount : 0;
            _canAct = _canCounter = false;
            _root.SetActive(false);
        }

        private void OnTotalsRevealed(in TotalsRevealedEvent e)
        {
            _canAct = e.PlayerCanAct;
            _canCounter = e.PlayerCanCounter;
        }

        private void OnPhaseChanged(in BattlePhaseChangedEvent e)
        {
            if (e.Phase == BattlePhase.ChoosingAction && _canAct) Show();
            else _root.SetActive(false);
        }

        private void OnTurnResolved(in TurnResolvedEvent e) => _counterLeft = e.Result.Player.CounterLeftAfter;

        private void Show()
        {
            _attackCard.interactable = true;
            _healCard.interactable = true;
            _counterCard.interactable = _canCounter;
            _counterCountLabel.SetTextFormat("{0}", _counterLeft);
            _root.SetActive(true);
        }

        private void Choose(BattleAction action)
        {
            _root.SetActive(false);   // 중복 클릭 방지
            UIEventBus.Publish(new ActionPressedEvent(action));
        }
    }
}
