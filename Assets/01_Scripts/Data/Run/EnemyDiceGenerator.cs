using System;
using System.Collections.Generic;
using Core;

namespace Data
{
    /// <summary>
    /// 노드 적이 들고 나올 주사위 정하기. 상점 품목(ShopGenerator.GetOrCreate)과 같은 방식이다.
    ///
    ///   EnemyDiceGenerator.GetOrCreate(run);   // RunFlow가 노드에 들어갈 때 부르고, 바로 저장한다
    ///
    /// - 노드에 이미 목록이 있으면 그대로 돌려준다 → 전투 중에 껐다 켜도 같은 주사위
    /// - 없으면 Monster 탭의 고정 목록 또는 루프별 등급 구성으로 뽑고,
    ///   확률로 뽑은 결과가 전부 마이너스면 첫 번째를 일반 주사위로 바꾼 뒤 노드에 넣는다
    /// </summary>
    public static class EnemyDiceGenerator
    {
        /// <summary>전부 마이너스일 때 대신 넣는 주사위.</summary>
        public const string FallbackDiceId = "DICE_NORMAL";

        /// <summary>
        /// 지금 노드의 적 주사위. 저장된 목록이 있으면 그대로, 없으면 뽑아서 노드에 넣고 돌려준다.
        /// 상점 노드, 몬스터가 아직 없는 노드(진입 전 보스)는 빈 목록.
        /// </summary>
        public static IReadOnlyList<string> GetOrCreate(RunState run)
        {
            NodeData node = run?.CurrentNode;
            if (node == null || !node.IsBattle) return Array.Empty<string>();

            if (!node.HasEnemyDice)
            {
                MonsterData monster = node.HasMonster ? GameData.Monsters.Get(node.monsterId) : null;
                if (monster == null) return Array.Empty<string>();
                run.SetNodeEnemyDice(run.NodeIndex, Generate(monster, run.IsAfterMidBoss, run.Loop));
                return node.enemyDiceIds;
            }

            var ids = new List<string>(node.enemyDiceIds);
            if (ApplyPossessionLimits(ids)) run.SetNodeEnemyDice(run.NodeIndex, ids);
            return node.enemyDiceIds;
        }

        /// <summary>
        /// 주사위를 새로 뽑는다 (RunState에 넣지 않음). 확률로 뽑았을 때만 마이너스 보정을 한다.
        /// 시트에 고정 주사위(DiceIds)를 넣은 경우에도 DICE_MINUS 보유 제한은 적용한다.
        /// </summary>
        public static List<string> Generate(MonsterData monster, bool afterMidBoss, int loop = 1)
        {
            if (monster == null) return new List<string>();

            bool fixedDice = monster.diceIds != null && monster.diceIds.Length > 0;
            List<string> ids = fixedDice ? new List<string>(monster.diceIds) : RollByGrade(monster.tier, GetCount(monster.tier, afterMidBoss, loop));
            ApplyPossessionLimits(ids);
            if (!fixedDice) RepairAllNegative(ids);
            return ids;
        }

        public static int GetCount(MonsterTier tier, bool afterMidBoss, int loop)
        {
            if (loop >= 3) return 5;
            if (loop == 2) return 4;

            EnemyDiceRateData rate = GameData.GetEnemyDiceRate(tier);
            if (rate != null) return afterMidBoss ? rate.diceCountAfterMidBoss : rate.diceCount;
            return tier == MonsterTier.Normal && !afterMidBoss ? 2 : 3;
        }

        private static List<string> RollByGrade(MonsterTier tier, int count)
        {
            var configurations = new List<(int common, int rare, int epic, int legend)>();
            var limits = tier switch
            {
                MonsterTier.Boss => (0, 1, 1, 2, 1, 2, 1),
                MonsterTier.MidBoss => (1, 2, 1, 3, 0, 1, 0),
                _ => (1, count == 5 ? 5 : 3, 0, 1, 0, 0, 0)
            };
            var (minCommon, maxCommon, minRare, maxRare, minEpic, maxEpic, maxLegend) = limits;
            for (int common = minCommon; common <= maxCommon; common++)
                for (int rare = minRare; rare <= maxRare; rare++)
                    for (int epic = minEpic; epic <= maxEpic; epic++)
                    {
                        int legend = count - common - rare - epic;
                        if (legend >= 0 && legend <= maxLegend)
                            configurations.Add((common, rare, epic, legend));
                    }

            if (configurations.Count == 0)
            {
                Utils.LogError($"[EnemyDiceGenerator] {tier}의 주사위 {count}개에 맞는 등급 조합이 없습니다.");
                return new List<string>();
            }

            var selected = configurations[UnityEngine.Random.Range(0, configurations.Count)];
            var ids = new List<string>(count);
            AddDice(ids, Grade.Common, selected.common, count);
            AddDice(ids, Grade.Rare, selected.rare, count);
            AddDice(ids, Grade.Epic, selected.epic, count);
            AddDice(ids, Grade.Legend, selected.legend, count);
            for (int i = ids.Count - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (ids[i], ids[j]) = (ids[j], ids[i]);
            }
            return ids;
        }

        private static void AddDice(List<string> ids, Grade grade, int count, int totalCount)
        {
            if (count == 0) return;
            var pool = GameData.GetEnemyDicePool(grade);
            if (totalCount < 3)
                pool.RemoveAll(die => die.perBattleLimit > 0 || die.id == "DICE_MINUS");
            if (pool.Count == 0)
            {
                Utils.LogWarning($"[EnemyDiceGenerator] 사용 가능한 {grade} 주사위가 없어 일반 주사위로 대체합니다.");
                for (int i = 0; i < count; i++) ids.Add(FallbackDiceId);
                return;
            }
            for (int i = 0; i < count; i++)
                ids.Add(pool[UnityEngine.Random.Range(0, pool.Count)].id);
        }

        private static bool ApplyPossessionLimits(List<string> ids)
        {
            bool changed = LimitMinusDice(ids);
            int remainingLimitedDice = ids.Count >= 3 ? 1 : 0;

            for (int i = 0; i < ids.Count; i++)
            {
                DiceData die = GameData.Dice.Get(ids[i]);
                if (die == null || die.perBattleLimit <= 0) continue;
                if (remainingLimitedDice > 0)
                {
                    remainingLimitedDice--;
                    continue;
                }

                // 이미 저장된 목록과 고정 목록은 다시 추첨하지 않고 제한된 칸만 바꾼다.
                var sameGrade = GameData.GetEnemyDicePool(die.grade);
                DiceData replacement = sameGrade.Find(candidate =>
                    candidate.perBattleLimit == 0 && candidate.id != "DICE_MINUS");
                ids[i] = replacement?.id ?? FallbackDiceId;
                changed = true;
            }
            return changed;
        }

        public static bool LimitMinusDice(List<string> ids)
        {
            bool allowMinus = ids.Count >= 3;
            bool kept = false;
            bool changed = false;
            for (int i = 0; i < ids.Count; i++)
            {
                if (!string.Equals(ids[i], "DICE_MINUS", StringComparison.Ordinal)) continue;
                if (allowMinus && !kept)
                    kept = true;
                else
                {
                    ids[i] = FallbackDiceId;
                    changed = true;
                }
            }
            return changed;
        }

        /// <summary>
        /// 모든 주사위의 모든 눈이 마이너스면(0 미만) 첫 번째를 일반 주사위로 바꾼다. 바꿨으면 true.
        /// 적이 아무리 굴려도 점수를 못 내는 전투를 막는다 (지훈님 EnemyGameDataAdapter와 같은 규칙).
        /// </summary>
        public static bool RepairAllNegative(List<string> ids)
        {
            if (ids == null || ids.Count == 0) return false;

            foreach (string id in ids)
            {
                DiceData dice = GameData.Dice.Get(id);
                if (dice?.faces == null) return false;   // 없는 ID는 여기서 판단하지 않는다 (전투 설정에서 오류)
                foreach (int face in dice.faces)
                    if (face >= 0) return false;
            }

            if (GameData.Dice.Get(FallbackDiceId) == null)
            {
                Utils.LogWarning($"[EnemyDiceGenerator] 적 주사위가 전부 마이너스인데 {FallbackDiceId}가 Dice 탭에 없어 바꾸지 못했습니다.");
                return false;
            }

            ids[0] = FallbackDiceId;
            return true;
        }
    }
}
