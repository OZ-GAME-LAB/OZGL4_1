using Data;
using DiceHero.GameSystem.Dice;

namespace DiceHero.GameSystem.Run
{
    /// <summary>
    /// 루프 1회의 일자형 노드 배열 생성. 마지막은 항상 최종 보스.
    /// 규칙: 일반 전투/중간 보스/상점 개수는 설정 범위 안에서 무작위 / 첫 노드는 일반 전투 /
    /// 중간 보스는 루프 안에 고르게 퍼뜨리고 서로 붙지 않게 / 상점은 서로 붙지 않게(자리가 있으면).
    /// </summary>
    public static class RunMapGenerator
    {
        public static NodeType[] Generate(RunConfig cfg, DiceRng rng)
        {
            int normals = Between(rng, cfg.NormalBattleMin, cfg.NormalBattleMax);
            int mids = Between(rng, cfg.MidBossMin, cfg.MidBossMax);
            int shops = Between(rng, cfg.ShopMin, cfg.ShopMax);
            int t = normals + mids + shops;               // 최종 보스 앞의 노드 수

            var nodes = new NodeType[t + 1];              // 기본값 Battle (0)
            nodes[t] = NodeType.Boss;

            for (int k = 0; k < mids; k++) PlaceMidBoss(nodes, t, k, mids, rng);
            for (int k = 0; k < shops; k++) PlaceShop(nodes, t, rng);
            return nodes;
        }

        private static int Between(DiceRng rng, int min, int max) => min + rng.NextInt(max - min + 1);

        private static void PlaceMidBoss(NodeType[] nodes, int t, int k, int count, DiceRng rng)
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
