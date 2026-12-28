using System;
using System.Collections.Generic;
using Data;

namespace AI
{
    // GameData를 읽어 AI용 전투 데이터를 만든다.
    // 원본 데이터 에셋은 변경하지 않는다.
    public static class EnemyGameDataAdapter
    {
        public static EnemyBattleData Load(string monsterId, int loop, LoopPhase phase, bool applyLoopScaling = false, string[] testDiceIds = null, bool allowDisabledMonster = false)
        {
            if (!GameData.IsReady)
                throw new InvalidOperationException("GameData 초기화가 필요합니다. 테스트의 Database 또는 GameDataLoader를 연결하세요.");

            if (string.IsNullOrWhiteSpace(monsterId))
                throw new ArgumentException("몬스터 ID를 입력하세요.");

            if (loop < 1 || !Enum.IsDefined(typeof(LoopPhase), phase))
                throw new ArgumentException("루프와 진행 단계를 확인하세요.");

            MonsterData monster = GameData.GetMonster(monsterId.Trim());

            if (monster == null)
                throw new ArgumentException($"몬스터를 찾을 수 없습니다 : {monsterId}");

            if (!monster.enabled && !allowDisabledMonster)
            {
                throw new ArgumentException(
                    $"비활성 몬스터입니다 : {monster.id}");
            }

            if (monster.hp <= 0 || monster.atk < 0)
                throw new ArgumentException("몬스터 HP와 공격력을 확인하세요.");

            GameConfig config = GameData.Config;

            if (config.maxRollDice < 1 || config.maxRollDice > 3)
                throw new ArgumentException("현재 AI는 한 턴에 최대 1~3회 굴리기를 지원합니다. Config의 MaxRollDice를 확인하세요.");

            if (!(config.enemyHealHpRatio >= 0f && config.enemyHealHpRatio <= 1f))
                throw new ArgumentException("Config의 EnemyHealHpRatio를 확인하세요.");

            int target = GameData.GetTargetNumber(loop, phase);

            if (target <= 0)
                throw new ArgumentException("목표 숫자는 0보다 커야 합니다.");

            // 실제 RunState.IsAfterMidBoss와 같은 현재 게임 진행 기준을 사용한다.
            bool afterMidBoss = loop >= 2 || phase >= LoopPhase.MidBoss;

            List<string> ids = testDiceIds == null
                ? EnemyDiceGenerator.Generate(monster, afterMidBoss, loop)
                : new List<string>(testDiceIds);

            if (ids.Count == 0 || ids.Count > config.maxSlot)
                throw new ArgumentException("몬스터 주사위가 비어 있거나 최대 슬롯 수를 초과했습니다.");

            bool randomAllocation = testDiceIds == null &&
                (monster.diceIds == null || monster.diceIds.Length == 0);

            if (testDiceIds == null) EnemyDiceGenerator.LimitMinusDice(ids);
            DiceData[] diceData = LoadDiceData(ids);
            bool repaired = randomAllocation && RepairAllNegativeDice(ids, diceData);

            EnemyDiceDefinition[] definitions = BuildDiceDefinitions(ids, diceData, out string[] diceDescriptions);

            int hp = monster.hp;
            int attack = monster.atk;
            int healPower = applyLoopScaling ? EnemyStats.HealPower(monster, loop) : Math.Max(0, monster.heal);

            if (applyLoopScaling && GameData.FindEnemyLoopScaling(loop, out _, out _) != null)
            {
                hp = EnemyStats.Hp(monster, loop);
                attack = EnemyStats.Atk(monster, loop);
            }
            else
            if (applyLoopScaling)
            {
                int passedLoops = loop - 1;
                int attackStep = config.GetLoopAtkStep(monster.tier);

                if (!(config.loopHpStep >= 0f) ||
                    float.IsInfinity(config.loopHpStep) ||
                    attackStep < 0)
                {
                    throw new ArgumentException("Config의 루프 HP·공격력 증가량을 확인하세요.");
                }

                double scaledHp = Math.Round(
                    monster.hp * (1d + (double)config.loopHpStep * passedLoops),
                    MidpointRounding.AwayFromZero);

                long scaledAttack = (long)monster.atk +
                    (long)attackStep * passedLoops;

                if (scaledHp > int.MaxValue || scaledAttack > int.MaxValue)
                    throw new OverflowException("강화된 스탯이 int 범위를 초과했습니다.");

                hp = Math.Max(1, (int)scaledHp);
                attack = (int)scaledAttack;
            }

            string source = testDiceIds != null
                ? "테스트용 ID 지정"
                : monster.diceIds != null && monster.diceIds.Length > 0
                    ? "몬스터 고정 목록"
                    : "EnemyDiceRate 전투 시작 추첨";

            string phaseName = phase == LoopPhase.Start
                ? "시작"
                : phase == LoopPhase.MidBoss
                    ? "중간 보스 이후"
                    : "최종 보스 이후";

            // 테스트 도구로 턴당 굴림 횟수를 줄였으면 적도 같은 횟수만 굴린다
            int maxRolls = Math.Min(config.maxRollDice, DiceHero.GameSystem.Dice.DiceRoller.MaxRollsPerTurn);

            string summary =
                $"{monster.name} [{monster.id}] · HP {hp} · 공격력 {attack} · 치유력 {healPower}\n" +
                $"루프 {loop} / {phaseName} · 목표 {target} · 한 번에 1개 · 턴당 최대 {maxRolls}회 · 강화 {(applyLoopScaling ? "적용" : "미적용")}\n" +
                $"주사위 구성 : {source}\n" +
                string.Join("\n", diceDescriptions);

            if (repaired)
                summary += "\n[주사위 구성 보정] 모두 마이너스 주사위여서 첫 번째를 일반 주사위로 교체했습니다.";

            if (monster.tier == MonsterTier.Boss)
                summary += "\n보스 고유 디버프는 아직 자동 적용하지 않습니다.";

            return new EnemyBattleData(monster.id, monster.name, hp, attack, target, maxRolls, config.enemyHealHpRatio, definitions, summary, healPower);
        }

        private static DiceData[] LoadDiceData(List<string> ids)
        {
            DiceData[] result = new DiceData[ids.Count];

            for (int i = 0; i < ids.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(ids[i]))
                    throw new ArgumentException("주사위 ID가 비어 있습니다.");

                ids[i] = ids[i].Trim();
                result[i] = LoadValidDice(ids[i]);
            }

            return result;
        }

        private static DiceData LoadValidDice(string id)
        {
            DiceData data = GameData.GetDice(id);

            if (data == null)
                throw new ArgumentException($"주사위를 찾을 수 없습니다 : {id}");

            if (!data.enabled)
                throw new ArgumentException($"비활성 주사위입니다 : {data.id}");

            if (data.usableBy != UsableBy.Enemy && data.usableBy != UsableBy.Both)
                throw new ArgumentException($"적이 사용할 수 없는 주사위입니다 : {data.id}");

            if (data.effectType == DiceEffectType.Gold)
                throw new NotSupportedException($"아직 지원하지 않는 적 주사위 효과입니다 : {data.id} / {data.effectType}");

            if (data.faces == null || data.faces.Length == 0)
                throw new ArgumentException($"주사위 눈금이 비어 있습니다 : {data.id}");

            if (data.perBattleLimit < 0)
                throw new ArgumentOutOfRangeException(nameof(data.perBattleLimit));

            return data;
        }

        // 무작위 구성에만 적용한다.
        private static bool RepairAllNegativeDice(List<string> ids, DiceData[] diceData)
        {
            for (int i = 0; i < diceData.Length; i++)
            {
                int[] faces = diceData[i].faces;

                for (int j = 0; j < faces.Length; j++)
                {
                    if (faces[j] >= 0)
                        return false;
                }
            }

            DiceData replacement = LoadValidDice("DICE_NORMAL");
            bool hasPositiveFace = false;

            for (int i = 0; i < replacement.faces.Length; i++)
            {
                if (replacement.faces[i] > 0)
                {
                    hasPositiveFace = true;
                    break;
                }
            }

            if (!hasPositiveFace)
                throw new ArgumentException("DICE_NORMAL에 양수 눈금이 필요합니다.");

            // 반환받은 목록만 바꾸므로 데이터 에셋은 변경되지 않는다.
            ids[0] = replacement.id;
            diceData[0] = replacement;

            return true;
        }

        private static EnemyDiceDefinition[] BuildDiceDefinitions(List<string> ids, DiceData[] diceData, out string[] diceDescriptions)
        {
            EnemyDiceDefinition[] definitions = new EnemyDiceDefinition[ids.Count];
            diceDescriptions = new string[ids.Count];

            for (int i = 0; i < ids.Count; i++)
            {
                DiceData data = diceData[i];

                int duplicates = 0;
                int occurrence = 0;

                for (int j = 0; j < ids.Count; j++)
                {
                    if (string.Equals(ids[j]?.Trim(), data.id, StringComparison.Ordinal))
                    {
                        duplicates++;

                        if (j < i)
                            occurrence++;
                    }
                }

                string displayName = duplicates > 1
                    ? $"{data.name} {(char)('A' + occurrence)}"
                    : data.name;

                bool canChooseValue = data.effectType == DiceEffectType.Choose;

                bool hasFateEffect = data.effectType == DiceEffectType.Fate;
                bool copiesLastFace = data.effectType == DiceEffectType.CopyLastFace;
                definitions[i] = new EnemyDiceDefinition(data.id, displayName, data.faces, canChooseValue, data.perBattleLimit, hasFateEffect, DiceDefinitions.ToRollEffect(data.effectType));

                diceDescriptions[i] =
                    $"{displayName} [{data.id}] · 눈금 {(hasFateEffect ? "목표와 현재 합의 차이" : copiesLastFace ? "직전 확정 눈금" : string.Join(", ", data.faces))} · " +
                    $"{(hasFateEffect ? "운명" : copiesLastFace ? "거울" : canChooseValue ? "값 선택형" : "무작위")} · " +
                    $"전투당 제한 {(data.perBattleLimit == 0 ? "없음" : data.perBattleLimit.ToString())}";
            }

            return definitions;
        }
    }
}
