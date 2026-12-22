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
    /// 루프 구성은 UseLoopLayouts가 켜져 있으면 아래 고정 배치(루프 1) / Layouts(루프 2~3) / 엔드리스 범위(루프 4부터)와 TotalNodes를 쓰고(코드에 고정),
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

        // ── 루프 1 고정 배치 (노드 번호는 1부터) ──
        /// <summary>루프 1의 중간 보스 위치 (노드 번호). 고정.</summary>
        public int Loop1MidBossNode = 6;

        /// <summary>루프 1의 상점 위치 범위 (노드 번호, 양끝 포함). 이 안에서 무작위 1곳.</summary>
        public int Loop1ShopMinNode = 7;
        public int Loop1ShopMaxNode = 9;

        // ── 루프 2 이후 ──
        /// <summary>
        /// 루프 2부터는 최종 보스(마지막 노드)를 뺀 모든 노드에 중간 보스 / 상점이 제한 없이 놓인다 (붙어도 되고 첫 노드여도 된다).
        /// 개수는 루프 2~3에서 Layouts, 루프 4부터 엔드리스 범위를 따른다. 첫 노드만큼은 일반 전투로 두고 싶으면 true.
        /// </summary>
        public bool KeepFirstNodeBattle = false;

        /// <summary>
        /// 루프 1, 2, 3의 개수 구성. 4루프 이상(엔드리스)은 아래 전용 범위에서 개수를 추첨한다.
        /// 루프 1은 위의 고정 배치(중간 보스 1 + 상점 1)를 쓰므로 여기 값은 개수 확인용이다.
        /// </summary>
        public LoopLayout[] Layouts =
        {
            new LoopLayout(midBosses: 1, shops: 1),   // 루프 1: 일반 7 + 중간 보스 1 + 상점 1 + 보스 1
            new LoopLayout(midBosses: 1, shops: 2),   // 루프 2: 일반 6 + 중간 보스 1 + 상점 2 + 보스 1
            new LoopLayout(midBosses: 2, shops: 1),   // 루프 3: 일반 6 + 중간 보스 2 + 상점 1 + 보스 1
        };

        // ── 루프 4 이후 엔드리스 구성 ──
        public int EndlessMidBossMin = 1, EndlessMidBossMax = 3;
        public int EndlessShopMin = 1, EndlessShopMax = 2;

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
            if (TotalNodes < 3 || Layouts == null || Layouts.Length == 0) return false;

            int last = TotalNodes - 1;   // 최종 보스 앞의 마지막 노드 번호
            if (Loop1MidBossNode < 2 || Loop1MidBossNode > last) return false;
            if (Loop1ShopMinNode < 2 || Loop1ShopMaxNode > last || Loop1ShopMinNode > Loop1ShopMaxNode) return false;
            if (Loop1ShopMinNode == Loop1ShopMaxNode && Loop1ShopMinNode == Loop1MidBossNode) return false;

            int free = TotalNodes - 1 - (KeepFirstNodeBattle ? 1 : 0);   // 루프 2부터 놓을 수 있는 자리 수
            for (int i = 0; i < Layouts.Length; i++)
            {
                LoopLayout l = Layouts[i];
                if (l.MidBosses < 0 || l.Shops < 0 || TotalNodes - 1 - l.MidBosses - l.Shops < 1) return false;
                if (i > 0 && l.MidBosses + l.Shops > free) return false;
            }
            long endlessMax = (long)EndlessMidBossMax + EndlessShopMax;
            return EndlessMidBossMin >= 1 && EndlessMidBossMax >= EndlessMidBossMin
                && EndlessShopMin >= 1 && EndlessShopMax >= EndlessShopMin
                && endlessMax <= free && endlessMax < TotalNodes - 1;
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