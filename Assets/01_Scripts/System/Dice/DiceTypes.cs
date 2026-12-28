using System;

namespace DiceHero.GameSystem.Dice
{
    public enum DiceRollMode : byte
    {
        Random = 0,   // 눈 구성 중 무작위
        Choose = 1    // 내맘대로/에이스: 눈 구성 중 하나를 골라서 결정 후 던짐
    }

    public enum DiceEffect : byte
    {
        None = 0,
        GoldOnRoll = 1,  // 황금 주사위: 나온 눈의 값만큼 골드 증감 (눈 값은 총합에도 더해짐)
        Fate = 2,
        GrowFaces = 3,
        DecayFaces = 4,
        CopyLastFace = 5,
        ClampToTarget = 6,
        SelfDamageOnRoll = 7,
        SwapTotals, StealTotal, BonusRollOnSix, BlackjackDamageBoost,
        ChooseFromTwoRolls, AdjustFaceDownOne, HealPowerBoost, AttackPowerBoost
    }

    public enum DiceRollError : byte
    {
        None = 0,
        Stopped,
        NoSelection,
        TooManyDice,
        InvalidSlot,
        DuplicateSlot,
        AlreadyRolledThisTurn,
        Sealed,
        UsageLimitReached,
        InvalidChoice,
        TooManyRolls,    // 이번 턴 굴림 횟수(최대 3회)를 모두 사용
        InvalidTarget,
        NoPreviousFace,
        ChoiceRequired
    }

    /// <summary>
    /// 주사위 한 종류의 불변 정의. ScriptableObject(Data 파트)에서 변환해 만든다.
    /// 얻는 법: Data.DiceDefinitions.Get("DICE_NORMAL")
    /// </summary>
    public sealed class DiceDefinition
    {
        public readonly string Id;   // Dice 탭의 ID (DICE_NORMAL 등)
        public readonly DiceRollMode Mode;
        public readonly DiceEffect Effect;
        public readonly int MaxUsesPerBattle;   // 0 = 무제한
        private readonly int[] _faces;

        public DiceDefinition(string id, int[] faces, DiceRollMode mode = DiceRollMode.Random,
                              DiceEffect effect = DiceEffect.None, int maxUsesPerBattle = 0)
        {
            if (faces == null || faces.Length == 0)
                throw new ArgumentException("주사위 눈 구성은 비어 있을 수 없습니다.", nameof(faces));

            Id = id; Mode = mode; Effect = effect; MaxUsesPerBattle = maxUsesPerBattle;
            _faces = (int[])faces.Clone();   // 방어적 복사: 외부 배열 수정으로 정의가 바뀌지 않게
        }

        public int FaceCount => _faces.Length;
        public int GetFace(int index) => _faces[index];

        public int IndexOfFace(int value)
        {
            for (int i = 0; i < _faces.Length; i++)
                if (_faces[i] == value) return i;
            return -1;
        }

       
    }

    /// <summary>인벤토리의 한 칸. 같은 종류를 여러 개 가져도 칸마다 독립된 전투별 상태를 가진다.</summary>
    public sealed class DiceSlot
    {
        public readonly DiceDefinition Definition;
        public int UsesThisBattle;
        public bool Sealed;   // 속박의 마녀 디버프

        public DiceSlot(DiceDefinition definition) { Definition = definition; }

        public bool UsageLimitReached
            => Definition.MaxUsesPerBattle > 0 && UsesThisBattle >= Definition.MaxUsesPerBattle;

        public void ResetBattleState() { UsesThisBattle = 0; Sealed = false; }
    }

    /// <summary>굴릴 주사위 선택. Choose 모드 주사위는 ChosenValue 필수.</summary>
    public readonly struct DiceSelection
    {
        public readonly int SlotIndex;
        public readonly int ChosenValue;
        public DiceSelection(int slotIndex, int chosenValue = 0) { SlotIndex = slotIndex; ChosenValue = chosenValue; }
    }

    public readonly struct DiceFaceResult
    {
        public readonly int SlotIndex;
        public readonly string DefinitionId;
        public readonly int FaceIndex;
        public readonly int Value;
        public readonly int GoldDelta;

        public DiceFaceResult(int slotIndex, string definitionId, int faceIndex, int value, int goldDelta)
        { SlotIndex = slotIndex; DefinitionId = definitionId; FaceIndex = faceIndex; Value = value; GoldDelta = goldDelta; }
    }

    /// <summary>한 번의 굴리기(최대 3개) 결과. 배열 대신 고정 필드라 할당이 없다.</summary>
    public struct DiceRollBatch
    {
        public int Count;
        public DiceFaceResult R0, R1, R2;
        public int BatchSum;
        public bool IsBonusRoll;
        public int GoldDelta;
        public int RunningRawTotal;   // 음수 가능 (마이너스 주사위)
        public int RunningTotal;      // 0 보정된 총합

        public DiceFaceResult Get(int i)
        {
            switch (i)
            {
                case 0: return R0;
                case 1: return R1;
                case 2: return R2;
                default: throw new IndexOutOfRangeException();
            }
        }

        internal void Set(int i, in DiceFaceResult r)
        {
            switch (i)
            {
                case 0: R0 = r; break;
                case 1: R1 = r; break;
                default: R2 = r; break;
            }
        }
    }

    /// <summary>한쪽의 한 턴 동안 누적되는 굴리기 상태. 매 턴 Reset으로 초기화.</summary>
    public struct DiceTurnState
    {
        public int RawTotal;
        public uint RolledMask;     // bit i = i번 칸은 이번 턴에 이미 굴림 (주사위는 턴당 1회)
        public int RolledDiceCount;
        public int LastFace;
        public bool HasLastFace;
        public bool SwapTotals;
        public int StealAmount;
        public bool TyrantBlackjack;
        public int AttackBoost, HealBoost;
        public int RollCount;       // 굴린 횟수 (턴당 최대 3)
        public int GoldDelta;
        public bool Stopped;

        /// <summary>판정에 쓰는 총합. 최솟값 0 보정.</summary>
        public int Total => RawTotal < 0 ? 0 : RawTotal;

        public void Reset() => this = default;
        public void ResetForNextTurn() => this = new DiceTurnState { LastFace = LastFace, HasLastFace = HasLastFace };
        public void Stop() => Stopped = true;
    }
}
