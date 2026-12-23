namespace DiceHero.GameSystem.Reward
{
    // 보상 표 / 등급 확률 / 후보(RewardOffer) / 추첨 / 반영은 Data 파트가 맡는다:
    //   Data.RewardOffer, Data.RewardRoller.Roll / Apply, 시트 Reward·DropRate 탭.
    // 여기는 보상 "선택 흐름"(RewardFlow)에 필요한 것만 둔다.

    public enum RewardSource : byte { NormalBattle = 0, MidBoss = 1, FinalBoss = 2 }

    public enum RewardPhase : byte { Idle = 0, Offering = 1, AwaitingReplace = 2, Done = 3 }

    public enum RewardError : byte
    {
        None = 0,
        WrongPhase,
        InvalidIndex,
        Unavailable,   // 이미 상한이거나 데이터가 없어 적용 불가
        InvalidSlot,
        NoReroll       // 남은 보상 리롤이 없다
    }



    public static class RewardRules
    {
        public const int OfferCount = 3;
    }
}