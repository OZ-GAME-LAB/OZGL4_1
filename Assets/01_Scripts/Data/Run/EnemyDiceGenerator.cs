using System;
using System.Collections.Generic;
using Core;
using DiceHero.GameSystem.Dice;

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
                run.SetNodeEnemyDice(run.NodeIndex, Generate(monster, run.IsAfterMidBoss, run.Loop, run.TargetNumber));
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
        public static List<string> Generate(MonsterData monster, bool afterMidBoss, int loop = 1, int target = 0)
        {
            if (monster == null) return new List<string>();

            bool fixedDice = monster.diceIds != null && monster.diceIds.Length > 0;
            EnemyDiceRateData rate = fixedDice ? null : GameData.GetEnemyDiceRate(monster.tier, loop);
            List<string> ids = fixedDice
                ? new List<string>(monster.diceIds)
                : rate != null && rate.hasGradeRanges
                    ? RollByGrade(rate, loop <= 1 && afterMidBoss ? rate.diceCountAfterMidBoss : rate.diceCount)
                    : GameData.RollEnemyDice(monster.tier, afterMidBoss);
            ApplyPossessionLimits(ids);
            if (!fixedDice) RepairAllNegative(ids);
            if (!fixedDice && target > 0 && monster.tier != MonsterTier.Normal && rate?.hasGradeWeights == true)
                EnsureBlackjackPath(ids, rate, target);
            return ids;
        }

        private static void EnsureBlackjackPath(List<string> ids, EnemyDiceRateData rate, int target)
        {
            var dice = ids.ConvertAll(GameData.GetDice).ToArray();
            int maxRolls = Math.Min(dice.Length, DiceRoller.MaxRollsPerTurn);
            if (HasBlackjackPath(dice, target, maxRolls)) return;

            var grades = new[] { Grade.Common, Grade.Rare, Grade.Epic, Grade.Legend };
            var weights = new[] { rate.commonWeight, rate.rareWeight, rate.epicWeight, rate.legendWeight };
            var caps = new[] { rate.commonMax, rate.rareMax, rate.epicMax, rate.legendMax };
            var pools = new Dictionary<Grade, List<DiceData>>();
            for (int i = 0; i < grades.Length; i++)
            {
                if (weights[i] <= 0 || caps[i] <= 0) continue;
                var pool = GameData.GetEnemyDicePool(grades[i]);
                pool.RemoveAll(die => die.perBattleLimit > 0 || die.id == "DICE_MINUS"
                    || die.effectType != DiceEffectType.None || die.faces == null || die.faces.Length == 0);
                // 같은 교체 수 안에서 특정 주사위가 매번 선택되는 현상을 막는다.
                for (int j = pool.Count - 1; j > 0; j--)
                {
                    int index = UnityEngine.Random.Range(0, j + 1);
                    (pool[j], pool[index]) = (pool[index], pool[j]);
                }
                pools.Add(grades[i], pool);
            }

            bool TryReplace(int start, int remaining, bool allowCommon)
            {
                if (remaining == 0)
                {
                    for (int i = 0; i < grades.Length; i++)
                    {
                        int count = Array.FindAll(dice, die => die != null && die.grade == grades[i]).Length;
                        if (count > caps[i]) return false;
                    }
                    return HasBlackjackPath(dice, target, maxRolls);
                }

                for (int slot = start; slot <= dice.Length - remaining; slot++)
                {
                    DiceData original = dice[slot];
                    if (original == null) continue;
                    if (pools.TryGetValue(original.grade, out var sameGrade) && TryPool(sameGrade)) return true;
                    if (allowCommon && original.grade != Grade.Common
                        && pools.TryGetValue(Grade.Common, out var common) && TryPool(common)) return true;

                    bool TryPool(List<DiceData> candidates)
                    {
                        foreach (var candidate in candidates)
                        {
                            if (candidate.id == original.id) continue;
                            dice[slot] = candidate;
                            if (TryReplace(slot + 1, remaining - 1, allowCommon)) return true;
                        }
                        dice[slot] = original;
                        return false;
                    }
                }
                return false;
            }

            // 교체 수를 먼저 최소화하고, 같은 교체 수라면 기존 등급 구성을 우선한다.
            for (int edits = 1; edits <= maxRolls; edits++)
            {
                if (!TryReplace(0, edits, false) && !TryReplace(0, edits, true)) continue;
                for (int i = 0; i < ids.Count; i++) ids[i] = dice[i].id;
                return;
            }

            Utils.LogWarning($"[EnemyDiceGenerator] {rate.Key}: 현재 등급 상한과 굴림 제한에서 목표 {target}의 블랙잭 조합을 만들지 못했습니다.");
        }

        private static bool HasBlackjackPath(DiceData[] dice, int target, int maxRolls)
        {
            bool Search(int usedSlots, int total, int remaining)
            {
                if (remaining == 0) return false;
                for (int slot = 0; slot < dice.Length; slot++)
                {
                    int bit = 1 << slot;
                    var die = dice[slot];
                    if ((usedSlots & bit) != 0 || die?.faces == null) continue;
                    // 현재 눈을 독립적으로 확인할 수 있는 주사위만 보장 경로에 넣는다.
                    switch (die.effectType)
                    {
                        case DiceEffectType.None:
                        case DiceEffectType.BlackjackDamageBoost:
                        case DiceEffectType.HealPowerBoost:
                        case DiceEffectType.AttackPowerBoost:
                            break;
                        default:
                            continue;
                    }

                    foreach (int face in die.faces)
                    {
                        int next = total + face;
                        if (next == target) return true;
                        if (next < target && Search(usedSlots | bit, next, remaining - 1)) return true;
                    }
                }
                return false;
            }

            return Search(0, 0, maxRolls);
        }

        public static int GetCount(MonsterTier tier, bool afterMidBoss, int loop)
        {
            EnemyDiceRateData rate = GameData.GetEnemyDiceRate(tier, loop);
            if (rate != null) return afterMidBoss ? rate.diceCountAfterMidBoss : rate.diceCount;
            return tier == MonsterTier.Normal && !afterMidBoss ? 2 : 3;
        }

        private static List<string> RollByGrade(EnemyDiceRateData rate, int count)
        {
            if (rate.hasGradeWeights) return RollWeightedDice(rate, count);

            var configurations = new List<(int common, int rare, int epic, int legend)>();
            for (int common = rate.commonMin; common <= rate.commonMax; common++)
                for (int rare = rate.rareMin; rare <= rate.rareMax; rare++)
                    for (int epic = rate.epicMin; epic <= rate.epicMax; epic++)
                    {
                        int legend = count - common - rare - epic;
                        if (legend >= rate.legendMin && legend <= rate.legendMax)
                            configurations.Add((common, rare, epic, legend));
                    }

            if (configurations.Count == 0)
            {
                Utils.LogError($"[EnemyDiceGenerator] {rate.tier}의 주사위 {count}개에 맞는 등급 조합이 없습니다.");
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

        private static List<string> RollWeightedDice(EnemyDiceRateData rate, int count)
        {
            var grades = new[] { Grade.Common, Grade.Rare, Grade.Epic, Grade.Legend };
            var weights = new[] { rate.commonWeight, rate.rareWeight, rate.epicWeight, rate.legendWeight };
            var remaining = new[] { rate.commonMax, rate.rareMax, rate.epicMax, rate.legendMax };
            var pools = new List<DiceData>[grades.Length];
            for (int i = 0; i < grades.Length; i++)
                if (weights[i] > 0 && remaining[i] > 0)
                    pools[i] = GameData.GetEnemyDicePool(grades[i]);

            var config = GameData.Config;
            int minusLeft = AllowedCount(count, config.enemyMinusDiceMinCount, config.enemyMinusDiceMaxOwned);
            int limitedLeft = AllowedCount(count, config.enemyLimitedDiceMinCount, config.enemyLimitedDiceMaxOwned);
            var ids = new List<string>(count);

            for (int slot = 0; slot < count; slot++)
            {
                int totalWeight = 0;
                for (int i = 0; i < grades.Length; i++)
                {
                    if (remaining[i] == 0 || pools[i] == null) continue;
                    if (minusLeft == 0) pools[i].RemoveAll(die => die.id == "DICE_MINUS");
                    if (limitedLeft == 0) pools[i].RemoveAll(die => die.perBattleLimit > 0);
                    if (pools[i].Count > 0) totalWeight += weights[i];
                }

                if (totalWeight == 0)
                {
                    Utils.LogError($"[EnemyDiceGenerator] {rate.Key}: 등급 상한과 적 주사위 보유 제한을 만족하는 후보가 부족합니다.");
                    return new List<string>();
                }

                int roll = UnityEngine.Random.Range(0, totalWeight);
                for (int i = 0; i < grades.Length; i++)
                {
                    var pool = pools[i];
                    if (remaining[i] == 0 || pool == null || pool.Count == 0) continue;
                    if (roll >= weights[i])
                    {
                        roll -= weights[i];
                        continue;
                    }

                    DiceData die = pool[UnityEngine.Random.Range(0, pool.Count)];
                    ids.Add(die.id);
                    remaining[i]--;
                    if (die.id == "DICE_MINUS") minusLeft--;
                    if (die.perBattleLimit > 0) limitedLeft--;
                    break;
                }
            }
            return ids;
        }

        private static void AddDice(List<string> ids, Grade grade, int count, int totalCount)
        {
            if (count == 0) return;
            var pool = GameData.GetEnemyDicePool(grade);
            var config = GameData.Config;
            if (AllowedCount(totalCount, config.enemyMinusDiceMinCount, config.enemyMinusDiceMaxOwned) == 0)
                pool.RemoveAll(die => die.id == "DICE_MINUS");
            if (AllowedCount(totalCount, config.enemyLimitedDiceMinCount, config.enemyLimitedDiceMaxOwned) == 0)
                pool.RemoveAll(die => die.perBattleLimit > 0);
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
            var config = GameData.Config;
            int remainingLimitedDice = AllowedCount(ids.Count, config.enemyLimitedDiceMinCount, config.enemyLimitedDiceMaxOwned);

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

        private static int AllowedCount(int diceCount, int minimum, int maximum)
            => diceCount >= Math.Max(0, minimum) ? Math.Max(0, maximum) : 0;

        public static bool LimitMinusDice(List<string> ids)
        {
            var config = GameData.Config;
            int remaining = AllowedCount(ids.Count, config.enemyMinusDiceMinCount, config.enemyMinusDiceMaxOwned);
            bool changed = false;
            for (int i = 0; i < ids.Count; i++)
            {
                if (!string.Equals(ids[i], "DICE_MINUS", StringComparison.Ordinal)) continue;
                if (remaining > 0)
                    remaining--;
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
