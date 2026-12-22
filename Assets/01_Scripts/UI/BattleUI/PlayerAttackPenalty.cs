using Data;
using DiceHero.GameSystem.Run;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 이번 전투에서 플레이어 공격력이 얼마나 깎이는지 (마몬 디버프). 화면 표시 전용이고 판정에는 관여하지 않는다.
    /// BattleSetupFactory.ApplyBossDebuff와 같은 값(BossDebuff 탭의 Param)을 노드 정보에서 읽는다.
    /// 작성자: RMS
    /// </summary>
    public static class PlayerAttackPenalty
    {
        /// <summary>시트에 적힌 감소량. 공격력 감소 디버프가 아니면 0.</summary>
        public static int From(in NodeEncounter encounter)
        {
            BossDebuffData debuff = encounter.IsBattle ? encounter.BossDebuff : null;
            if (debuff == null || debuff.debuffType != DebuffType.AtkDown) return 0;
            return Mathf.Max(0, Mathf.RoundToInt(debuff.param));
        }

        /// <summary>실제로 깎이는 양. 공격력은 0 아래로 내려가지 않으므로 가진 공격력까지만 깎인다.</summary>
        public static int Applied(int attack, int penalty) => Mathf.Clamp(penalty, 0, Mathf.Max(0, attack));
    }
}
