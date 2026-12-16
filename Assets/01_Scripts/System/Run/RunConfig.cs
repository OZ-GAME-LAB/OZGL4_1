using System;
using Data;

namespace DiceHero.GameSystem.Run
{
    /// <summary>한 루프에 들어가는 중간 보스 / 상점 개수 (일반 전투는 나머지).</summary>
    public readonly struct LoopLayout
    {
        public readonly int MidBosses;
        public readonly int Shops;
        public LoopLayout(int midBosses, int shops) { MidBosses = midBosses; Shops = shops; }
    }

    /// <summary>
    /// 루프 구성 수치. 보통은 FromGameData()로 만든다 (테스트에서는 직접 만들어도 된다).
    /// 목표 숫자는 TargetStage 탭, 보스 등장 조건은 BossDebuff 탭, 적 주사위 수는 EnemyDiceRate 탭,
    /// 시작 스탯은 Config 탭(RunState.CreateNew)이 맡는다.
    ///
    /// 루프 구성은 UseLoopLayouts가 켜져 있으면 아래 Layouts / TotalNodes / MidBossFirstRound를 쓰고(코드에 고정),
    /// 꺼져 있으면 예전처럼 Config 탭의 최소~최대 범위에서 무작위로 정한다.
    /// </summary>
    public sealed class RunConfig
    {
        // ── 예전 방식 (UseLoopLayouts == false): Config 탭 범위 안에서 무작위 ──
        public int NormalBattleMin = 6, NormalBattleMax = 7;
        public int MidBossMin = 1, MidBossMax = 2;
        public int ShopMin = 1, ShopMax = 2;
        public int LoopsForEnding = 3;

        // ── 루프별 고정 구성 ──
        public bool UseLoopLayouts = true;

        /// <summary>한 루프의 노드 수 (최종 보스 포함).</summary>
        public int TotalNodes = 10;

        /// <summary>
        /// 이 라운드(노드 번호, 1부터)부터 중간 보스가 나올 수 있다.
        /// "6라운드 이후부터 등장"을 6라운드를 지난 7라운드부터로 읽었다. 6라운드부터 나오게 하려면 6으로 바꾼다.
        /// </summary>
        public int MidBossFirstRound = 6;

        /// <summary>루프 1, 2, 3의 구성. 4루프 이상(엔드리스)은 마지막 구성을 반복한다.</summary>
        public LoopLayout[] Layouts =
        {
            new LoopLayout(midBosses: 1, shops: 1),   // 루프 1: 일반 7 + 중간 보스 1 + 상점 1 + 보스 1
            new LoopLayout(midBosses: 1, shops: 2),   // 루프 2: 일반 6 + 중간 보스 1 + 상점 2 + 보스 1
            new LoopLayout(midBosses: 2, shops: 1),   // 루프 3: 일반 6 + 중간 보스 2 + 상점 1 + 보스 1
        };

        public LoopLayout GetLayout(int loop) => Layouts[Math.Clamp(loop - 1, 0, Layouts.Length - 1)];

        public bool IsValid()
            => NormalBattleMin >= 1 && NormalBattleMax >= NormalBattleMin
               && MidBossMin >= 0 && MidBossMax >= MidBossMin
               && ShopMin >= 0 && ShopMax >= ShopMin
               && NormalBattleMin + MidBossMin + ShopMin >= 3
               && LoopsForEnding >= 1
               && (!UseLoopLayouts || IsLayoutValid());

        // 모든 루프 구성에서 일반 전투가 1개 이상 남아야 한다 (첫 노드는 항상 일반 전투)
        private bool IsLayoutValid()
        {
            if (TotalNodes < 3 || MidBossFirstRound < 2 || Layouts == null || Layouts.Length == 0) return false;
            foreach (LoopLayout l in Layouts)
                if (l.MidBosses < 0 || l.Shops < 0 || TotalNodes - 1 - l.MidBosses - l.Shops < 1) return false;
            return true;
        }

        /// <summary>시트 Config 탭 값으로 만든다 (루프별 구성은 코드의 기본값).</summary>
        public static RunConfig FromGameData()
        {
            var c = GameData.Config;
            return new RunConfig
            {
                NormalBattleMin = c.normalBattleMin,
                NormalBattleMax = c.normalBattleMax,
                MidBossMin = c.midBossMin,
                MidBossMax = c.midBossMax,
                ShopMin = c.shopMin,
                ShopMax = c.shopMax,
                LoopsForEnding = c.endingLoop,
            };
        }
    }
}
