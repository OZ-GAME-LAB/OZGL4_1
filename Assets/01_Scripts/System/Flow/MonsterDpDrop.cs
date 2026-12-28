using Core;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using UnityEngine;

namespace DiceHero.GameSystem.Flow
{
    /// <summary>전투 승리 시 몬스터 등급에 맞는 DP를 지급한다.</summary>
    internal static class MonsterDpDrop
    {
        public static void Grant(RunState run, MonsterData monster)
        {
            GameConfig config = GameData.Config;
            (int min, int max) = monster.tier switch
            {
                MonsterTier.Normal => (config.dropDpNormalMin, config.dropDpNormalMax),
                MonsterTier.MidBoss => (config.dropDpMidBossMin, config.dropDpMidBossMax),
                MonsterTier.Boss => (config.dropDpBossMin, config.dropDpBossMax),
                _ => (0, 0)
            };

            if (min < 0 || max < min)
            {
                Utils.LogWarning($"[처치 DP] {monster.tier}의 지급 범위를 확인하세요. 최소 {min}, 최대 {max}");
                return;
            }

            if (max == 0) return;

            // 정수 Range의 상한은 제외되므로 한 칸 아래에서 뽑고 1을 더한다.
            int amount = Random.Range(min - 1, max) + 1;
            amount = DiceHero.GameSystem.Items.ItemInventory.ScaleGoldGain(run, amount);   // 도파민 수집가: 처치 DP도 늘어난다
            amount = System.Math.Min(amount, int.MaxValue - run.Gold);
            if (amount == 0) return;

            run.AddGold(amount);
            SystemEventBus.Publish(new GoldChangedEvent(run.Gold, amount));
            Utils.Log($"[처치 DP] {monster.tier} · +{amount} DP · 보유 {run.Gold} DP");
        }
    }
}
