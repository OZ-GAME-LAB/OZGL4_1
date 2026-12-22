using Cysharp.Text;
using Data;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using TMPro;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 전투 화면의 숫자 표시: 최대 체력·공격력·골드(상단 왼쪽), 라운드(상단 오른쪽), HP 바, 목표 숫자, 누적 콤보.
    /// 값은 전부 시스템 이벤트로 받는다. 씬이 열릴 때는 Data.Run.Current에서 한 번 읽어 초기화한다.
    /// 상단 오른쪽은 루프 번호("LOOP 01"). 노드 단위 진행은 Node_Progress 아이콘이 보여 준다.
    /// 마몬(공격력 감소 디버프)과 싸우는 동안 공격력은 줄어든 값을 빨간색으로 보여 준다 (RMS).
    /// </summary>
    public sealed class BattleHud : MonoBehaviour
    {
        [Header("HP")]
        [SerializeField] private HpBarView _playerHp;
        [SerializeField] private HpBarView _enemyHp;

        [Header("상단")]
        [SerializeField] private TMP_Text _maxHpLabel;
        [SerializeField] private TMP_Text _attackLabel;
        [SerializeField] private TMP_Text _goldLabel;
        [SerializeField] private TMP_Text _roundLabel;

        [Header("중앙 / 하단")]
        [SerializeField] private TMP_Text _targetLabel;
        [SerializeField] private TMP_Text _comboLabel;   // 콤보 숫자만 (Number_Text)

        [Header("공격력 감소 디버프 (마몬)")]
        [SerializeField] private Color _attackDownColor = new Color(1f, 0.3f, 0.3f);

        private int _attack;            // 디버프 적용 전 공격력
        private int _attackPenalty;     // 이번 전투에서 깎이는 양 (없으면 0)
        private Color _attackColor;     // 프리팹에 정해 둔 원래 글자색

        private bool _playerHpShown, _enemyHpShown;   // 전투 시작 후 첫 HP는 바로 채우고, 이후부터 천천히 줄어든다

        private void Awake() => _attackColor = _attackLabel.color;

        private void OnEnable()
        {
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<BattleEndedEvent>(OnBattleEnded);
            SystemEventBus.Subscribe<TargetNumberChangedEvent>(OnTargetChanged);
            SystemEventBus.Subscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Subscribe<HpChangedEvent>(OnHpChanged);
            SystemEventBus.Subscribe<PlayerStatsChangedEvent>(OnStatsChanged);
            SystemEventBus.Subscribe<GoldChangedEvent>(OnGoldChanged);
            SystemEventBus.Subscribe<ComboChangedEvent>(OnComboChanged);
            SystemEventBus.Subscribe<LoopStartedEvent>(OnLoopStarted);
            RefreshFromRun();
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<BattleEndedEvent>(OnBattleEnded);
            SystemEventBus.Unsubscribe<TargetNumberChangedEvent>(OnTargetChanged);
            SystemEventBus.Unsubscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Unsubscribe<HpChangedEvent>(OnHpChanged);
            SystemEventBus.Unsubscribe<PlayerStatsChangedEvent>(OnStatsChanged);
            SystemEventBus.Unsubscribe<GoldChangedEvent>(OnGoldChanged);
            SystemEventBus.Unsubscribe<ComboChangedEvent>(OnComboChanged);
            SystemEventBus.Unsubscribe<LoopStartedEvent>(OnLoopStarted);
        }


        private void OnTargetChanged(in TargetNumberChangedEvent e) => _targetLabel.SetTextFormat("{0}", e.TargetNumber);
        private void RefreshFromRun()
        {
            if (!Data.Run.HasRun) return;
            RunState run = Data.Run.Current;
            _maxHpLabel.SetTextFormat("{0}", run.MaxHp);
            SetAttack(run.Atk);
            _goldLabel.SetTextFormat("{0}", run.Gold);
            _comboLabel.SetTextFormat("{0}", run.Combo);   // "COMBO" 글자는 옆의 Combo_Text가 따로 표시
            _roundLabel.SetTextFormat("LOOP {0:00}", run.Loop);
        }

        private void OnBattleStarted(in BattleStartedEvent e)
        {
            _playerHpShown = _enemyHpShown = false;
            _targetLabel.SetTextFormat("{0}", e.TargetNumber);
        }

        private void OnHpChanged(in HpChangedEvent e)
        {
            if (e.IsPlayer) { _playerHp.Set(e.Current, e.Max, !_playerHpShown); _playerHpShown = true; }
            else { _enemyHp.Set(e.Current, e.Max, !_enemyHpShown); _enemyHpShown = true; }
        }

        private void OnStatsChanged(in PlayerStatsChangedEvent e)
        {
            _maxHpLabel.SetTextFormat("{0}", e.MaxHp);
            SetAttack(e.Attack);
        }

        // ================= 공격력 (마몬 디버프 반영, RMS) =================

        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            _attackPenalty = PlayerAttackPenalty.From(e.Encounter);
            SetAttack(Data.Run.HasRun ? Data.Run.Current.Atk : _attack);
        }

        // 전투가 끝나면 보상 화면부터는 원래 공격력으로
        private void OnBattleEnded(in BattleEndedEvent e)
        {
            _attackPenalty = 0;
            SetAttack(_attack);
        }

        private void SetAttack(int attack)
        {
            _attack = attack;
            _attackLabel.SetTextFormat("{0}", attack - PlayerAttackPenalty.Applied(attack, _attackPenalty));
            _attackLabel.color = _attackPenalty > 0 ? _attackDownColor : _attackColor;
        }

        private void OnGoldChanged(in GoldChangedEvent e) => _goldLabel.SetTextFormat("{0}", e.Total);

        private void OnComboChanged(in ComboChangedEvent e)
        {
            _comboLabel.SetTextFormat("{0}", e.Count);
            _comboLabel.transform.DOKill(true);
            _comboLabel.transform.DOPunchScale(Vector3.one * 0.3f, 0.3f).SetLink(gameObject);   // 누적 콤보 강조
        }

        private void OnLoopStarted(in LoopStartedEvent e) => _roundLabel.SetTextFormat("LOOP {0:00}", e.LoopIndex);
    }
}