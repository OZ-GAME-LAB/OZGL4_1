namespace Data
{
    /// <summary>캐릭터 선택 결과. 새 런을 만들 때 Config의 시작 값 대신 쓰인다 (타이틀 → 게임 씬으로 RunLaunch가 전달).</summary>
    public readonly struct CharacterStartStats
    {
        public readonly string Id;
        public readonly int Hp;
        public readonly int Atk;
        public readonly int Dp;   // 시작 Dopa

        public CharacterStartStats(string id, int hp, int atk, int dp)
        {
            Id = id; Hp = hp; Atk = atk; Dp = dp;
        }
    }
}
