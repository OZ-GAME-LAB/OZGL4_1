using AI.MonsterEffect;
using Cysharp.Text;
using Data;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Run;
using DiceHero.UI.Common;
using TMPro;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 몬스터 공격력 표시. 몬스터 정보 줄(디버프 아이콘 아래)에 아이콘 + 숫자.
    ///  - 기본값: 전투 설정과 같은 식 EnemyStats.Atk(몬스터, 루프) → 루프 강화 포함.
    ///  - 중간 보스 보너스: 이번 턴에 공격하면 더해질 값을 합친 숫자를 노란색으로 "3" (기본 0 + 3).
    ///    보너스가 없는 턴에는 흰색 기본값으로 돌아온다.
    ///      턴 보너스 = 규칙의 GetTurnAttackBonus(턴 번호)가 값을 주면 그 값 (마족 주술사: 짝수 턴 +2),
    ///                  null이면 지난 판정의 NextTurnAttackBonus (마족 재생술사: 회복한 다음 턴 +3)
    ///                  → BattleFlow.StartTurn과 같은 규칙
    ///      조건 보너스 = 규칙의 GetAttackBonus (마족 돌격대장: 체력 50% 미만이면 +2)
    ///      마족 추격자(후공일 때 +2)는 선후공이 정해진 뒤에야 알 수 있어 미리 표시하지 않는다.
    ///    판정 직후가 아니라 다음 턴 굴림 단계가 시작될 때 바꾼다 (결과 연출 중에 숫자가 먼저 바뀌지 않게).
    ///  - 파괴 주사위: 다음 공격에 더해질 양도 합쳐서 노란색으로 (총합 공개 때부터 공격할 때까지).
    ///  - 상점 노드에서는 숨긴다.
    /// 마우스를 올리면 툴팁: "공격력 2" / 보너스가 있으면 "[강화] 이번 턴 공격 +3" 줄 추가.
    /// (중간 보스 특성 설명은 EnemyInfoView의 특성 아이콘 툴팁이 맡는다)
    /// 작성자: RMS
    /// </summary>

    public sealed class MonsterAttackView : MonoBehaviour
    {
        [SerializeField] private GameObject _root;
        [SerializeField] private TMP_Text _label;
        [Tooltip("마우스를 올리면 설명 (아이콘에 붙인 TooltipTarget, 선택)")]
        [SerializeField] private TooltipTarget _tooltip;

        [Header("보너스 강조")]
        [SerializeField] private Color _bonusColor = new Color(1f, 0.85f, 0.2f);
        [SerializeField, Min(0.05f)] private float _punchSeconds = 0.3f;

        private int _baseAtk;
        private int _bonus;           // 지금 표시 중인 보너스
        private int _diceBonus;       // 파괴 주사위로 다음 공격에 더해질 양
        private int _nextTurnBonus;   // 지난 판정에서 받은 "다음 턴 강화" (재생술사)
        private int _condBonus;       // 지난 판정 뒤 체력 기준 조건 보너스 (돌격대장)
        private IMonsterEffect _rule;
        private string _bonusHex;

        private void Awake()
        {
            _bonusHex = ColorUtility.ToHtmlStringRGB(_bonusColor);
            if (_tooltip != null) _tooltip.TextProvider = BuildTooltip;
            _root.SetActive(false);
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<TurnResolvedEvent>(OnTurnResolved);
            SystemEventBus.Subscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            UIEventBus.Subscribe<DiceBoostChangedEvent>(OnDiceBoostChanged);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<TurnResolvedEvent>(OnTurnResolved);
            SystemEventBus.Unsubscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            UIEventBus.Unsubscribe<DiceBoostChangedEvent>(OnDiceBoostChanged);
        }

        // ================= 이벤트 =================

        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            NodeEncounter enc = e.Encounter;
            MonsterData monster = enc.IsBattle ? enc.Monster : null;
            if (monster == null)
            {
                _root.SetActive(false);
                return;
            }

            _baseAtk = EnemyStats.Atk(monster, enc.LoopIndex);
            _rule = MonsterEffectRegistry.Get(monster.id);
            _bonus = _nextTurnBonus = _condBonus = _diceBonus = 0;
            _root.SetActive(true);
            Refresh(punch: false);
        }

        private void OnTurnResolved(in TurnResolvedEvent e)
        {
            if (_rule == null) return;
            SideResult enemy = e.Result.Enemy;
            if (enemy.HpAfter <= 0) { _nextTurnBonus = _condBonus = 0; return; }

            // 둘 다 공격 행동에만 붙는다
            _nextTurnBonus = enemy.NextTurnAttackBonus;
            _condBonus = _rule.GetAttackBonus(BattleAction.Attack, enemy.HpAfter, enemy.MaxHp);
        }

        private void OnPhaseChanged(in BattlePhaseChangedEvent e)
        {
            if (e.Phase != BattlePhase.Rolling || _rule == null) return;

            // BattleFlow.StartTurn과 같은 규칙: 턴 보너스가 값을 주면 그 값, null이면 지난 판정의 다음 턴 강화
            int? turnBonus = _rule.GetTurnAttackBonus(e.TurnIndex);
            int bonus = (turnBonus ?? _nextTurnBonus) + _condBonus;
            if (bonus == _bonus) return;

            _bonus = bonus;
            Refresh(punch: bonus > 0);
        }

        private void OnDiceBoostChanged(in DiceBoostChangedEvent e)
        {
            if (e.IsPlayer || e.Attack == _diceBonus) return;
            bool up = e.Attack > _diceBonus;
            _diceBonus = e.Attack;
            Refresh(punch: up);
        }

        // ================= 표시 =================

        private void Refresh(bool punch)
        {
            int bonus = _bonus + _diceBonus;
            if (bonus > 0) _label.SetTextFormat("<color=#{0}>{1}</color>", _bonusHex, _baseAtk + bonus);
            else _label.SetTextFormat("{0}", _baseAtk);

            if (!punch) return;
            Transform t = _label.transform;
            t.DOKill(true);
            t.DOPunchScale(Vector3.one * 0.3f, _punchSeconds).SetUpdate(true).SetLink(gameObject);
        }

        private string BuildTooltip()
        {
            int bonus = Mathf.Max(0, _bonus);
            string text = ZString.Format("공격력 {0}", _baseAtk + bonus + _diceBonus);
            if (bonus > 0) text = ZString.Format("{0}\n[강화] 이번 턴 공격 +{1} (기본 {2})", text, bonus, _baseAtk);
            if (_diceBonus > 0) text = ZString.Format("{0}\n[파괴 주사위] 다음 공격 +{1}", text, _diceBonus);
            return text;
        }
    }
}
