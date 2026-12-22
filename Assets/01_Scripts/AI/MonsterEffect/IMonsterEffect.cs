using DiceHero.GameSystem.Battle;

namespace AI.MonsterEffect
{
    /// <summary>중간 보스의 불변 규칙. 실제 전투와 AI가 공유하므로 HP·공격력·효과 상태를 저장하거나 변경하지 않는다.</summary>
    public interface IMonsterEffect
    {
        string Name { get; }
        string EffectName { get; }
        MonsterActionProfile ActionProfile { get; }
        MonsterEffectKind EffectKind { get; }
        bool IsEffectActive(int hp, int maxHp);

        /// <summary>공격력 추가량 계산. 실제 전투와 AI 가상 계산이 함께 사용하므로 상태를 변경하지 않는다.</summary>
        int GetAttackBonus(BattleAction action, int hp, int maxHp);

        /// <summary>해당 턴 강화량. null이면 이전 턴 결과에서 받은 강화량을 유지한다.</summary>
        int? GetTurnAttackBonus(int turnIndex);

        /// <summary>플레이어의 직접 공격 피해를 보정한다. 실제 피해 적용 전에 호출하며 상태는 변경하지 않는다.</summary>
        int ModifyAttackDamage(int damage, RollOutcome attackerOutcome);

        /// <summary>전투당 사용 상태가 필요한 직접 공격 피해 보정. 기존 보정은 기본 구현에서 그대로 호출한다.</summary>
        int ModifyAttackDamage(int damage, RollOutcome attackerOutcome, ref SideResult self);

        /// <summary>행동 직전 결과 보정. 현재 체력과 양쪽 공개 총합은 self/opponent에 담겨 있다.</summary>
        void OnBeforeAction(in SideInput input, in SideInput opponentInput, ref SideResult self, in SideResult opponent);

        /// <summary>행동 직후 결과 보정. 상대의 다음 행동보다 먼저 처리된다.</summary>
        void OnActionResolved(in SideInput input, in SideInput opponentInput, ref SideResult self, ref SideResult opponent);

        /// <summary>턴 결과를 보정하는 불변 규칙. 실제 전투와 AI 가상 전투가 함께 호출하므로 외부 상태를 변경하지 않는다.</summary>
        void OnTurnResolved(in SideInput input, ref SideResult self, in SideResult opponent);
    }
}