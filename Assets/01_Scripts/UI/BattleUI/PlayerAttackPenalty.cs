// Assets/01_Scripts/UI/BattleUI/PlayerAttackPenalty.cs
using AI.BossDebuff;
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
        /// <summary>시트에 적힌 감소 비율(%). 공격력 감소 디버프가 아니면 0.</summary>
        public static int From(in NodeEncounter encounter)
        {
            BossDebuffData debuff = encounter.IsBattle ? encounter.BossDebuff : null;
            if (debuff == null || debuff.debuffType != DebuffType.AtkDown) return 0;
            return Mathf.Max(0, Mathf.RoundToInt(debuff.param));
        }

        /// <summary>실제로 깎이는 양. 전투 판정과 어긋나지 않도록 MammonDebuff의 계산을 그대로 쓴다.</summary>
        public static int Applied(int attack, int percent) => MammonDebuff.CalculatePenalty(attack, percent);
    }
}