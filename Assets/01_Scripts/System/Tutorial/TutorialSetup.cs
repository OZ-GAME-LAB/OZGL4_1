using System;
using System.Collections.Generic;
using Core;
using Data;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Run;

namespace DiceHero.GameSystem.Tutorial
{
    /// <summary>
    /// 튜토리얼 전투 설정 (기획서: 첫 전투 = 튜토리얼). 적 HP 37 / 공격력 0 / 효과 없음 / 일반 주사위 2개, 목표 11.
    /// 눈 값이 정해져 있다: 플레이어 [6][5,6][6,6][4,5], 적 [4][4,4][3,4][5,5].
    /// 플레이어 공격력은 0으로 맞춰 피해가 항상 "총합"이 되게 한다 (PlayerAttackPenalty).
    /// </summary>
    public static class TutorialSetup
    {
        public const int TotalStages = 5;
        public const int EnemyHp = 37;
        public const int TargetNumber = 11;
        private const string EnemyDiceId = "DICE_NORMAL";

        private static readonly int[] PlayerRolls = { 6, 5, 6, 6, 6, 4, 5 };
        private static readonly int[] EnemyRolls = { 4, 4, 4, 3, 4, 5, 5 };

        /// <summary>일반 설정을 만든 뒤 튜토리얼 값으로 덮어쓴다. 실패하면 null.</summary>
        public static BattleSetup Build(BattleSetupFactory factory, NodeEncounter encounter, RunState player)
        {
            BattleSetup setup = factory.Create(encounter);
            if (setup == null) return null;

            DiceDefinition normal = DiceDefinitions.Get(EnemyDiceId);
            if (normal == null)
            {
                Utils.LogError("[Tutorial] 일반 주사위(DICE_NORMAL)를 찾지 못했습니다.");
                return null;
            }

            setup.TargetNumber = TargetNumber;
            setup.EnemyTier = MonsterTier.Normal;
            setup.BossDebuff = null;
            setup.PlayerCounterBanned = false;
            setup.PlayerAttackPenalty = Math.Max(0, player.Atk);   // 최종 공격력 0
            setup.PlayerForcedRolls = PlayerRolls;
            setup.EnemyForcedRolls = EnemyRolls;

            EnemyBattleData e = setup.Enemy;
            e.MaxHp = EnemyHp;
            e.Attack = 0;
            e.HealPower = 0;
            e.Effect = null;
            e.CounterCapacity = 1;
            e.Slots = new[] { new DiceSlot(normal), new DiceSlot(normal) };
            e.SlotCount = 2;
            e.Brain = new TutorialEnemyBrain();
            return setup;
        }

        /// <summary>보상 후보 3장 고정: 주사위 1, 최대 체력 1, DP 1 (어느 것을 골라도 된다). 하나라도 못 뽑으면 null.</summary>
        public static List<RewardOffer> BuildOffers(RunState run)
        {
            var exclude = new List<string>();
            var offers = new List<RewardOffer>(3);
            RewardType[] types = { RewardType.Dice, RewardType.MaxHpUp, RewardType.Gold };
            for (int i = 0; i < types.Length; i++)
            {
                RewardOffer offer = RewardRoller.PickOffer(Grade.Common, run, exclude, false, types[i]);
                if (offer == null)
                {
                    Utils.LogWarning($"[Tutorial] 보상 후보({types[i]})를 만들지 못했습니다. 일반 보상으로 대신합니다.");
                    return null;
                }
                offers.Add(offer);
                if (!string.IsNullOrEmpty(offer.rewardId)) exclude.Add(offer.rewardId);
            }
            return offers;
        }
    }
}
