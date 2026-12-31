using Cysharp.Text;
using Data;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.UI.Events;
using TMPro;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 전투 화면의 숫자 표시: 최대 체력·공격력·골드(상단 왼쪽), 라운드(상단 오른쪽), HP 바, 목표 숫자, 누적 콤보.
    /// 값은 전부 시스템 이벤트로 받는다. 씬이 열릴 때는 Data.Run.Current에서 한 번 읽어 초기화한다.
    /// 상단 오른쪽은 루프 번호("LOOP 01"). 노드 단위 진행은 Node_Progress 아이콘이 보여 준다.
    /// 마몬(공격력 감소 디버프)과 싸우는 동안 공격력은 줄어든 값을 빨간색으로 보여 준다 (RMS).
    /// 파괴 주사위로 다음 공격이 강해지면 그만큼 더한 값을 노란색으로 보여 준다 (RMS).
    /// 희생 주사위의 피해는 굴리는 순간 바로 깎이지만, HP 바는 데미지 숫자가 뜰 때 줄어든다. 몬스터는 총합 공개 때 (RMS).
    /// 판정이 나면 HP가 한꺼번에 바뀌지만, HP 바는 결과 연출에서 실제로 맞거나 회복하는 순간에 하나씩 바뀐다 (RMS).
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

        [Header("공격력 강화 (파괴 주사위)")]
        [SerializeField] private Color _attackUpColor = new Color(1f, 0.85f, 0.2f);

        private int _attackBoost;       // 다음 공격에 더해질 양 (파괴 주사위)
        private int _attack;            // 디버프 적용 전 공격력
        private int _attackPenalty;     // 이번 전투에서 깎이는 양 (없으면 0)
        private Color _attackColor;     // 프리팹에 정해 둔 원래 글자색

        private bool _playerHpShown, _enemyHpShown;   // 전투 시작 후 첫 HP는 바로 채우고, 이후부터 천천히 줄어든다

        // 결과 연출 중의 HP 바 (RMS)
        private BattlePhase _phase;
        private bool _holdHp;                         // 연출 중: HP 이벤트를 바로 그리지 않고 기다린다
        private int _playerHpNow, _playerHpMax;       // 지금 화면에 보이는 값
        private int _enemyHpNow, _enemyHpMax;
        private int _playerHpFinal, _enemyHpFinal;    // 판정이 끝난 실제 값

        private void Awake() => _attackColor = _attackLabel.color;

        private void OnEnable()
        {
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<BattleEndedEvent>(OnBattleEnded);
            SystemEventBus.Subscribe<TargetNumberChangedEvent>(OnTargetChanged);
            SystemEventBus.Subscribe<BattleStartedEvent>(OnBattleStarted);
            SystemEventBus.Subscribe<HpChangedEvent>(OnHpChanged);
            SystemEventBus.Subscribe<TurnResolvedEvent>(OnTurnResolved);
            SystemEventBus.Subscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            UIEventBus.Subscribe<DamageTextRequestedEvent>(OnDamageText);
            UIEventBus.Subscribe<DiceBoostChangedEvent>(OnDiceBoostChanged);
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
            SystemEventBus.Unsubscribe<TurnResolvedEvent>(OnTurnResolved);
            SystemEventBus.Unsubscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            UIEventBus.Unsubscribe<DamageTextRequestedEvent>(OnDamageText);
            UIEventBus.Unsubscribe<DiceBoostChangedEvent>(OnDiceBoostChanged);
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
            _holdHp = false;
            _phase = BattlePhase.Idle;
            _targetLabel.SetTextFormat("{0}", e.TargetNumber);
        }

        // ================= HP 바 =================

        private void OnHpChanged(in HpChangedEvent e)
        {
            if (e.IsPlayer) { _playerHpFinal = e.Current; _playerHpMax = e.Max; }
            else { _enemyHpFinal = e.Current; _enemyHpMax = e.Max; }
            if (_holdHp) return;

            // 굴리는 단계에서 줄어든 체력(희생 주사위)은 데미지 숫자가 뜰 때 OnDamageText에서 줄인다
            bool shown = e.IsPlayer ? _playerHpShown : _enemyHpShown;
            if (_phase == BattlePhase.Rolling && shown && e.Current < (e.IsPlayer ? _playerHpNow : _enemyHpNow)) return;
            ShowHp(e.IsPlayer, e.Current);
        }

        // 판정 직후 HP 이벤트보다 먼저 온다 → 연출이 끝날 때까지 HP 바를 붙잡아 둔다
        private void OnTurnResolved(in TurnResolvedEvent e) => _holdHp = true;

        // 맞거나 회복하는 순간: 그만큼만 움직인다
        private void OnDamageText(in DamageTextRequestedEvent e)
        {
            int now = e.TargetIsPlayer ? _playerHpNow : _enemyHpNow;
            if (!_holdHp && now == (e.TargetIsPlayer ? _playerHpFinal : _enemyHpFinal)) return;   // 이미 실제 값이다
            int max = e.TargetIsPlayer ? _playerHpMax : _enemyHpMax;
            ShowHp(e.TargetIsPlayer, Mathf.Clamp(now + (e.IsHeal ? e.Amount : -e.Amount), 0, max));
        }

        // 연출이 끝나 다음 단계로 넘어가면 실제 값으로 맞춘다
        private void OnPhaseChanged(in BattlePhaseChangedEvent e)
        {
            BattlePhase before = _phase;
            _phase = e.Phase;
            if (e.Phase == BattlePhase.Resolving || e.Phase == BattlePhase.Revealing) return;   // 연출 중
            _holdHp = false;
            if (e.Phase == BattlePhase.Ended && before == BattlePhase.Rolling) return;   // 희생 피해로 쓰러짐: 데미지 숫자가 곧 뜬다
            if (_playerHpNow != _playerHpFinal) ShowHp(true, _playerHpFinal);
            if (_enemyHpNow != _enemyHpFinal) ShowHp(false, _enemyHpFinal);
        }

        private void ShowHp(bool isPlayer, int hp)
        {
            if (isPlayer) { _playerHpNow = hp; _playerHp.Set(hp, _playerHpMax, !_playerHpShown); _playerHpShown = true; }
            else { _enemyHpNow = hp; _enemyHp.Set(hp, _enemyHpMax, !_enemyHpShown); _enemyHpShown = true; }
        }

        private void OnDiceBoostChanged(in DiceBoostChangedEvent e)
        {
            if (!e.IsPlayer || e.Attack == _attackBoost) return;
            bool up = e.Attack > _attackBoost;
            _attackBoost = e.Attack;
            SetAttack(_attack);
            if (!up) return;
            _attackLabel.transform.DOKill(true);
            _attackLabel.transform.DOPunchScale(Vector3.one * 0.5f, 0.35f).SetUpdate(true).SetLink(gameObject);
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
            _attackLabel.SetTextFormat("{0}", attack - PlayerAttackPenalty.Applied(attack, _attackPenalty) + _attackBoost);
            _attackLabel.color = _attackBoost > 0 ? _attackUpColor : _attackPenalty > 0 ? _attackDownColor : _attackColor;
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