using Data;

namespace DiceHero.GameSystem.Run
{
    /// <summary>
    /// 루프 구성 수치. 보통은 FromGameData()로 시트 Config 탭 값을 쓴다 (테스트에서는 직접 만들어도 된다).
    /// 목표 숫자는 TargetStage 탭, 보스 등장 조건은 BossDebuff 탭, 적 주사위 수는 EnemyDiceRate 탭,
    /// 시작 스탯은 Config 탭(RunState.CreateNew)이 맡는다.
    /// </summary>
    public sealed class RunConfig
    {
        
        public int NormalBattleMin = 6, NormalBattleMax = 7;
        public int MidBossMin = 1, MidBossMax = 2;
        public int ShopMin = 1, ShopMax = 2;
        public int LoopsForEnding = 3;

       

        public bool IsValid()
            => NormalBattleMin >= 1 && NormalBattleMax >= NormalBattleMin
               && MidBossMin >= 0 && MidBossMax >= MidBossMin
               && ShopMin >= 0 && ShopMax >= ShopMin
               && NormalBattleMin + MidBossMin + ShopMin >= 3
             && LoopsForEnding >= 1;

        /// <summary>시트 Config 탭 값으로 만든다.</summary>
        public static RunConfig FromGameData()
        {
            var c = GameData.Config;
            return new RunConfig
            {
                NormalBattleMin = c.normalBattleMin,
                NormalBattleMax = c.normalBattleMax,
                MidBossMin = c.midBossMin,
                MidBossMax = c.midBossMax,
                ShopMin = c.shopMin,
                ShopMax = c.shopMax,
                LoopsForEnding = c.endingLoop,
            };
        }
    }
}
