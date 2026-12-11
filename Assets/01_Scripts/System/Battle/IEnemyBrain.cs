using DiceHero.GameSystem.Dice;

namespace DiceHero.GameSystem.Battle
{
    /// <summary>적 AI 담당이 구현하는 인터페이스. 전투 흐름은 이 두 메서드만 호출한다.</summary>
    public interface IEnemyBrain
    {
        /// <summary>
        /// 다음에 굴릴 주사위를 buffer[0..n)에 채우고 n을 반환한다(최대 3). 0이면 스탑.
        /// Choose 모드 주사위는 DiceSelection의 ChosenValue를 함께 지정한다. buffer는 매번 재사용되므로 보관 금지.
        /// </summary>
        int DecideRoll(in EnemyRollContext context, DiceSelection[] buffer);

        /// <summary>총합 공개 후 행동 선택. 불가능한 행동(카운터 등)은 전투 흐름이 공격으로 보정한다.</summary>
        BattleAction DecideAction(in EnemyActionContext context);
    }
}
