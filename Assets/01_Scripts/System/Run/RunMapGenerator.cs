using System.Collections.Generic;
using Core;
using DiceHero.GameSystem.Dice;
using Data;

namespace DiceHero.GameSystem.Run
{
    /// <summary>
    /// 루프 1회의 일자형 노드 배열 생성. 마지막은 항상 최종 보스, 첫 노드는 항상 일반 전투.
    ///
    /// 루프별 고정 구성(RunConfig.UseLoopLayouts):
    ///   노드 수는 TotalNodes(10) 고정, 중간 보스 / 상점 개수는 루프마다 정해져 있고 나머지는 일반 전투.
    ///   중간 보스는 MidBossFirstRound(라운드 = 노드 번호) 이후에만, 서로 붙지 않게 놓는다 (자리가 없으면 붙는 것을 허용).
    ///   상점은 서로 붙지 않게(자리가 있으면) 일반 전투 자리 아무 곳.
    /// 꺼져 있으면 예전 방식: 설정 범위 안에서 개수를 무작위로 정하고 중간 보스는 루프 안에 고르게 퍼뜨린다.
    /// </summary>
    public static class RunMapGenerator
    {
        /// <summary>1루프 기준 (루프를 모르는 호출용). 가능하면 루프 번호를 넘기는 오버로드를 쓴다.</summary>
        public static NodeType[] Generate(RunConfig cfg, DiceRng rng) => Generate(cfg, rng, 1);

        public static NodeType[] Generate(RunConfig cfg, DiceRng rng, int loop)
        {
            if (!cfg.UseLoopLayouts) return GenerateByRange(cfg, rng);

            LoopLayout layout = cfg.GetLayout(loop);
            int t = cfg.TotalNodes - 1;                   // 최종 보스 앞의 노드 수

            var nodes = new NodeType[t + 1];              // 기본값 Battle (0)
            nodes[t] = NodeType.Boss;

            PlaceMidBosses(nodes, t, layout.MidBosses, cfg.MidBossFirstRound - 1, rng);
            for (int k = 0; k < layout.Shops; k++) PlaceShop(nodes, t, rng);
            return nodes;
        }

        // ───────────────────────── 루프별 고정 구성 ─────────────────────────

        // minIndex: 중간 보스가 놓일 수 있는 가장 앞 위치 (0부터). 라운드 N이면 N-1.
        private static void PlaceMidBosses(NodeType[] nodes, int t, int count, int minIndex, DiceRng rng)
        {
            if (count <= 0) return;

            int from = minIndex < 1 ? 1 : (minIndex > t - 1 ? t - 1 : minIndex);
            List<int[]> combos = Combinations(count, from, t - 1, adjacentAllowed: false);
            if (combos.Count == 0) combos = Combinations(count, from, t - 1, adjacentAllowed: true);
            if (combos.Count == 0)
            {
                Utils.LogWarning("[RunMapGenerator] 중간 보스를 놓을 자리가 모자라 첫 노드 다음부터 허용합니다.");
                combos = Combinations(count, 1, t - 1, adjacentAllowed: true);
            }
            if (combos.Count == 0) return;

            foreach (int pos in combos[rng.NextInt(combos.Count)]) nodes[pos] = NodeType.MidBoss;
        }

        // [from, to] 안에서 count개를 오름차순으로 고르는 모든 조합 (노드가 10개라 아주 작다)
        private static List<int[]> Combinations(int count, int from, int to, bool adjacentAllowed)
        {
            var result = new List<int[]>();
            Collect(result, new int[count], 0, from, to, adjacentAllowed);
            return result;
        }

        private static void Collect(List<int[]> result, int[] picked, int depth, int from, int to, bool adjacentAllowed)
        {
            if (depth == picked.Length) { result.Add((int[])picked.Clone()); return; }

            int start = depth == 0 ? from : picked[depth - 1] + (adjacentAllowed ? 1 : 2);
            for (int pos = start; pos <= to; pos++)
            {
                picked[depth] = pos;
                Collect(result, picked, depth + 1, from, to, adjacentAllowed);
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
