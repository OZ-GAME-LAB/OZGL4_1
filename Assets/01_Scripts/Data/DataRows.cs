using System;
using DiceHero.GameSystem.Items;
using UnityEngine;

namespace Data
{
    /// <summary>테이블에서 행을 찾을 때 쓰는 키. 대부분 시트의 Id 컬럼.</summary>
    public interface IDataRow
    {
        string Key { get; }
    }

    // 시트 한 행 = 클래스 하나. 필드 이름은 시트 컬럼명을 camelCase로 바꾼 것.

    [Serializable]
    public class DiceData : IDataRow
    {
        public string id;
        public string name;
        public int[] faces;
        public Grade grade;
        public UsableBy usableBy;
        public DiceEffectType effectType;
        public int perBattleLimit;          // 0 = 무제한
        public bool inRewardPool;           // 보상·상점에 나오는지
        public bool enabled;
        [TextArea] public string desc;

        public string Key => id;
    }

    [Serializable]
    public class MonsterData : IDataRow
    {
        public string id;
        public string name;
        public MonsterTier tier;
        public int hp;
        public int atk;
        public int heal;
        public string[] diceIds;            // 채우면 고정 주사위, 비우면 EnemyDiceRate 확률 배분 (GameData.GetEnemyDice)
        public string spriteKey;
        public bool enabled;
        [TextArea] public string desc;

        public string Key => id;
    }

    [Serializable]
    public class BossDebuffData : IDataRow
    {
        public string id;
        public string bossId;
        public DebuffType debuffType;
        public float param;
        public SpawnConditionType conditionType;
        public int conditionValue;
        public bool enabled;
        [TextArea] public string desc;

        public string Key => id;
    }

    [Serializable]
    public class RewardData : IDataRow
    {
        public string id;
        public string name;
        public RewardType type;
        public int amount;                  // type이 Dice가 아닐 때의 수치
        public bool isPercent;              // 체력 회복 전용: amount가 최대 체력의 % (시트 Value에 "40%"처럼 적는다)
        public Grade diceGrade;             // type이 Dice일 때 지급할 주사위 등급, Item일 때 지급할 유물 등급 (Epic / Legend)
        public Grade grade;
        public int weight;
        public bool inShop;
        public bool enabled;
        [TextArea] public string desc;

        public string Key => id;

        /// <summary>체력 회복 보상이 실제로 채워 주는 양 (비율이면 소수점 올림).</summary>
        public int GetHealAmount(int maxHp) => isPercent ? (maxHp * amount + 99) / 100 : amount;
    }

    /// <summary>등급별 보상 확률 (%, 합 100). 1.5처럼 소수도 된다.</summary>
    [Serializable]
    public class DropRateData : IDataRow
    {
        public DropSource source;
        public float common;
        public float rare;
        public float epic;
        public float legend;
        [TextArea] public string desc;

        public string Key => source.ToString();

        public float Sum => common + rare + epic + legend;

        public float GetRate(Grade grade) => grade switch
        {
            Grade.Common => common,
            Grade.Rare => rare,
            Grade.Epic => epic,
            Grade.Legend => legend,
            _ => 0f,
        };

        /// <summary>0~1 난수로 등급 하나를 고른다. 확률이 0인 등급은 나오지 않는다.</summary>
        public Grade Pick(float random01)
        {
            float roll = random01 * Sum;
            Grade last = Grade.Common;
            foreach (Grade grade in GradeOrder.LowToHigh)
            {
                float rate = GetRate(grade);
                if (rate <= 0f) continue;
                if (roll < rate) return grade;
                roll -= rate;
                last = grade;
            }
            return last;
        }
    }

    [Serializable]
    public class ShopData : IDataRow
    {
        public Grade grade;
        public int count;
        public int priceMin;
        public int priceMax;
        [TextArea] public string desc;

        public string Key => grade.ToString();
    }

    [Serializable]
    public class TargetStageData : IDataRow
    {
        public int stage;
        public LoopPhase phase;     // 이 단계가 시작되는 지점
        public int target;
        [TextArea] public string desc;

        public string Key => stage.ToString();
    }

    [Serializable]
    public class LoopScalingData : IDataRow
    {
        public int loop;
        public float hpMul;
        public int normalAtkAdd;
        public int midBossAtkAdd;
        public int bossAtkAdd;
        public int normalHealAdd;
        public int midBossHealAdd;
        public int bossHealAdd;
        public float atkMul;
        [TextArea] public string desc;

        public string Key => loop.ToString();
    }

    [Serializable]
    public class EnemyDiceRateData : IDataRow
    {
        public MonsterTier tier;
        public int minLoop;
        public bool hasGradeRanges;
        public bool hasGradeWeights;
        public int commonWeight, rareWeight, epicWeight, legendWeight;
        public int commonMin, commonMax;
        public int rareMin, rareMax;
        public int epicMin, epicMax;
        public int legendMin, legendMax;
        public int common;
        public int rare;
        public int legend;
        public int diceCount;
        public int diceCountAfterMidBoss;
        [TextArea] public string desc;

        public string Key => $"{tier}:{Math.Max(1, minLoop)}";
    }

    /// <summary>유물 한 종류. 효과 자체는 코드(ItemKind)에 있고, 시트에서는 이름·수치·등급·문구를 정한다.</summary>
    [Serializable]
    public class ItemData : IDataRow
    {
        public string id;                   // 저장 파일에 남는 값. 한번 정하면 바꾸지 않는다
        public string name;
        public ItemKind kind;
        public int value;                   // 효과 수치 (종류마다 의미가 다름)
        public int cooldown;                // 발동 후 쉬는 노드 수. 0 = 없음
        public Grade grade;
        public bool enabled;
        [TextArea] public string desc;      // {0} = value, {1} = cooldown

        public string Key => id;
    }

    [Serializable]
    public class StoryData : IDataRow
    {
        public string id;
        public StoryType type;
        public int order;
        [TextArea] public string text;

        public string Key => id;
    }
}
