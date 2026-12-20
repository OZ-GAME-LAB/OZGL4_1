using AI.MidBoss;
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
    ///  - 중간 보스 보너스: 다음 턴에 공격하면 더해질 값을 숫자 옆에 강조 "2 (+3)".
    ///      트롤 = 판정 결과의 NextTurnAttackBonus (회복한 다음 턴 +3)
    ///      오우거 = 규칙의 GetAttackBonus (체력 50% 미만이면 +2)
    ///    판정 직후가 아니라 다음 턴 굴림 단계가 시작될 때 바꾼다 (결과 연출 중에 숫자가 먼저 바뀌지 않게).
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
        private int _bonus;          // 지금 표시 중인 보너스
        private int _pendingBonus;   // 다음 턴 굴림 단계에서 표시할 보너스
        private IMidBoss _rule;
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
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<TurnResolvedEvent>(OnTurnResolved);
            SystemEventBus.Unsubscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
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
            _rule = MidBossRegistry.Get(monster.id);
            _bonus = _pendingBonus = 0;
            _root.SetActive(true);
            Refresh(punch: false);
        }

        private void OnTurnResolved(in TurnResolvedEvent e)
        {
            if (_rule == null) return;
            SideResult enemy = e.Result.Enemy;
            if (enemy.HpAfter <= 0) { _pendingBonus = 0; return; }

            // 다음 턴에 "공격"하면 더해질 값 (둘 다 공격 행동에만 붙는다)
            _pendingBonus = enemy.NextTurnAttackBonus
                          + _rule.GetAttackBonus(BattleAction.Attack, enemy.HpAfter, enemy.MaxHp);
        }

        private void OnPhaseChanged(in BattlePhaseChangedEvent e)
        {
            if (e.Phase != BattlePhase.Rolling || _pendingBonus == _bonus) return;
            _bonus = _pendingBonus;
            Refresh(punch: true);
        }

        // ================= 표시 =================

        private void Refresh(bool punch)
        {
            if (_bonus > 0) _label.SetTextFormat("{0} <color=#{1}>(+{2})</color>", _baseAtk, _bonusHex, _bonus);
            else _label.SetTextFormat("{0}", _baseAtk);

            if (!punch) return;
            Transform t = _label.transform;
            t.DOKill(true);
            t.DOPunchScale(Vector3.one * 0.3f, _punchSeconds).SetUpdate(true).SetLink(gameObject);
        }

        private string BuildTooltip()
        {
            if (_bonus <= 0 || _rule == null) return ZString.Format("공격력 {0}", _baseAtk);
            return ZString.Format("공격력 {0}\n[강화] 이번 턴 공격 +{1}", _baseAtk, _bonus);
        }
    }
}
