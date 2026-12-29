using AI.MonsterEffect;

namespace DiceHero.GameSystem.Battle
{
    public enum BattleAction : byte { None = 0, Attack = 1, Heal = 2, Counter = 3 }

    /// <summary>총합 vs 목표 숫자 판정.</summary>
    public enum RollOutcome : byte { Under = 0, Blackjack = 1, Burst = 2 }

    public enum BattleState : byte { Ongoing = 0, PlayerWon = 1, PlayerLost = 2 }

    public struct DiceActionBoost
    {
        public int Attack, Heal;
        public bool Tyrant;

        public void Consume(in SideResult result)
        {
            if (!result.Acted) return;
            if (result.Action == BattleAction.Attack) Attack = 0;
            if (result.Action == BattleAction.Heal) Heal = 0;
        }
    }

    /// <summary>한쪽(플레이어 또는 적)의 턴 입력. 주사위 총합은 "스탑 시점의 눈 합"(음수 가능, 판정 시 0으로 보정).</summary>
    public readonly struct SideInput
    {
        public readonly int Total;
        public readonly int Hp;
        public readonly int MaxHp;
        public readonly int Attack;
        public readonly int HealPower;
        public readonly int CounterLeft;
        public readonly bool CounterBanned;   // 보스 디버프(아바돈) 등
        public readonly BattleAction Action;

        // 추가: 총합을 바꾸지 않고 버스트 판정을 전달한다.
        public readonly bool ForceBurst;
        public readonly IMonsterEffect Effect;
        public readonly int AttackBonus;
        public readonly DiceActionBoost DiceBoost;
        public readonly int EffectState;   // 효과별 전투 상태. 실제 결과를 다음 턴과 AI에 전달한다.

        public SideInput(int total, int hp, int maxHp, int attack, int counterLeft, bool counterBanned, BattleAction action, IMonsterEffect effect = null, int attackBonus = 0, int effectState = 0, DiceActionBoost diceBoost = default, int healPower = 0)
        {
            Total = total; Hp = hp; MaxHp = maxHp; Attack = attack;
            CounterLeft = counterLeft; CounterBanned = counterBanned; Action = action;

            // 추가: 기존 호출은 강제 버스트를 사용하지 않는다.
            ForceBurst = false;
            Effect = effect;
            AttackBonus = attackBonus;
            EffectState = effectState;
            DiceBoost = diceBoost;
            HealPower = healPower;
        }

        // 추가: 강제 버스트 전달용 생성자.
        public SideInput(int total, int hp, int maxHp, int attack, int counterLeft, bool counterBanned, BattleAction action, bool forceBurst, IMonsterEffect effect = null, int attackBonus = 0, int effectState = 0, DiceActionBoost diceBoost = default, int healPower = 0)
            : this(
                total,
                hp,
                maxHp,
                attack,
                counterLeft,
                counterBanned,
                action,
                effect,
                attackBonus,
                effectState,
                diceBoost,
                healPower)
        {
            ForceBurst = forceBurst;
        }
    }

    public readonly struct TurnInput
    {
        public readonly SideInput Player;
        public readonly SideInput Enemy;
        public readonly int TargetNumber;
        public readonly int PlayerComboCount;   // 이번 턴 이전까지의 연속 블랙잭 횟수

        public TurnInput(in SideInput player, in SideInput enemy, int targetNumber, int playerComboCount)
        {
            Player = player; Enemy = enemy; TargetNumber = targetNumber; PlayerComboCount = playerComboCount;
        }
    }

    /// <summary>한쪽의 턴 결과. 결과 전달용 데이터 묶음이라 필드를 직접 노출한다.</summary>
    public struct SideResult
    {
        public int Total;                  // 0 보정 후 총합
        public RollOutcome Outcome;
        public BattleAction Action;        // 최종 행동 (버스트=None, 불가 행동은 Attack으로 보정됨)
        public int MultiplierPercent;      // 100 = 등배, 200 = 2배
        public int NextTurnAttackBonus;
        public int EffectState;            // 다음 턴에 유지할 사용 여부 또는 경과 턴
        public int EffectAmount;           // 이번 턴 효과로 발생한 감소·증가·추가 피해·회복량
        public int Power;                  // (총합 + 공격력) * 배율. 공격/힐/반사 공통 수치
        public int MaxHp;
        public int HpAfter;
        public int DamagePrevented;          // 중간 보스 피해 보정으로 막은 위력 (남은 HP로 제한하기 전)
        public int DamageDealt;            // 상대 HP를 실제로 깎은 양 (카운터 반사 포함)
        public int HealedAmount;           // 실제 회복량
        public int ItemHeal;               // 아이템 효과로 회복한 양 (판정 뒤 별도로 표시)
        public int ItemDamage;             // 아이템 효과로 이 쪽이 받은 추가 피해 (판정 뒤 별도로 표시)
        public int CounterLeftAfter;
        public bool Acted;                 // 실제로 행동이 실행되었는가 (선공 킬로 취소되면 false)
        public bool WasBlocked;            // 내 공격이 상대 카운터에 막힘
        public bool CounterTriggered;      // 내 카운터가 발동해 반사함 (Counter인데 false면 헛둠)
        public bool EffectReduced;       // 상대 특성(카운터 약점)으로 내 피해가 1로 고정됨
        public bool EffectReversed;        // 상대 특성(공격·회복 반전)으로 내 공격이 상대 회복이 되었거나, 내 회복이 상대 피해가 됨
    }

    public struct TurnResult
    {
        public SideResult Player;
        public SideResult Enemy;
        public bool PlayerActedFirst;
        public int ComboCountAfter;        // 다음 턴에 PlayerComboCount로 넘길 값 (전투 종료 후에도 유지)
        public BattleState State;
    }
}
