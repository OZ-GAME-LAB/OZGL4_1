using DiceHero.GameSystem.Battle;

namespace AI.MidBoss
{
    /// <summary>턴 결과를 보정하는 불변 규칙. 실제 전투와 AI 가상 전투가 함께 호출하므로 외부 상태를 변경하지 않는다.</summary>
    public interface IMidBossTurnEffect
    {
        void OnTurnResolved(in SideInput input, ref SideResult self, in SideResult opponent);
    }
}