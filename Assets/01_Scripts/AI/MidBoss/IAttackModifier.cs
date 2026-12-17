namespace AI.MidBoss
{
    /// <summary>공격력 추가량 계산. 실제 전투와 AI 가상 계산이 함께 사용하므로 상태를 변경하지 않는다.</summary>
    public interface IAttackModifier
    {
        int GetAttackBonus(DiceHero.GameSystem.Battle.BattleAction action, int hp, int maxHp);
    }
}