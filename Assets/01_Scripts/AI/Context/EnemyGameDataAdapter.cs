using System;
using System.Collections.Generic;
using Data;

namespace AI
{
    // 데이터 조회는 GameData를 통해서만 수행한다. 데이터 에셋은 변경하지 않는다.
    public static class EnemyGameDataAdapter
    {
        public static EnemyBattleData Load(string monsterId, int loop, LoopPhase phase, bool applyLoopScaling = false, string[] testDiceIds = null)
        {
            if (!GameData.IsReady) throw new InvalidOperationException("GameData 초기화가 필요합니다. 테스트의 Database 또는 GameDataLoader를 연결하세요.");
            if (string.IsNullOrWhiteSpace(monsterId)) throw new ArgumentException("몬스터 ID를 입력하세요.");
            if (loop < 1 || !Enum.IsDefined(typeof(LoopPhase), phase)) throw new ArgumentException("루프와 진행 단계를 확인하세요.");

            MonsterData monster = GameData.GetMonster(monsterId.Trim());
            if (monster == null) throw new ArgumentException($"몬스터를 찾을 수 없습니다 : {monsterId}");
            if (!monster.enabled) throw new ArgumentException($"비활성 몬스터입니다 : {monster.id}");
            if (monster.hp <= 0 || monster.atk < 0) throw new ArgumentException("몬스터 HP와 공격력을 확인하세요.");

            GameConfig config = GameData.Config;
            if (config.maxRollDice < 1 || config.maxRollDice > 3) throw new ArgumentException("현재 AI는 한 번에 1~3개 굴리기를 지원합니다. Config의 MaxRollDice를 확인하세요.");
            if (!(config.enemyHealHpRatio >= 0f && config.enemyHealHpRatio <= 1f)) throw new ArgumentException("Config의 EnemyHealHpRatio를 확인하세요.");

            int target = GameData.GetTargetNumber(loop, phase);
            if (target <= 0) throw new ArgumentException("목표 숫자는 0보다 커야 합니다.");
            bool afterMidBoss = phase >= LoopPhase.MidBoss;
            List<string> ids = testDiceIds == null ? GameData.GetEnemyDice(monster, afterMidBoss) : new List<string>(testDiceIds);
            if (ids.Count == 0 || ids.Count > config.maxSlot) throw new ArgumentException("몬스터 주사위가 비어 있거나 최대 슬롯 수를 초과했습니다.");

            EnemyDiceDefinition[] definitions = new EnemyDiceDefinition[ids.Count];
            List<string> diceDescriptions = new List<string>();
            for (int i = 0; i < ids.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(ids[i])) throw new ArgumentException("주사위 ID가 비어 있습니다.");
                ids[i] = ids[i].Trim();
                DiceData data = GameData.GetDice(ids[i]);
                if (data == null) throw new ArgumentException($"주사위를 찾을 수 없습니다 : {ids[i]}");
                if (!data.enabled) throw new ArgumentException($"비활성 주사위입니다 : {data.id}");
                if (data.usableBy != UsableBy.Enemy && data.usableBy != UsableBy.Both) throw new ArgumentException($"적이 사용할 수 없는 주사위입니다 : {data.id}");
                if (data.effectType != DiceEffectType.None && data.effectType != DiceEffectType.Choose) throw new NotSupportedException($"아직 지원하지 않는 적 주사위 효과입니다 : {data.id} / {data.effectType}");

                int duplicates = 0, occurrence = 0;
                for (int j = 0; j < ids.Count; j++)
                {
                    if (string.Equals(ids[j]?.Trim(), data.id, StringComparison.Ordinal))
                    {
                        duplicates++;
                        if (j < i) occurrence++;
                    }
                }
                string displayName = duplicates > 1 ? $"{data.name} {(char)('A' + occurrence)}" : data.name;
                definitions[i] = new EnemyDiceDefinition(data.id, displayName, data.faces, data.effectType == DiceEffectType.Choose, data.perBattleLimit);
                diceDescriptions.Add($"{displayName} [{data.id}] · 눈금 {string.Join(", ", data.faces)} · {(data.effectType == DiceEffectType.Choose ? "값 선택형" : "무작위")} · 전투당 제한 {(data.perBattleLimit == 0 ? "없음" : data.perBattleLimit.ToString())}");
            }

            float hpMul = 1f, atkMul = 1f;
            if (applyLoopScaling) (hpMul, atkMul) = GameData.GetLoopScaling(loop);
            int hp = ScaleStat(monster.hp, hpMul, true);
            int attack = ScaleStat(monster.atk, atkMul, false);
            string source = testDiceIds != null ? "테스트용 ID 지정" : monster.diceIds != null && monster.diceIds.Length > 0 ? "몬스터 고정 목록" : "EnemyDiceRate 전투 시작 추첨";
            string phaseName = phase == LoopPhase.Start ? "시작" : phase == LoopPhase.MidBoss ? "중간 보스 이후" : "최종 보스 이후";
            string summary = $"{monster.name} [{monster.id}] · HP {hp} · 공격력 {attack}\n루프 {loop} / {phaseName} · 목표 {target} · 한 번에 최대 {config.maxRollDice}개 · 굴리기 저체력 기준 {config.enemyHealHpRatio:P0}\n주사위 구성 : {source}\n{string.Join("\n", diceDescriptions)}";
            if (monster.tier == MonsterTier.Boss) summary += "\n보스 고유 디버프는 아직 자동 적용하지 않습니다.";
            return new EnemyBattleData(monster.id, monster.name, hp, attack, target, config.maxRollDice, config.enemyHealHpRatio, definitions, summary);
        }

        private static int ScaleStat(int value, float multiplier, bool hp)
        {
            if (!(multiplier > 0f) || float.IsInfinity(multiplier)) throw new ArgumentException("루프 강화 배율이 올바르지 않습니다.");
            double scaled = Math.Round(value * (double)multiplier, MidpointRounding.AwayFromZero);
            if (scaled > int.MaxValue) throw new OverflowException("강화된 스탯이 int 범위를 초과했습니다.");
            return Math.Max(hp ? 1 : 0, (int)scaled);
        }
    }
}
