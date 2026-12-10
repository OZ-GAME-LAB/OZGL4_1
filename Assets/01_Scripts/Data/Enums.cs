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
        AtkDown,                    // Param = 감소량 (공격력 최솟값 0)
        BanCounter,
        ForceBustOnMultipleOf6,
        SealRandomDice,
        HideFaces,
        ForceRollUntilBlackjack
    }

    public enum SpawnConditionType { None, MinDiceCount, MinLoop }

    /// <summary>루프 안에서 어디까지 왔는지. 목표 숫자 단계 기준 (기획서 4-3).</summary>
    public enum LoopPhase
    {
        Start,      // 루프 시작 ~ 중간 보스 조우 전
        MidBoss,    // 중간 보스 조우 ~ 최종 보스 조우 전
        Boss        // 최종 보스 조우 이후 (2루프부터는 항상 이 단계)
    }

    public enum DropSource { Normal, MidBoss, Boss }

    /// <summary>루프 안의 노드 종류 (기획서 3-2).</summary>
    public enum NodeType { Battle, MidBoss, Shop, Boss }

    public enum StoryType { Intro, Ending, Question }
}
