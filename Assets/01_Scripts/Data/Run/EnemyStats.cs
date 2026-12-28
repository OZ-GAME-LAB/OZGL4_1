using System;

namespace Data
{
    /// <summary>
    /// 루프 강화를 적용한 적 HP·공격력. 전투 설정(BattleSetupFactory), 밸런스 시뮬레이터, AI 테스트가 모두 이 값을 쓴다.
    ///
    ///   int hp  = EnemyStats.Hp(monster, loop);          // MonsterData로
    ///   int atk = EnemyStats.Atk("MON_SLIME", loop);     // 몬스터 ID로
    ///
    /// Config 탭 값으로 계산한다. 엔드리스도 같은 폭으로 계속 강해진다.
    ///   HP     = 기본 × (1 + LoopHpStep × 지난 루프 수), 반올림, 최소 1
    ///   공격력 = 기본 + 등급별 증가폭(LoopAtkStepNormal / MidBoss / Boss) × 지난 루프 수, 최소 0
    ///     (공격력은 기본값이 0~2로 작아서 배율로는 거의 오르지 않아 더하기로 한다)
    /// 몬스터가 없으면 0. 루프가 1보다 작으면 1루프로 본다. 원본 몬스터 데이터는 바꾸지 않는다.
    /// </summary>
    // LoopScaling 행이 있으면 시트 값을 우선 적용한다. 위 Config 계산은 시트 행이 없을 때 사용한다.
    public static class EnemyStats
    {
        public static int Hp(MonsterData monster, int loop)
        {
            if (monster == null) return 0;
            int currentLoop = Math.Max(1, loop);
            var row = GameData.FindEnemyLoopScaling(currentLoop, out var previous, out bool beyondTable);
            if (row != null && row.hpMul > 0f && !float.IsInfinity(row.hpMul))
            {
                double sheetMultiplier = row.hpMul;
                if (beyondTable && previous != null && previous.hpMul > 0f && !float.IsInfinity(previous.hpMul))
                    sheetMultiplier += ExtraGrowth(currentLoop, row, previous, row.hpMul, previous.hpMul);
                return RoundStat(monster.hp * sheetMultiplier, 1);
            }

            double multiplier = 1.0 + (double)GameData.Config.loopHpStep * PassedLoops(loop);
            return Math.Max(1, (int)Math.Round(monster.hp * multiplier, MidpointRounding.AwayFromZero));
        }

        public static int Atk(MonsterData monster, int loop)
        {
            if (monster == null) return 0;
            int currentLoop = Math.Max(1, loop);
            var row = GameData.FindEnemyLoopScaling(currentLoop, out var previous, out bool beyondTable);
            if (row != null)
            {
                double bonus = AttackBonus(row, monster.tier);
                if (beyondTable && previous != null)
                    bonus += ExtraGrowth(currentLoop, row, previous, bonus, AttackBonus(previous, monster.tier));
                return RoundStat(monster.atk + bonus, 0);
            }

            return Math.Max(0, monster.atk + GameData.Config.GetLoopAtkStep(monster.tier) * PassedLoops(loop));
        }

        /// <summary>기본 치유력에 현재 루프의 등급별 가산값을 더한다. 표의 마지막 값은 엔드리스에서도 유지한다.</summary>
        public static int HealPower(MonsterData monster, int loop)
        {
            if (monster == null) return 0;
            var row = GameData.FindEnemyLoopScaling(Math.Max(1, loop), out _, out _);
            int bonus = row == null ? 0 : monster.tier switch
            {
                MonsterTier.Boss => row.bossHealAdd,
                MonsterTier.MidBoss => row.midBossHealAdd,
                _ => row.normalHealAdd,
            };
            return RoundStat((double)monster.heal + bonus, 0);
        }

        /// <summary>몬스터 ID로. 없는 ID면 오류 로그를 남기고 0.</summary>
        public static int Hp(string monsterId, int loop) => Hp(Find(monsterId), loop);

        /// <summary>몬스터 ID로. 없는 ID면 오류 로그를 남기고 0.</summary>
        public static int Atk(string monsterId, int loop) => Atk(Find(monsterId), loop);

        private static MonsterData Find(string monsterId)
            => string.IsNullOrWhiteSpace(monsterId) ? null : GameData.GetMonster(monsterId.Trim());

        private static int AttackBonus(LoopScalingData row, MonsterTier tier) => tier switch
        {
            MonsterTier.Boss => row.bossAtkAdd,
            MonsterTier.MidBoss => row.midBossAtkAdd,
            _ => row.normalAtkAdd,
        };

        private static double ExtraGrowth(int loop, LoopScalingData row, LoopScalingData previous, double value, double previousValue)
            => Math.Max(0d, (value - previousValue) / (row.loop - previous.loop)) * (loop - row.loop);

        private static int RoundStat(double value, int minimum)
            => (int)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), minimum, int.MaxValue);

        private static int PassedLoops(int loop) => Math.Max(0, loop - 1);
    }
}
