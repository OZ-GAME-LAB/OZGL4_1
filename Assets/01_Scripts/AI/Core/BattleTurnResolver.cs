using System;
using System.Collections.Generic;

namespace AI
{
    public enum BattleOutcome { Ongoing, PlayerWin, EnemyWin, Draw }

    public readonly struct BattleFighterState
    {
        public int hp { get; }
        public int maxHp { get; }
        public int attackPower { get; }
        public int sum { get; }
        public int counterCount { get; }
        public bool counterBanned { get; }

        public BattleFighterState(int hp, int maxHp, int attackPower, int sum, int counterCount, bool counterBanned = false)
        {
            this.hp = hp;
            this.maxHp = maxHp;
            this.attackPower = attackPower;
            this.sum = sum;
            this.counterCount = counterCount;
            this.counterBanned = counterBanned;
        }

        public BattleFighterState Copy(int? hp = null, int? sum = null, int? counterCount = null)
        {
            return new BattleFighterState(hp ?? this.hp, maxHp, attackPower, sum ?? this.sum, counterCount ?? this.counterCount, counterBanned);
        }
    }

    // 팀 SideResult와 대응되는 독립 테스트 결과.
    public struct BattleSideResult
    {
        public BattleFighterState state;
        public EnemyActionType action;
        public bool burst;
        public int multiplierPercent;
        public int power;
        public int damageDealt;
        public int healedAmount;
        public bool acted;
        public bool wasBlocked;
        public bool counterTriggered;
    }

    public readonly struct BattleTurnResult
    {
        public BattleSideResult playerResult { get; }
        public BattleSideResult enemyResult { get; }
        public BattleFighterState player => playerResult.state;
        public BattleFighterState enemy => enemyResult.state;
        public bool playerActedFirst { get; }
        public int comboCountAfter { get; }
        public BattleOutcome outcome { get; }
        public IReadOnlyList<string> logs { get; }

        public BattleTurnResult(BattleSideResult player, BattleSideResult enemy, bool playerFirst, int comboCountAfter, BattleOutcome outcome, List<string> logs)
        {
            playerResult = player;
            enemyResult = enemy;
            playerActedFirst = playerFirst;
            this.comboCountAfter = comboCountAfter;
            this.outcome = outcome;
            this.logs = logs.AsReadOnly();
        }
    }

    // 팀 처리기를 호출하지 않는 독립 버전. 계산 기준만 팀 기본 규칙에 맞춘다.
    public static class BattleTurnResolver
    {
        public static int ClampTotal(int total) => Math.Max(0, total);

        public static int PlayerBlackjackPercent(int comboCount)
        {
            return (int)Math.Min(300L, 200L + 25L * Math.Max(0L, (long)comboCount - 1));
        }

        public static BattleTurnResult Resolve(BattleFighterState player, EnemyActionType playerAction, BattleFighterState enemy, EnemyActionType enemyAction, int targetNumber, int playerComboCount = 0)
        {
            if (targetNumber <= 0) throw new ArgumentOutOfRangeException(nameof(targetNumber));
            if (playerComboCount < 0) throw new ArgumentOutOfRangeException(nameof(playerComboCount));
            ValidateFighter(player);
            ValidateFighter(enemy);
            List<string> logs = new List<string>();
            int pTotal = ClampTotal(player.sum), eTotal = ClampTotal(enemy.sum);
            bool pBurst = pTotal > targetNumber, eBurst = eTotal > targetNumber;
            int combo = pTotal == targetNumber ? checked(playerComboCount + 1) : 0;
            int pPercent = pTotal == targetNumber ? PlayerBlackjackPercent(combo) : 100;
            int ePercent = eTotal == targetNumber ? 200 : 100;

            BattleSideResult p = Prepare(player, playerAction, pTotal, pBurst, eBurst, pPercent, "플레이어", logs);
            BattleSideResult e = Prepare(enemy, enemyAction, eTotal, eBurst, pBurst, ePercent, "적", logs);
            bool playerFirst = pTotal <= eTotal;
            logs.Add(playerFirst ? "플레이어 선공 · 총합이 낮거나 동점" : "적 선공 · 적 총합이 더 낮음");

            if (playerFirst)
            {
                Execute(ref p, ref e, "플레이어", "적", logs);
                if (p.state.hp > 0 && e.state.hp > 0) Execute(ref e, ref p, "적", "플레이어", logs);
            }
            else
            {
                Execute(ref e, ref p, "적", "플레이어", logs);
                if (p.state.hp > 0 && e.state.hp > 0) Execute(ref p, ref e, "플레이어", "적", logs);
            }

            BattleOutcome outcome = e.state.hp <= 0 ? BattleOutcome.PlayerWin : p.state.hp <= 0 ? BattleOutcome.EnemyWin : BattleOutcome.Ongoing;
            if (outcome != BattleOutcome.Ongoing) logs.Add("전투 종료 · 아직 실행하지 않은 후공 행동 취소");
            logs.Add($"플레이어 배율 {p.multiplierPercent}% · 연속 블랙잭 {combo}회");
            logs.Add($"턴 결과 · 플레이어 HP {p.state.hp}/{p.state.maxHp} · 적 HP {e.state.hp}/{e.state.maxHp} · {GetOutcomeText(outcome)}");
            return new BattleTurnResult(p, e, playerFirst, combo, outcome, logs);
        }

        public static void ValidateFighter(BattleFighterState fighter)
        {
            if (fighter.maxHp <= 0 || fighter.counterCount < 0) throw new ArgumentException("최대 HP와 카운터 횟수를 확인하세요.");
        }

        private static BattleSideResult Prepare(BattleFighterState fighter, EnemyActionType requested, int total, bool burst, bool opponentBurst, int percent, string name, List<string> logs)
        {
            if (!Enum.IsDefined(typeof(EnemyActionType), requested)) throw new ArgumentException("알 수 없는 행동입니다.");
            BattleSideResult result = new BattleSideResult
            {
                state = fighter.Copy(hp: Math.Max(0, Math.Min(fighter.hp, fighter.maxHp)), sum: total),
                action = EnemyActionType.None,
                burst = burst,
                multiplierPercent = percent
            };
            if (burst) return result;
            EnemyActionType action = requested;
            bool counterAllowed = !opponentBurst && !fighter.counterBanned && fighter.counterCount > 0;
            if (action == EnemyActionType.None || (action == EnemyActionType.Counter && !counterAllowed))
            {
                logs.Add($"{name} 행동 보정 · 미선택 또는 불가능한 카운터 → 공격");
                action = EnemyActionType.Attack;
            }
            if (action == EnemyActionType.Counter)
            {
                result.state = result.state.Copy(counterCount: fighter.counterCount - 1);
                logs.Add($"{name} 카운터 사용 확정 · 남은 횟수 {result.state.counterCount}");
            }
            result.action = action;
            long basePower = (long)total + Math.Max(0, fighter.attackPower);
            result.power = checked((int)((basePower * percent + 50) / 100));
            return result;
        }

        private static void Execute(ref BattleSideResult actor, ref BattleSideResult target, string name, string targetName, List<string> logs)
        {
            switch (actor.action)
            {
                case EnemyActionType.Attack:
                    actor.acted = true;
                    if (target.action == EnemyActionType.Counter)
                    {
                        actor.wasBlocked = true;
                        target.counterTriggered = true;
                        int before = actor.state.hp;
                        target.damageDealt = ApplyDamage(ref actor, target.power);
                        logs.Add($"{targetName} 카운터 발동 · 받은 피해 0 · 반격 {target.power} · {name} HP {before} → {actor.state.hp}");
                    }
                    else
                    {
                        int before = target.state.hp;
                        actor.damageDealt = ApplyDamage(ref target, actor.power);
                        logs.Add($"{name} 공격 {actor.power} · {targetName} HP {before} → {target.state.hp}");
                    }
                    break;
                case EnemyActionType.Heal:
                    actor.acted = true;
                    int healed = Math.Min(actor.power, actor.state.maxHp - actor.state.hp);
                    actor.state = actor.state.Copy(hp: actor.state.hp + healed);
                    actor.healedAmount = healed;
                    logs.Add($"{name} 힐 · 실제 회복 {healed} · HP {actor.state.hp}/{actor.state.maxHp}");
                    break;
                case EnemyActionType.Counter:
                    actor.acted = true;
                    logs.Add(actor.counterTriggered ? $"{name} 카운터 반격 처리 완료" : $"{name} 카운터 태세 · 상대가 공격할 때만 반격");
                    break;
                default:
                    logs.Add($"{name} 버스트 · 행동 없음");
                    break;
            }
        }

        private static int ApplyDamage(ref BattleSideResult target, int amount)
        {
            int actual = Math.Min(amount, target.state.hp);
            target.state = target.state.Copy(hp: target.state.hp - actual);
            return actual;
        }

        public static string GetOutcomeText(BattleOutcome outcome)
        {
            return outcome == BattleOutcome.PlayerWin ? "플레이어 승리" : outcome == BattleOutcome.EnemyWin ? "적 승리" : outcome == BattleOutcome.Draw ? "무승부" : "전투 계속";
        }
    }
}
