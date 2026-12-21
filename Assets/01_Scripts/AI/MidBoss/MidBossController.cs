using Core;
using DiceHero.GameSystem.Battle;

namespace AI.MidBoss
{
    /// <summary>실제 전투의 중간 보스 상태 로그만 관리한다. 효과 계산과 AI 시뮬레이션에서는 호출하지 않는다.</summary>
    public sealed class MidBossController
    {
        private IMidBoss _rule;
        private bool _active;

        public void Begin(DiceHero.GameSystem.Battle.EnemyBattleData enemy)
        {
            _rule = enemy.AttackModifier;
            _active = _rule != null && _rule.IsEffectActive(enemy.MaxHp, enemy.MaxHp);
            if (_rule == null) return;
            Utils.Log($"<color=#67D5FF>[중간 보스] {_rule.Name} · 기본 공격력 {enemy.Attack} · 효과 {_rule.EffectName} · 상태 {(_active ? "조건 충족" : "비활성")}</color>");
        }

        public void BeginTurn(int turnIndex, int attackBonus)
        {
            if (_rule == null || _rule.EffectKind != MidBossEffectKind.PeriodicAttack) return;
            _active = attackBonus > 0;
            if (_active)
                Utils.Log($"<color=#C792EA>[{_rule.EffectName} 발동] {_rule.Name} · {turnIndex}턴 공격력 +{attackBonus} · 이번 턴만 적용</color>");
            else if (turnIndex < int.MaxValue)
            {
                int nextBonus = _rule.GetTurnAttackBonus(turnIndex + 1) ?? 0;
                if (nextBonus > 0)
                    Utils.Log($"<color=#67D5FF>[{_rule.EffectName} 예고] 다음 {turnIndex + 1}턴 공격력 +{nextBonus}</color>");
            }
        }

        public void OnTurnResolved(in TurnInput input, in TurnResult result)
        {
            if (_rule == null) return;
            switch (_rule.EffectKind)
            {
                case MidBossEffectKind.IncomingDamage: LogDamageEffect(in result); return;
                case MidBossEffectKind.NextTurnAttack: LogTurnEffect(in input, in result); return;
                case MidBossEffectKind.PeriodicAttack: LogPeriodicEffect(in input, in result); return;
                case MidBossEffectKind.FollowUpAttack: LogFollowUpEffect(in input, in result); return;
                case MidBossEffectKind.AttackRecovery: LogAttackRecovery(in result); return;
            }
            int actionHp = input.Enemy.Hp;
            if (result.PlayerActedFirst && result.Player.Acted && result.Player.Action == BattleAction.Attack)
                actionHp -= result.Player.DamageDealt;

            Observe(actionHp, input.Enemy.MaxHp, "행동 직전");
            int bonus = _rule.GetAttackBonus(result.Enemy.Action, actionHp, input.Enemy.MaxHp);
            if (result.Enemy.Acted && result.Enemy.Action == BattleAction.Attack && bonus != 0)
            {
                Utils.Log($"<color=#FFAA55>[{_rule.EffectName} 적용] {_rule.Name} · HP {actionHp}/{input.Enemy.MaxHp} · 공격력 {input.Enemy.Attack} → {input.Enemy.Attack + bonus} · 위력 {result.Enemy.Power} · 차단 {(result.Enemy.WasBlocked ? "예" : "아니오")}</color>");
            }
            else if (_active && result.Enemy.Acted)
            {
                string action = result.Enemy.Action switch
                {
                    BattleAction.Attack => "공격",
                    BattleAction.Heal => "힐",
                    BattleAction.Counter => "카운터",
                    _ => "없음"
                };
                Utils.Log($"<color=#FFD166>[{_rule.EffectName} 대기] {_rule.Name} · 행동 {action} · 이번 행동 강화 없음</color>");
            }
            Observe(result.Enemy.HpAfter, input.Enemy.MaxHp, "턴 결과");
        }

        public void End()
        {
            _rule = null;
            _active = false;
        }

        private void LogAttackRecovery(in TurnResult result)
        {
            if (!result.Enemy.Acted || result.Enemy.Action != BattleAction.Attack)
            {
                Utils.Log($"<color=#FFD166>[{_rule.EffectName} 미적용] 공격 미실행 · 행동 {result.Enemy.Action} · 판정 {result.Enemy.Outcome}</color>");
                return;
            }
            if (result.Enemy.WasBlocked || result.Enemy.DamageDealt <= 0)
            {
                Utils.Log($"<color=#FFD166>[{_rule.EffectName} 미적용] 실제 피해 없음 · 차단 {(result.Enemy.WasBlocked ? "예" : "아니오")}</color>");
                return;
            }
            Utils.Log($"<color=#8DE5A1>[{_rule.EffectName} 적용] {_rule.Name} · 실제 피해 {result.Enemy.DamageDealt} · 공격 직후 회복 {result.Enemy.HealedAmount} · 최대 2 · 턴 종료 HP {result.Enemy.HpAfter}/{result.Enemy.MaxHp}</color>");
        }

        private void LogPeriodicEffect(in TurnInput input, in TurnResult result)
        {
            int bonus = input.Enemy.AttackBonus;
            if (bonus <= 0) return;
            if (result.Enemy.Acted && result.Enemy.Action == BattleAction.Attack)
                Utils.Log($"<color=#FFAA55>[{_rule.EffectName} 적용] {_rule.Name} · 공격력 {input.Enemy.Attack} → {input.Enemy.Attack + bonus} · 위력 {result.Enemy.Power} · 실제 피해 {result.Enemy.DamageDealt} · 차단 {(result.Enemy.WasBlocked ? "예" : "아니오")}</color>");
            else
                Utils.Log($"<color=#FFD166>[{_rule.EffectName} 미사용] 공격이 실행되지 않아 강화 피해 없음</color>");
            Utils.Log($"<color=#8DE5A1>[{_rule.EffectName} 종료] 이번 턴 공격력 +{bonus} 종료</color>");
            _active = false;
        }

        private void LogTurnEffect(in TurnInput input, in TurnResult result)
        {
            int bonus = input.Enemy.AttackBonus;
            if (bonus > 0)
            {
                if (result.Enemy.Acted && result.Enemy.Action == BattleAction.Attack)
                    Utils.Log($"<color=#FFAA55>[{_rule.EffectName} 적용] {_rule.Name} · 공격력 {input.Enemy.Attack} → {input.Enemy.Attack + bonus} · 위력 {result.Enemy.Power} · 차단 {(result.Enemy.WasBlocked ? "예" : "아니오")}</color>");
                Utils.Log($"<color=#8DE5A1>[{_rule.EffectName} 종료] 이번 턴 공격력 +{bonus} 종료</color>");
            }
            if (result.Enemy.NextTurnAttackBonus > 0)
                Utils.Log($"<color=#67D5FF>[{_rule.EffectName} 준비] {_rule.Name} · 다음 턴 공격력 +{result.Enemy.NextTurnAttackBonus} · 중첩 없음</color>");
            _active = result.Enemy.NextTurnAttackBonus > 0;
        }

        private void LogDamageEffect(in TurnResult result)
        {
            if (!result.Player.Acted || result.Player.Action != BattleAction.Attack) return;
            if (result.Player.WasBlocked)
                Utils.Log($"<color=#FFD166>[{_rule.EffectName} 미적용] 카운터가 공격을 차단했습니다.</color>");
            else if (result.Player.EffectReversed || result.Player.EffectReduced)
                Utils.Log($"<color=#FFD166>[{_rule.EffectName} 미적용] 기존 적 특성이 우선 처리되었습니다.</color>");
            else if (result.Player.Outcome == RollOutcome.Blackjack)
                Utils.Log($"<color=#FFAA55>[{_rule.EffectName} 관통] 블랙잭 · 피해 감소 없음 · 실제 피해 {result.Player.DamageDealt}</color>");
            else if (result.Enemy.DamagePrevented > 0)
                Utils.Log($"<color=#67D5FF>[{_rule.EffectName} 적용] {_rule.Name} · 위력 {result.Player.Power} → {result.Player.Power - result.Enemy.DamagePrevented} · 감소 {result.Enemy.DamagePrevented} · 실제 피해 {result.Player.DamageDealt}</color>");
            else
                Utils.Log($"<color=#67D5FF>[{_rule.EffectName} 유지] 추가 감소 없음 · 위력 {result.Player.Power} · 실제 피해 {result.Player.DamageDealt}</color>");
        }

        private void LogFollowUpEffect(in TurnInput input, in TurnResult result)
        {
            if (!result.Enemy.Acted || result.Enemy.Action != BattleAction.Attack)
            {
                Utils.Log($"<color=#FFD166>[{_rule.EffectName} 미적용] 공격 미실행 · 행동 {result.Enemy.Action} · 판정 {result.Enemy.Outcome}</color>");
                return;
            }
            if (!result.PlayerActedFirst)
            {
                Utils.Log($"<color=#67D5FF>[{_rule.EffectName} 미적용] 적 선공 · 공격력 추가 없음 · 위력 {result.Enemy.Power}</color>");
                return;
            }
            int attack = input.Enemy.Attack + input.Enemy.AttackBonus;
            Utils.Log($"<color=#FFAA55>[{_rule.EffectName} 적용] {_rule.Name} · 적 후공 · 공격력 {attack} → {attack + 2} · 위력 {result.Enemy.Power} · 실제 피해 {result.Enemy.DamageDealt} · 차단 {(result.Enemy.WasBlocked ? "예" : "아니오")}</color>");
        }

        private void Observe(int hp, int maxHp, string timing)
        {
            bool active = _rule.IsEffectActive(hp, maxHp);
            if (active == _active) return;
            _active = active;
            string state = active ? "조건 충족" : "해제";
            Utils.Log($"<color={(active ? "#FFAA55" : "#8DE5A1")}>[{_rule.EffectName} {state}] {_rule.Name} · {timing} HP {hp}/{maxHp}</color>");
        }
    }
}