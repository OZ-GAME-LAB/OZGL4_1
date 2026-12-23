using System;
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
        public Grade diceGrade;             // type이 Dice일 때 지급할 주사위 등급
        public Grade grade;
        public int weight;
        public bool inShop;
        public bool enabled;
        [TextArea] public string desc;

        public string Key => id;
    }

    [Serializable]
    public class DropRateData : IDataRow
    {
        public DropSource source;
        public int common;
        public int rare;
        public int legend;
        [TextArea] public string desc;

        public string Key => source.ToString();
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
        public float atkMul;
        [TextArea] public string desc;

        public string Key => loop.ToString();
    }

    [Serializable]
    public class EnemyDiceRateData : IDataRow
    {
        public MonsterTier tier;
        public int common;
        public int rare;
        public int legend;
        public int diceCount;
        public int diceCountAfterMidBoss;
        [TextArea] public string desc;

        public string Key => tier.ToString();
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
