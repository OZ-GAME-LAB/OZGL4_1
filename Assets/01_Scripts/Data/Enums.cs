namespace Data
{
    // 구글 시트 드롭다운 값과 이름이 같아야 한다. 이름을 바꾸면 시트도 같이 바꿀 것.

    public enum Grade { Common, Rare, Legend }

    public enum UsableBy { Player, Enemy, Both }

    public enum DiceEffectType { None, Gold, Choose }

    public enum MonsterTier { Normal, MidBoss, Boss }

    public enum RewardType { Dice, SlotUp, AtkUp, MaxHpUp, Gold, CounterUp, Heal }

    public enum DebuffType
    {
        AtkMultiplierDown,
        BanCounter,
        ForceBustOnMultipleOf6,
        SealRandomDice,
        HideFaces,
        ForceRollUntilBlackjack
    }

    public enum SpawnConditionType { None, MinDiceCount, MinLoop }

    public enum StageConditionType { NodeIndex, Loop }

    public enum DropSource { Normal, MidBoss, Boss }

    public enum StoryType { Intro, Ending, Question }
}
