namespace DiceHero.GameSystem.Audio
{
    /// <summary>
    /// 효과음 종류. 어떤 파일을 쓸지는 AudioTable 에셋에서 정한다 (비워 두면 무음).
    /// 표에 번호로 저장되므로 이미 있는 번호는 바꾸지 않는다. 새 종류는 빈 번호로 추가하고
    /// Tools → Audio → 사운드 표 만들기·갱신을 실행하면 표에 칸이 생긴다.
    /// </summary>
    public enum SfxId
    {
        None = 0,

        // 공통 UI
        Hover = 1,
        Click = 2,
        Confirm = 3,
        Cancel = 4,
        Deny = 5,
        PopupOpen = 6,
        PopupClose = 7,
        SliderTick = 8,
        CardSelect = 9,

        // 타이틀 · 인트로
        TitleLogo = 10,
        TitleButton = 11,
        GameStart = 12,
        IntroType = 13,

        // 상점
        ShopEnter = 20,
        ShopLeave = 21,
        ShopBuy = 22,
        ShopReroll = 23,

        // 보상
        RewardOpen = 40,
        RewardDice = 41,
        RewardStatUp = 42,
        RewardHeal = 43,
        GoldGain = 44,

        // 전투
        DiceSelect = 60,
        DiceRoll = 61,
        DiceLand = 62,
        TotalUpdate = 63,
        Stop = 64,
        TotalReveal = 65,
        PlayerBlackjack = 66,
        EnemyBlackjack = 67,
        Bust = 68,
        ActionCardsOpen = 69,
        ActionSelect = 70,
        ActionReveal = 71,
        ComboApply = 72,
        EnemyHit = 73,
        PlayerHit = 74,
        Heal = 75,
        CounterBlock = 76,
        CounterMiss = 77,

        // 진행
        BattleEnter = 90,
        BossEnter = 91,
        EnemyDie = 92,
        BattleWin = 93,
        LoopStart = 94,
        GameOver = 95,
    }

    /// <summary>배경음 종류. 번호 규칙은 SfxId와 같다.</summary>
    public enum BgmId
    {
        None = 0,
        Title = 1,
        Intro = 2,
        Battle = 3,
        MidBoss = 4,
        Boss = 5,
        Shop = 6,
        GameOver = 7,
        Ending = 8,
    }
}
