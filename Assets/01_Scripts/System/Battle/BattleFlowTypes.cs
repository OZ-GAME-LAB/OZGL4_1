using AI.MonsterEffect;
using Data;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Inventory;

namespace DiceHero.GameSystem.Battle
{
    public enum BattlePhase : byte
    {
        Idle = 0,
        Rolling = 1,         // 양쪽이 각자 굴리고 스탑한다 (적은 턴 시작 즉시 스탑까지 끝냄, 값은 비공개)
        Revealing = 2,       // 총합 공개 연출 대기 (CompletePresentation으로 진행)
        ChoosingAction = 3,  // 플레이어 행동 선택 대기 (버스트면 건너뜀)
        Resolving = 4,       // 판정 결과 연출 대기 (CompletePresentation으로 진행)
        Ended = 5
    }

    public enum BattleFlowError : byte
    {
        None = 0,
        WrongPhase,       // 지금 단계에서 할 수 없는 명령
        MustRollFirst,    // 최소 굴림 횟수를 채우기 전에는 스탑 불가
        ActionNotAllowed,  // 버스트/카운터 불가 등

        // 추가
        StopBlockedByDebuff
    }

    // 런 동안 유지되는 플레이어 수치(HP, 공격력, 카운터 횟수, 콤보, 골드)는 Data.RunState가 들고 있다.
    // 전투 판정 결과로 RunState.SetHpFromBattle / SetComboFromBattle이 호출된다.

    /// <summary>적 한 체의 전투 데이터. 적 AI/데이터 담당이 채워서 넘긴다.</summary>
    public sealed class EnemyBattleData
    {
        public int EnemyId;
        public int MaxHp;
        public int Attack;
        public int HealPower;
        public IMonsterEffect Effect;
        public int CounterCapacity = 1;
        public DiceSlot[] Slots;      // null = 빈칸
        public int SlotCount;
        public DiceRng Rng;
        public IEnemyBrain Brain;
    }

    /// <summary>전투 1회 설정.</summary>
    public sealed class BattleSetup
    {
        public RunState Player;                          // 보통 Data.Run.Current
        public DiceInventory Inventory;
        public DiceRng PlayerRng;
        public EnemyBattleData Enemy;
        public MonsterTier EnemyTier = MonsterTier.Normal;   // 아이템(특성 제거 등)이 일반/보스를 구분하는 데 쓴다
        public int TargetNumber;                         // 11 → 16 → 21 (진행도에 따라 호출 측이 결정)
        public BattleRuleSet Rules = BattleRuleSet.Default;

        // 보스 디버프 연결 지점 (디버프 담당이 전투 시작 전에 채운다)
        public bool PlayerCounterBanned;                 // 침묵의 심판관 아바돈
        public int PlayerAttackPenalty;                  // 탐욕의 징수원 마몬 (최종 공격력은 0 미만으로 내려가지 않음)

        // 튜토리얼 전용: 굴린 순서대로 눈 값을 고정한다 (null이면 사용 안 함). 굴림에 성공할 때마다 한 칸씩 소비.
        public int[] PlayerForcedRolls;
        public int[] EnemyForcedRolls;

        public int MinRollsBeforeStop = 1;               // 플레이어는 이 횟수 이상 굴려야 스탑 가능

        // 이번 전투의 보스 디버프 데이터.
        public BossDebuffData BossDebuff;

        // 보스 디버프 전용 난수기.
        public DiceRng DebuffRng;
    }

    /// <summary>적 굴리기 결정용 정보. 적은 플레이어의 굴림을 알 수 없다(동시 진행).</summary>
    public struct EnemyRollContext
    {
        public int TargetNumber;
        public int RawTotal;
        public int RollCount;
        public uint RollableMask;
        public DiceSlot[] Slots;
        public int SlotCount;
        public int SelfHp, SelfMaxHp;
        public int OpponentHp, OpponentMaxHp;
        public int FinisherMinTotal;
    }

    /// <summary>적 행동 선택용 정보. 총합 공개 후이므로 적은 플레이어의 총합을 알고 있다.</summary>
    public struct EnemyActionContext
    {
        public int TargetNumber;
        public int SelfTotal, OpponentTotal;
        public RollOutcome SelfOutcome, OpponentOutcome;
        public int SelfHp, SelfMaxHp;
        public int OpponentHp, OpponentMaxHp;
        public int SelfPower;          // 공격/힐/반사 시 실제 수치 ((총합+공격력) x 배율)
        public int OpponentPower;      // 플레이어가 공격/힐 시 예상 수치
        public bool CanCounter;
        public int SelfCounterLeft;

        // 기대값 계산에 필요한 공개 상태. 실제 플레이어 선택은 전달하지 않는다.
        public int SelfAttack, OpponentAttack;
        public int SelfHealPower, OpponentHealPower;
        public IMonsterEffect SelfEffect;
        public int SelfAttackBonus;
        public int SelfEffectState;
        public DiceActionBoost SelfDiceBoost, OpponentDiceBoost;
        public int OpponentCounterLeft;
        public bool SelfCounterBanned, OpponentCounterBanned;
        public int PlayerComboCount;
        public BattleRuleSet Rules;
        public bool HasAiState;
    }
}
