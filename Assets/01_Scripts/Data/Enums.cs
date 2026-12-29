namespace Data
{
    // 구글 시트 드롭다운 값과 이름이 같아야 한다. 이름을 바꾸면 시트도 같이 바꿀 것.

    public enum Grade { Common, Rare, Legend, Epic }

    /// <summary>
    /// 등급의 낮은 순서. Epic(영웅)은 저장된 번호를 지키려고 enum 맨 뒤에 있으므로,
    /// 등급을 비교하거나 정렬할 때는 (int)grade 대신 Rank()를 쓴다.
    /// </summary>
    public static class GradeOrder
    {
        /// <summary>일반 → 희귀 → 영웅 → 전설. 읽기 전용.</summary>
        public static readonly Grade[] LowToHigh = { Grade.Common, Grade.Rare, Grade.Epic, Grade.Legend };

        /// <summary>일반 0, 희귀 1, 영웅 2, 전설 3.</summary>
        public static int Rank(this Grade grade) => System.Array.IndexOf(LowToHigh, grade);
    }

    public enum UsableBy { Player, Enemy, Both }

    public enum DiceEffectType { None, Gold, Choose, Fate, GrowFaces, DecayFaces, CopyLastFace, ClampToTarget, SelfDamageOnRoll, SwapTotals, StealTotal, BonusRollOnSix, BlackjackDamageBoost, ChooseFromTwoRolls, AdjustFaceDownOne, HealPowerBoost, AttackPowerBoost }

    public enum MonsterTier { Normal, MidBoss, Boss }

    public enum RewardType { Dice, SlotUp, AtkUp, MaxHpUp, Gold, CounterUp, Heal, RerollUp, HealUp, ItemSlotUp, Item }   // RerollUp: 보상 리롤 횟수 +amount / ItemSlotUp: 유물 칸 +amount (최대 5) / Item: 유물 (Value = 유물 등급 Epic·Legend)

    public enum DebuffType
    {
        AtkDown,                    // Param = 감소량 (공격력 최솟값 0)
        BanCounter,
        ForceBustOnMultipleOf6,
        SealRandomDice,
        HideFaces,
        ForceRollUntilBlackjack,
        CounterWeakness,          // 카운터(반사) 외의 피해는 1로 고정되는 적 (Param 사용 안 함)
        InvertHealAttack            // 공격은 적 회복, 회복은 적 피해가 되는 적 (Param 사용 안 함)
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

    /// <summary>
    /// Story 탭 Type. Intro / Ending / Question = 인트로·엔딩,
    /// Shop* = 상점 주인 대사 (같은 종류가 여러 줄이면 무작위 한 줄, Order는 쓰지 않음).
    /// </summary>
    public enum StoryType
    {
        Intro, Ending, Question,
        ShopEnter,       // 상점에 들어왔을 때
        ShopBuy,         // 구매에 성공했을 때
        ShopNotEnough,   // DP가 모자랄 때 (품목·다시 굴리기)
        ShopSoldOut,     // 품절 품목을 눌렀을 때
        ShopNotUseful,   // 지금 사도 효과 없는 품목을 눌렀을 때 (HP 가득, 카운터·슬롯 최대 등)
        ShopReroll,      // 다시 굴리기에 성공했을 때
        Tutorial,        // 튜토리얼 대사 (ID: TUT_01 ~ TUT_15, 없는 ID는 코드의 기본 문구)
    }
}
