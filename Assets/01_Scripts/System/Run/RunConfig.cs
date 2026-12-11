namespace DiceHero.GameSystem.Run
{
    /// <summary>보스 한 종류의 등장 조건. 기획서 8-1: 릴리트(소지 주사위 2개 이상), 루시퍼(3번째 루프 이상 + 3개 이상).</summary>
    public readonly struct BossEntry
    {
        public readonly int BossId;
        public readonly int MinLoop;
        public readonly int MinDiceCount;
        public BossEntry(int bossId, int minLoop = 1, int minDiceCount = 0) { BossId = bossId; MinLoop = minLoop; MinDiceCount = minDiceCount; }
    }

    /// <summary>런 규칙 수치. Data 파트가 시트 값으로 채울 수 있고, 지금은 CreateDefault()가 기획서 값을 쓴다.</summary>
    public sealed class RunConfig
    {
        // 루프 구성 (기획서 3-2, 8-2, 7-3)
        public int NormalBattleMin = 6, NormalBattleMax = 7;
        public int MidBossMin = 1, MidBossMax = 2;
        public int ShopMin = 1, ShopMax = 2;
        public int LoopsForEnding = 3;

        // 목표 숫자 (기획서 4-3)
        public int TargetEarly = 11, TargetMid = 16, TargetFinal = 21;

        // 루프가 반복될 때마다 적 HP/공격력 증가율(%p). 기획서에 수치가 없어 임시값 — 밸런싱 필요
        public int EnemyScalePercentPerLoop = 20;

        // 시작 스탯 (기획서 4-1)
        public int StartHp = 100, StartAttack = 0, StartCounterCapacity = 1;

        public BossEntry[] Bosses;

        public bool IsValid()
            => NormalBattleMin >= 1 && NormalBattleMax >= NormalBattleMin
               && MidBossMin >= 0 && MidBossMax >= MidBossMin
               && ShopMin >= 0 && ShopMax >= ShopMin
               && NormalBattleMin + MidBossMin + ShopMin >= 3
               && LoopsForEnding >= 1 && StartHp >= 1
               && Bosses != null && Bosses.Length > 0;

        /// <summary>BossId는 임시 번호(적 AI/데이터 담당의 실제 id로 교체): 1 마몬, 2 아바돈, 3 사탄, 4 릴리트, 5 벨페고르, 6 루시퍼.</summary>
        public static RunConfig CreateDefault()
        {
            return new RunConfig
            {
                Bosses = new[]
                {
                    new BossEntry(1),                                  // 탐욕의 징수원 마몬
                    new BossEntry(2),                                  // 침묵의 심판관 아바돈
                    new BossEntry(3),                                  // 666의 악마 사탄
                    new BossEntry(4, minLoop: 1, minDiceCount: 2),     // 속박의 마녀 릴리트
                    new BossEntry(5),                                  // 환영의 군주 벨페고르
                    new BossEntry(6, minLoop: 3, minDiceCount: 3),     // 세뇌의 악마 루시퍼
                }
            };
        }
    }
}
