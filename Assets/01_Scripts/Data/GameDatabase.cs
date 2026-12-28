using UnityEngine;

namespace Data
{
    /// <summary>
    /// 모든 데이터 테이블을 한곳에 묶은 에셋 (Assets/03_Data/DT_GameDatabase.asset).
    /// 임포터가 자동으로 참조를 채운다. 게임 코드는 이 에셋 하나만 들고 있으면 된다.
    /// </summary>
    public class GameDatabase : ScriptableObject
    {
        public GameConfig config;
        public DiceTable dice;
        public MonsterTable monsters;
        public BossDebuffTable bossDebuffs;
        public RewardTable rewards;
        public DropRateTable dropRates;
        public ShopTable shop;
        public TargetStageTable targetStages;
        public LoopScalingTable loopScaling;
        public EnemyDiceRateTable enemyDiceRates;
        public StoryTable story;
        public ItemTable items;
    }
}
