using System;
using System.Collections.Generic;
using Team = DiceHero.GameSystem.Battle;


namespace AI
{
    public enum BattleOutcome { Ongoing, PlayerWin, EnemyWin, Draw }

    public readonly struct BattleFighterState
    {
        public int hp { get; }
        public int maxHp { get; }
        public int attackPower { get; }
        public int healPower { get; }
        public int sum { get; }
        public int counterCount { get; }
        public bool counterBanned { get; }
        public bool forceBurst { get; }
        public AI.MonsterEffect.IMonsterEffect effect { get; }
        public int attackBonus { get; }
        public int effectState { get; }
        public Team.DiceActionBoost diceBoost { get; }

        public BattleFighterState(int hp, int maxHp, int attackPower, int sum, int counterCount, bool counterBanned = false, bool forceBurst = false, AI.MonsterEffect.IMonsterEffect effect = null, int attackBonus = 0, int effectState = 0, Team.DiceActionBoost diceBoost = default, int healPower = 0)
        {
            this.hp = hp;
            this.maxHp = maxHp;
            this.attackPower = attackPower;
            this.healPower = healPower;
            this.sum = sum;
            this.counterCount = counterCount;
            this.counterBanned = counterBanned;
            this.forceBurst = forceBurst;
            this.effect = effect;
            this.attackBonus = attackBonus;
            this.effectState = effectState;
            this.diceBoost = diceBoost;
        }

        public BattleFighterState Copy(int? hp = null, int? sum = null, int? counterCount = null, bool? forceBurst = null, int? attackBonus = null, int? effectState = null)
        {
            return new BattleFighterState(hp ?? this.hp, maxHp, attackPower, sum ?? this.sum, counterCount ?? this.counterCount, counterBanned, forceBurst ?? this.forceBurst, effect, attackBonus ?? this.attackBonus, effectState ?? this.effectState, diceBoost, healPower);
        }
    }

    // 기존 AI 호출부와 팀 전투 결과 사이의 호환 자료형.
    public struct BattleSideResult
    {
        public BattleFighterState state;
        public EnemyActionType action;
        public bool burst;
        public int multiplierPercent;
        public int power;
        public int damagePrevented;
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
            this.logs = logs == null ? (IReadOnlyList<string>)Array.Empty<string>() : logs.AsReadOnly();
        }
    }

    // 전투 계산은 팀 BattleResolver에 위임한다.
    // 이 클래스는 자료형 변환과 표시용 로그만 담당한다.
    public static class BattleTurnResolver
    {
        private static readonly Team.BattleRuleSet _rules = Team.BattleRuleSet.Default;

        public static int ClampTotal(int total) => Team.BattleResolver.ClampTotal(total);

        public static int PlayerBlackjackPercent(int comboCount) => _rules.PlayerBlackjackPercent(comboCount);

        public static BattleTurnResult Resolve(BattleFighterState player, EnemyActionType playerAction, BattleFighterState enemy, EnemyActionType enemyAction, int targetNumber, int playerComboCount = 0, Team.BattleRuleSet? rules = null)
        {
            return ResolveCore(player, playerAction, enemy, enemyAction, targetNumber, playerComboCount, rules ?? _rules, true);
        }

        // AI 가상 계산은 목록과 로그 문자열을 만들지 않는다.
        public static BattleTurnResult Preview(BattleFighterState player, EnemyActionType playerAction, BattleFighterState enemy, EnemyActionType enemyAction, int targetNumber, int playerComboCount = 0, Team.BattleRuleSet? rules = null)
        {
            return ResolveCore(player, playerAction, enemy, enemyAction, targetNumber, playerComboCount, rules ?? _rules, false);
        }

        private static BattleTurnResult ResolveCore(BattleFighterState player, EnemyActionType playerAction, BattleFighterState enemy, EnemyActionType enemyAction, int targetNumber, int playerComboCount, Team.BattleRuleSet rules, bool includeLogs)
        {
            if (targetNumber <= 0)
                throw new ArgumentOutOfRangeException(nameof(targetNumber));

            if (playerComboCount < 0)
                throw new ArgumentOutOfRangeException(nameof(playerComboCount));

            ValidateFighter(player);
            ValidateFighter(enemy);

            Team.RollOutcome playerOutcome = player.forceBurst ? Team.RollOutcome.Burst : Team.BattleResolver.Judge(ClampTotal(player.sum), targetNumber);
            Team.RollOutcome enemyOutcome = enemy.forceBurst ? Team.RollOutcome.Burst : Team.BattleResolver.Judge(ClampTotal(enemy.sum), targetNumber);

            Team.SideInput playerInput = CreateInput(player, playerAction, playerOutcome, enemyOutcome);
            Team.SideInput enemyInput = CreateInput(enemy, enemyAction, enemyOutcome, playerOutcome);

            Team.TurnInput input = new Team.TurnInput(in playerInput, in enemyInput, targetNumber, playerComboCount);
            Team.TurnResult result = Team.BattleResolver.Resolve(in input, in rules);

            BattleSideResult p = ConvertSide(player, result.Player);
            BattleSideResult e = ConvertSide(enemy, result.Enemy);
            BattleOutcome outcome = ConvertOutcome(result.State);

            List<string> logs = includeLogs
                ? BuildLogs(playerAction, enemyAction, p, e, result.PlayerActedFirst, result.ComboCountAfter, outcome)
                : null;

            return new BattleTurnResult(p, e, result.PlayerActedFirst, result.ComboCountAfter, outcome, logs);
        }

        public static void ValidateFighter(BattleFighterState fighter)
        {
            if (fighter.maxHp <= 0 || fighter.counterCount < 0)
                throw new ArgumentException("최대 HP와 카운터 횟수를 확인하세요.");
        }

        private static Team.SideInput CreateInput(BattleFighterState fighter, EnemyActionType requested, Team.RollOutcome selfOutcome, Team.RollOutcome opponentOutcome)
        {
            Team.BattleAction action = ToTeamAction(requested);

            Team.SideInput probe = new Team.SideInput(fighter.sum, fighter.hp, fighter.maxHp, fighter.attackPower, fighter.counterCount, fighter.counterBanned, action, fighter.forceBurst, fighter.effect, fighter.attackBonus, fighter.effectState, fighter.diceBoost, fighter.healPower);

            // 팀의 공개 판정 함수를 사용해 불가능한 행동을 먼저 정리한다.
            // 가상 계산 중 같은 보정 경고가 콘솔에 반복되는 것을 막는다.
            if (selfOutcome == Team.RollOutcome.Burst)
            {
                action = Team.BattleAction.None;
            }
            else if (action == Team.BattleAction.None ||
                (action == Team.BattleAction.Counter &&
                !Team.BattleResolver.CanChooseCounter(in probe, selfOutcome, opponentOutcome)))
            {
                action = Team.BattleAction.Attack;
            }

            return new Team.SideInput(fighter.sum, fighter.hp, fighter.maxHp, fighter.attackPower, fighter.counterCount, fighter.counterBanned, action, fighter.forceBurst, fighter.effect, fighter.attackBonus, fighter.effectState, fighter.diceBoost, fighter.healPower);
        }

        private static Team.BattleAction ToTeamAction(EnemyActionType action)
        {
            switch (action)
            {
                case EnemyActionType.None:
                    return Team.BattleAction.None;

                case EnemyActionType.Attack:
                    return Team.BattleAction.Attack;

                case EnemyActionType.Heal:
                    return Team.BattleAction.Heal;

                case EnemyActionType.Counter:
                    return Team.BattleAction.Counter;

                default:
                    throw new ArgumentException("알 수 없는 행동입니다.");
            }
        }

        private static EnemyActionType FromTeamAction(Team.BattleAction action)
        {
            switch (action)
            {
                case Team.BattleAction.None:
                    return EnemyActionType.None;

                case Team.BattleAction.Attack:
                    return EnemyActionType.Attack;

                case Team.BattleAction.Heal:
                    return EnemyActionType.Heal;

                case Team.BattleAction.Counter:
                    return EnemyActionType.Counter;

                default:
                    throw new ArgumentOutOfRangeException(nameof(action));
            }
        }

        private static BattleSideResult ConvertSide(BattleFighterState before, Team.SideResult result)
        {
            return new BattleSideResult
            {
                state = before.Copy(hp: result.HpAfter, sum: result.Total, counterCount: result.CounterLeftAfter, attackBonus: result.NextTurnAttackBonus, effectState: result.EffectState),
                action = FromTeamAction(result.Action),
                burst = result.Outcome == Team.RollOutcome.Burst,
                multiplierPercent = result.MultiplierPercent,
                power = result.Power,
                damagePrevented = result.DamagePrevented,
                damageDealt = result.DamageDealt,
                healedAmount = result.HealedAmount,
                acted = result.Acted,
                wasBlocked = result.WasBlocked,
                counterTriggered = result.CounterTriggered
            };
        }

        private static BattleOutcome ConvertOutcome(Team.BattleState state)
        {
            switch (state)
            {
                case Team.BattleState.Ongoing:
                    return BattleOutcome.Ongoing;

                case Team.BattleState.PlayerWon:
                    return BattleOutcome.PlayerWin;

                case Team.BattleState.PlayerLost:
                    return BattleOutcome.EnemyWin;

                default:
                    throw new ArgumentOutOfRangeException(nameof(state));
            }
        }

        // 피해와 회복을 다시 계산하지 않고 팀이 반환한 결과만 표시한다.
        private static List<string> BuildLogs(EnemyActionType playerRequested, EnemyActionType enemyRequested, BattleSideResult player, BattleSideResult enemy, bool playerFirst, int comboCount, BattleOutcome outcome)
        {
            List<string> logs = new List<string>(12);

            logs.Add("판정 처리 : 팀 BattleResolver");

            AppendPreparationLog(logs, "플레이어", playerRequested, player);
            AppendPreparationLog(logs, "적", enemyRequested, enemy);

            logs.Add(playerFirst
                ? "플레이어 선공 · 총합이 낮거나 동점"
                : "적 선공 · 적 총합이 더 낮음");

            if (playerFirst)
            {
                AppendActionLog(logs, "플레이어", "적", player, enemy);
                AppendActionLog(logs, "적", "플레이어", enemy, player);
            }
            else
            {
                AppendActionLog(logs, "적", "플레이어", enemy, player);
                AppendActionLog(logs, "플레이어", "적", player, enemy);
            }

            if (outcome != BattleOutcome.Ongoing)
                logs.Add("전투 종료 · 아직 실행하지 않은 후공 행동 취소");

            logs.Add($"플레이어 배율 {player.multiplierPercent}% · 연속 블랙잭 {comboCount}회");

            logs.Add($"턴 결과 · 플레이어 HP {player.state.hp}/{player.state.maxHp} · 적 HP {enemy.state.hp}/{enemy.state.maxHp} · {GetOutcomeText(outcome)}");

            return logs;
        }

        private static void AppendPreparationLog(List<string> logs, string name, EnemyActionType requested, BattleSideResult result)
        {
            if (result.burst)
                return;

            if (requested != result.action)
                logs.Add($"{name} 행동 보정 · 미선택 또는 불가능한 카운터 → 공격");

            if (result.action == EnemyActionType.Counter)
                logs.Add($"{name} 카운터 사용 확정 · 남은 횟수 {result.state.counterCount}");
        }

        private static void AppendActionLog(List<string> logs, string name, string targetName, BattleSideResult actor, BattleSideResult target)
        {
            if (!actor.acted)
            {
                logs.Add(actor.burst
                    ? $"{name} 버스트 · 행동 없음"
                    : $"{name} 행동 취소 · 선공 처리로 전투 종료");

                return;
            }

            switch (actor.action)
            {
                case EnemyActionType.Attack:
                    logs.Add(actor.wasBlocked
                        ? $"{targetName} 카운터 발동 · 공격 차단 · 실제 반격 피해 {target.damageDealt}"
                        : $"{name} 공격 · 위력 {actor.power} · 실제 피해 {actor.damageDealt}");
                    break;

                case EnemyActionType.Heal:
                    logs.Add($"{name} 힐 · 실제 회복 {actor.healedAmount}");
                    break;

                case EnemyActionType.Counter:
                    logs.Add($"{name} 카운터 태세 · 결과 {(actor.counterTriggered ? "반격 발동" : "반격 미발동")}");
                    break;
            }
        }

        public static string GetOutcomeText(BattleOutcome outcome)
        {
            return outcome == BattleOutcome.PlayerWin
                ? "플레이어 승리"
                : outcome == BattleOutcome.EnemyWin
                    ? "적 승리"
                    : outcome == BattleOutcome.Draw
                        ? "무승부"
                        : "전투 계속";
        }
    }
}
