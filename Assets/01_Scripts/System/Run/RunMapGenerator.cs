using System.Collections.Generic;
using Core;
using DiceHero.GameSystem.Dice;
using Data;

namespace DiceHero.GameSystem.Run
{
    /// <summary>
    /// 루프 1회의 일자형 노드 배열 생성. 마지막은 항상 최종 보스.
    ///
    /// 루프별 고정 구성(RunConfig.UseLoopLayouts), 노드 번호는 1부터:
    ///   루프 1 : 중간 보스는 노드 6 고정, 상점은 노드 7~9 중 무작위 1곳, 나머지는 일반 전투
    ///   루프 2~3: 최종 보스(노드 10)를 뺀 노드 1~9 어디든 제한 없이. 중간 보스 / 상점 개수는 Layouts를 따른다
    ///            (붙어도 되고 첫 노드여도 된다. 첫 노드만 막으려면 RunConfig.KeepFirstNodeBattle)
    ///   루프 4~: 같은 배치 규칙으로 중간 보스 1~3개 / 상점 1~2개를 전용 범위에서 각각 추첨한다.
    /// 꺼져 있으면 예전 방식: 설정 범위 안에서 개수를 무작위로 정하고 중간 보스는 루프 안에 고르게 퍼뜨린다.
    /// </summary>
    public static class RunMapGenerator
    {
        /// <summary>1루프 기준 (루프를 모르는 호출용). 가능하면 루프 번호를 넘기는 오버로드를 쓴다.</summary>
        public static NodeType[] Generate(RunConfig cfg, DiceRng rng) => Generate(cfg, rng, 1);

        public static NodeType[] Generate(RunConfig cfg, DiceRng rng, int loop)
        {
            if (!cfg.UseLoopLayouts) return GenerateByRange(cfg, rng);

            int t = cfg.TotalNodes - 1;                   // 최종 보스 앞의 노드 수
            var nodes = new NodeType[t + 1];              // 기본값 Battle (0)
            nodes[t] = NodeType.Boss;

            if (loop <= 1) PlaceFirstLoop(nodes, cfg, rng);
            else
            {
                LoopLayout layout = loop >= 4
                    ? new LoopLayout(Between(rng, cfg.EndlessMidBossMin, cfg.EndlessMidBossMax), Between(rng, cfg.EndlessShopMin, cfg.EndlessShopMax))
                    : cfg.GetLayout(loop);
                PlaceFree(nodes, t, layout, cfg.KeepFirstNodeBattle ? 1 : 0, rng);
            }
            return nodes;
        }

        // ───────────────────────── 루프별 고정 구성 ─────────────────────────

        // 루프 1: 중간 보스 고정, 상점은 범위 안에서 무작위
        private static void PlaceFirstLoop(NodeType[] nodes, RunConfig cfg, DiceRng rng)
        {
            int mid = cfg.Loop1MidBossNode - 1;           // 노드 번호 → 인덱스
            nodes[mid] = NodeType.MidBoss;

            int min = cfg.Loop1ShopMinNode - 1;
            int max = cfg.Loop1ShopMaxNode - 1;
            int span = max - min + 1;
            for (int guard = 0; guard < 16; guard++)
            {
                int pos = min + rng.NextInt(span);
                if (nodes[pos] != NodeType.Battle) continue;   // 중간 보스와 겹치면 다시 (범위가 겹치는 설정일 때만)
                nodes[pos] = NodeType.Shop;
                return;
            }
        }

        // 루프 2~: [firstIndex, t-1] 안에서 중간 보스 + 상점 자리를 겹치지 않게 무작위로 뽑는다 (제한 없음)
        private static void PlaceFree(NodeType[] nodes, int t, LoopLayout layout, int firstIndex, DiceRng rng)
        {
            int need = layout.MidBosses + layout.Shops;
            int poolSize = t - firstIndex;
            if (need > poolSize) need = poolSize;         // 설정 검사(IsValid)를 통과했다면 일어나지 않는다

            var pool = new int[poolSize];
            for (int i = 0; i < poolSize; i++) pool[i] = firstIndex + i;

            // 부분 피셔-예이츠: 앞쪽 need개만 섞어 뽑는다
            for (int i = 0; i < need; i++)
            {
                int j = i + rng.NextInt(poolSize - i);
                (pool[i], pool[j]) = (pool[j], pool[i]);
                nodes[pool[i]] = i < layout.MidBosses ? NodeType.MidBoss : NodeType.Shop;
            }
        }

        // ───────────────────────── 예전 방식 (범위 안에서 무작위) ─────────────────────────

        private static NodeType[] GenerateByRange(RunConfig cfg, DiceRng rng)
        {
            int normals = Between(rng, cfg.NormalBattleMin, cfg.NormalBattleMax);
            int mids = Between(rng, cfg.MidBossMin, cfg.MidBossMax);
            int shops = Between(rng, cfg.ShopMin, cfg.ShopMax);
            int t = normals + mids + shops;               // 최종 보스 앞의 노드 수

            var nodes = new NodeType[t + 1];              // 기본값 Battle (0)
            nodes[t] = NodeType.Boss;

            for (int k = 0; k < mids; k++) PlaceMidBossSpread(nodes, t, k, mids, rng);
            for (int k = 0; k < shops; k++) PlaceShop(nodes, t, rng);
            return nodes;
        }

        private static int Between(DiceRng rng, int min, int max) => min + rng.NextInt(max - min + 1);

        private static void PlaceMidBossSpread(NodeType[] nodes, int t, int k, int count, DiceRng rng)
        {
            int center = (t * (2 * k + 1)) / (2 * count);   // 1개면 중간, 2개면 1/4·3/4 지점
            int pos = center + rng.NextInt(3) - 1;          // ±1 흔들기
            pos = pos < 1 ? 1 : (pos > t - 1 ? t - 1 : pos);

            for (int guard = 0; guard < t; guard++)
            {
                bool free = nodes[pos] == NodeType.Battle;
                bool adjacent = (pos > 0 && nodes[pos - 1] == NodeType.MidBoss) || nodes[pos + 1] == NodeType.MidBoss;
                if (free && !adjacent) break;
                pos = pos >= t - 1 ? 1 : pos + 1;
            }
            if (nodes[pos] == NodeType.Battle) nodes[pos] = NodeType.MidBoss;
        }

        // ───────────────────────── 공통 ─────────────────────────

        private static void PlaceShop(NodeType[] nodes, int t, DiceRng rng)
        {
            bool strict = CountShopSlots(nodes, t, true) > 0;   // 붙지 않는 자리가 없으면 조건을 푼다
            int count = CountShopSlots(nodes, t, strict);
            if (count == 0) return;

            int target = rng.NextInt(count);
            for (int pos = 1; pos < t; pos++)
            {
                if (!IsShopSlot(nodes, pos, strict)) continue;
                if (target-- > 0) continue;
                nodes[pos] = NodeType.Shop;
                return;
            }
        }

        private static int CountShopSlots(NodeType[] nodes, int t, bool strict)
        {
            int c = 0;
            for (int pos = 1; pos < t; pos++) if (IsShopSlot(nodes, pos, strict)) c++;
            return c;
        }

        private static bool IsShopSlot(NodeType[] nodes, int pos, bool strict)
            => nodes[pos] == NodeType.Battle
               && (!strict || (nodes[pos - 1] != NodeType.Shop && nodes[pos + 1] != NodeType.Shop));
    }
}