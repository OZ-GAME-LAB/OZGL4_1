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
        public float blackjackMultiplier { get; }

        public BattleFighterState(int hp, int maxHp, int attackPower, int sum, int counterCount, float blackjackMultiplier = 2f)
        {
            this.hp = hp;
            this.maxHp = maxHp;
            this.attackPower = attackPower;
            this.sum = sum;
            this.counterCount = counterCount;
            this.blackjackMultiplier = blackjackMultiplier;
        }

        public BattleFighterState Copy(int? hp = null, int? sum = null, int? counterCount = null)
        {
            return new BattleFighterState(hp ?? this.hp, maxHp, attackPower, sum ?? this.sum, counterCount ?? this.counterCount, blackjackMultiplier);
        }
    }

    public readonly struct BattleTurnResult
    {
        public BattleFighterState player { get; }
        public BattleFighterState enemy { get; }
        public BattleOutcome outcome { get; }
        public IReadOnlyList<string> logs { get; }

        public BattleTurnResult(BattleFighterState player, BattleFighterState enemy, BattleOutcome outcome, List<string> logs)
        {
            this.player = player;
            this.enemy = enemy;
            this.outcome = outcome;
            this.logs = logs.AsReadOnly();
        }
    }

    // 입력 상태를 직접 변경하지 않고 한 턴의 처리 결과를 반환한다.
    public static class BattleTurnResolver
    {
        public static BattleTurnResult Resolve(BattleFighterState player, EnemyActionType playerAction, BattleFighterState enemy, EnemyActionType enemyAction, int targetNumber)
        {
            if (targetNumber <= 0)
                throw new ArgumentOutOfRangeException(nameof(targetNumber));
            ValidateFighter(player);
            ValidateFighter(enemy);
            List<string> logs = new List<string>();

            if (player.hp == 0 || enemy.hp == 0)
                return new BattleTurnResult(player, enemy, GetOutcome(player, enemy), logs);

            playerAction = ValidateAction(player, enemy, playerAction, targetNumber);
            enemyAction = ValidateAction(enemy, player, enemyAction, targetNumber);

            // 카운터는 선택 확정 시 횟수를 소비한다. 미발동이어도 소비한다.
            if (playerAction == EnemyActionType.Counter)
            {
                player = player.Copy(counterCount: player.counterCount - 1);
                logs.Add($"플레이어 카운터 사용 확정 · 남은 횟수 {player.counterCount}");
            }
            if (enemyAction == EnemyActionType.Counter)
            {
                enemy = enemy.Copy(counterCount: enemy.counterCount - 1);
                logs.Add($"적 카운터 사용 확정 · 남은 횟수 {enemy.counterCount}");
            }

            bool playerFirst = player.sum <= enemy.sum;
            logs.Add(playerFirst ? "플레이어 선공 · 총합이 낮거나 동점" : "적 선공 · 적 총합이 더 낮음");

            void Execute(bool isPlayer)
            {
                BattleFighterState actor = isPlayer ? player : enemy;
                BattleFighterState opponent = isPlayer ? enemy : player;
                EnemyActionType action = isPlayer ? playerAction : enemyAction;
                EnemyActionType opponentAction = isPlayer ? enemyAction : playerAction;
                string name = isPlayer ? "플레이어" : "적";
                string opponentName = isPlayer ? "적" : "플레이어";

                if (action == EnemyActionType.None)
                {
                    logs.Add($"{name} 버스트 · 행동 없음");
                    return;
                }

                long power = GetPower(actor, targetNumber);
                if (action == EnemyActionType.Attack)
                {
                    if (opponentAction == EnemyActionType.Counter)
                    {
                        long counterPower = GetPower(opponent, targetNumber);
                        int before = actor.hp;
                        actor = actor.Copy(hp: (int)Math.Max(0L, actor.hp - counterPower));
                        logs.Add($"{opponentName} 카운터 발동 · 받은 피해 0 · {name}에게 {counterPower} 반격 · HP {before} → {actor.hp}");
                    }
                    else
                    {
                        int before = opponent.hp;
                        opponent = opponent.Copy(hp: (int)Math.Max(0L, opponent.hp - power));
                        logs.Add($"{name} 공격 {power} · {opponentName} HP {before} → {opponent.hp}");
                    }
                }
                else if (action == EnemyActionType.Heal)
                {
                    int before = actor.hp;
                    actor = actor.Copy(hp: (int)Math.Min(actor.maxHp, actor.hp + power));
                    logs.Add($"{name} 힐 · 실제 회복 {actor.hp - before} · HP {before} → {actor.hp}");
                }
                else
                {
                    logs.Add($"{name} 카운터 태세 · 상대가 공격할 때만 반격");
                }

                if (isPlayer) { player = actor; enemy = opponent; }
                else { enemy = actor; player = opponent; }
            }

            Execute(playerFirst);
            if (player.hp > 0 && enemy.hp > 0)
                Execute(!playerFirst);
            else
                logs.Add("사망으로 승패 확정 · 남은 후공 행동 취소");

            BattleOutcome outcome = GetOutcome(player, enemy);
            logs.Add($"턴 결과 · 플레이어 HP {player.hp}/{player.maxHp} · 적 HP {enemy.hp}/{enemy.maxHp} · {GetOutcomeText(outcome)}");
            return new BattleTurnResult(player, enemy, outcome, logs);
        }

        public static void ValidateFighter(BattleFighterState fighter)
        {
            if (fighter.maxHp <= 0 || fighter.hp < 0 || fighter.hp > fighter.maxHp || fighter.attackPower < 0 || fighter.sum < 0 || fighter.counterCount < 0)
                throw new ArgumentException("최대 HP, 현재 HP, 공격력, 총합 또는 카운터 횟수를 확인해주세요.");
            if (!(fighter.blackjackMultiplier >= 1f && fighter.blackjackMultiplier <= 3f))
                throw new ArgumentException("블랙잭 배율은 1부터 3 사이여야 합니다.");
        }

        public static string GetOutcomeText(BattleOutcome outcome)
        {
            switch (outcome)
            {
                case BattleOutcome.PlayerWin: return "플레이어 승리";
                case BattleOutcome.EnemyWin: return "적 승리";
                case BattleOutcome.Draw: return "무승부";
                default: return "전투 계속";
            }
        }

        private static EnemyActionType ValidateAction(BattleFighterState actor, BattleFighterState opponent, EnemyActionType action, int targetNumber)
        {
            if (actor.sum > targetNumber)
                return EnemyActionType.None;
            if (!Enum.IsDefined(typeof(EnemyActionType), action) || action == EnemyActionType.None)
                throw new ArgumentException("버스트하지 않은 캐릭터는 공격·힐·카운터 중 하나를 선택해야 합니다.");
            if (action == EnemyActionType.Counter && (actor.counterCount <= 0 || opponent.sum > targetNumber))
                throw new ArgumentException("카운터 횟수가 없거나 상대가 버스트하여 카운터를 사용할 수 없습니다.");
            return action;
        }

        private static long GetPower(BattleFighterState actor, int targetNumber)
        {
            double multiplier = actor.sum == targetNumber ? actor.blackjackMultiplier : 1d;
            return (long)Math.Floor(((long)actor.sum + actor.attackPower) * multiplier);
        }

        private static BattleOutcome GetOutcome(BattleFighterState player, BattleFighterState enemy)
        {
            if (player.hp == 0 && enemy.hp == 0) return BattleOutcome.Draw;
            if (enemy.hp == 0) return BattleOutcome.PlayerWin;
            if (player.hp == 0) return BattleOutcome.EnemyWin;
            return BattleOutcome.Ongoing;
        }
    }
}
