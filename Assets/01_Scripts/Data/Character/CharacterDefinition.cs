using UnityEngine;

namespace Data
{
    public enum CharacterUnlockKind : byte
    {
        Default = 0,     // 처음부터 열려 있음
        BestScore = 1,   // 최고 점수가 UnlockScore 이상이면 열림 (타이틀 패널을 열 때 확인)
        Manual = 2,      // 코드에서 CharacterUnlocks.Unlock(id)를 불러 열어 줌 (보스 처치 등 원하는 곳에서)
        LoopClear = 3,   // UnlockScore번째 루프까지 클리어하면 열림
        MaxDamage = 4,   // 한 번에 준 피해가 UnlockScore 이상이면 열림
        Ending = 5       // 엔딩에 도달하면 열림 (UnlockScore는 쓰지 않음)
    }

    /// <summary>플레이 가능한 캐릭터 1명. Project 창 우클릭 → Create → DiceHero → Character 로 만든다.</summary>
    [CreateAssetMenu(menuName = "DiceHero/Character", fileName = "Character_New")]
    public sealed class CharacterDefinition : ScriptableObject
    {
        [Header("기본")]
        [Tooltip("저장·해금에 쓰는 고유 ID. 한 번 정하면 바꾸지 않는다. 비우면 에셋 이름을 쓴다.")]
        [SerializeField] private string _id = "";
        [SerializeField] private string _displayName = "이름";
        [SerializeField] private Sprite _portrait;

        [Header("시작 능력치")]
        [SerializeField, Min(1)] private int _hp = 100;
        [SerializeField, Min(0)] private int _atk = 0;
        [Tooltip("DP = 런 시작 Dopa")]
        [SerializeField, Min(0)] private int _dp = 0;

        [Header("시작 주사위")]
        [Tooltip("Dice 시트의 ID를 칸 순서대로 (같은 주사위를 두 개 주려면 두 번 적는다). 비우면 GameConfig의 기본 시작 주사위. 시작 슬롯 수(기본 3)를 넘는 것은 무시된다.")]
        [SerializeField] private string[] _startDice = new string[0];

        [Header("해금")]
        [SerializeField] private CharacterUnlockKind _unlockKind = CharacterUnlockKind.Default;
        [Tooltip("해금에 필요한 값. BestScore = 최고 점수(클리어한 노드 수) / LoopClear = 클리어한 루프 / MaxDamage = 한 번에 준 피해")]
        [SerializeField, Min(0)] private int _unlockScore = 0;
        [Tooltip("잠겨 있을 때 빨간 글씨로 보여 줄 해금 조건 문구")]
        [SerializeField, TextArea(1, 3)] private string _unlockHint = "";

        public string Id => string.IsNullOrEmpty(_id) ? name : _id;
        public string DisplayName => _displayName;
        public Sprite Portrait => _portrait;
        public int Hp => _hp;
        public int Atk => _atk;
        public int Dp => _dp;
        public string[] StartDice => _startDice;
        public CharacterUnlockKind UnlockKind => _unlockKind;
        public int UnlockScore => _unlockScore;
        public string UnlockHint => _unlockHint;

        public CharacterStartStats ToStartStats() => new CharacterStartStats(Id, _hp, _atk, _dp, _startDice);
    }
}
