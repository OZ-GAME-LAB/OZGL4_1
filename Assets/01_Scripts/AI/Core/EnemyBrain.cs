using System;
using System.Collections.Generic;
using Team = DiceHero.GameSystem.Battle;
using Dice = DiceHero.GameSystem.Dice;

namespace AI
{
    // 판단만 반환한다.
    // 실제 굴림·HP·카운터 소모는 팀 코드가 관리한다.
    public sealed class EnemyBrain :
        Team.IEnemyBrain,
        Team.IEnemyBattleLifecycle
    {
        private readonly Dictionary<
            Dice.DiceDefinition,
            int[]> _faces
            = new Dictionary<Dice.DiceDefinition, int[]>();

        private readonly EnemyActionSettings _settings;
        private readonly EnemyIntelligence _intelligence;

        private readonly EnemyBossPlanner _planner
            = new EnemyBossPlanner();

        private readonly int[][] _planningFaces = new int[32][];
        private readonly bool[] _planningChoose = new bool[32];

        private readonly DiceRiskProfile _profile;
        private readonly float _lowHpRatio;
        private readonly bool _aggressiveWhenLowHp;
        private readonly int _seed;

        private System.Random _random;
        private int? _lastFace;
        private EnemyActionType _lastAction;
        private int _repeatedActions;

        private readonly List<Dice.DiceFaceResult> _rolledFaces
            = new List<Dice.DiceFaceResult>(Dice.DiceRoller.MaxRollsLimit);   // 기본 3회로 시작하며 무한 주사위의 추가 굴림도 기록한다.

        public EnemyIntelligence Intelligence => _intelligence;

        public EnemyActionDecisionResult lastActionResult
        {
            get;
            private set;
        }

        public int rollResultCount
        {
            get;
            private set;
        }

        // 기록은 총합 공개 이후에만 UI·로그에 표시한다.
        public Dice.DiceFaceResult GetRollResult(int index)
        {
            if ((uint)index >= (uint)rollResultCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(index));
            }

            return _rolledFaces[index];
        }

        public EnemyBrain(
            EnemyActionSettings? settings = null,
            DiceRiskProfile profile = DiceRiskProfile.Balanced,
            float lowHpRatio = 0.3f,
            bool aggressiveWhenLowHp = true,
            int? seed = null,
            EnemyIntelligence intelligence = EnemyIntelligence.Normal)
        {
            if (!Enum.IsDefined(typeof(DiceRiskProfile), profile))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(profile));
            }

            if (!(lowHpRatio >= 0f && lowHpRatio <= 1f))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(lowHpRatio));
            }

            if (!Enum.IsDefined(
                typeof(EnemyIntelligence),
                intelligence))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(intelligence));
            }

            _intelligence = intelligence;

            EnemyActionSettings source
                = settings ?? EnemyActionSettings.Default;

            float factor =
                intelligence == EnemyIntelligence.FinalBoss
                    ? 0.4f
                    : intelligence == EnemyIntelligence.MidBoss
                        ? 0.7f
                        : 1f;

            _settings = intelligence == EnemyIntelligence.Normal
                ? source
                : new EnemyActionSettings(
                    source.variety * factor,
                    source.repeatPenalty,
                    source.counterCost,
                    source.counterCap);

            _profile = profile;
            _lowHpRatio = lowHpRatio;
            _aggressiveWhenLowHp = aggressiveWhenLowHp;
            _seed = seed ?? Guid.NewGuid().GetHashCode();

            OnBattleStarted();
        }

        public void OnBattleStarted()
        {
            _faces.Clear();

            _random = new System.Random(_seed);
            _lastFace = null;
            _lastAction = EnemyActionType.None;
            _repeatedActions = 0;

            lastActionResult = default;
            _rolledFaces.Clear();
            rollResultCount = 0;
        }

        public int DecideRoll(
            in Team.EnemyRollContext context,
            Dice.DiceSelection[] buffer)
        {
            if (buffer == null || buffer.Length == 0)
            {
                throw new ArgumentException(
                    "선택 결과 버퍼가 필요합니다.");
            }

            if (context.TargetNumber <= 0 ||
                context.RollCount < 0)
            {
                throw new ArgumentException(
                    "목표 숫자와 굴림 횟수를 확인하세요.");
            }

            if (context.Slots == null ||
                context.RollCount >= Dice.DiceRoller.MaxRollsPerTurn ||
                context.RollableMask == 0 ||
                Math.Max(0, context.RawTotal) >= context.TargetNumber)
            {
                return 0;
            }

            DiceRiskProfile profile =
                _aggressiveWhenLowHp &&
                context.SelfHp <= context.SelfMaxHp * _lowHpRatio
                    ? DiceRiskProfile.Aggressive
                    : _profile;

            int? lastFace = _lastFace;

            if (_intelligence != EnemyIntelligence.Normal)
            {
                return DecideBossRoll(
                    context,
                    buffer,
                    profile,
                    lastFace);
            }

            float stopScore = EnemyRollPolicy.StopScore(
                context.RawTotal,
                context.TargetNumber,
                profile,
                context.FinisherMinTotal);

            float bestScore = float.NegativeInfinity;
            int bestSlot = -1;
            int bestValue = 0;

            int count = Math.Min(
                32,
                Math.Min(
                    context.SlotCount,
                    context.Slots.Length));

            for (int i = 0; i < count; i++)
            {
                if ((context.RollableMask & (1u << i)) == 0)
                    continue;

                Dice.DiceSlot slot = context.Slots[i];

                if (slot == null ||
                    slot.Sealed ||
                    slot.UsageLimitReached ||
                    Dice.DiceRoller.WouldRollBeFatal(slot.Definition.Effect, context.SelfHp, context.SelfMaxHp))
                {
                    continue;
                }

                Dice.DiceDefinition definition = slot.Definition;

                if (!_faces.TryGetValue(
                    definition,
                    out int[] faces))
                {
                    faces = new int[definition.FaceCount];

                    for (int f = 0; f < faces.Length; f++)
                        faces[f] = definition.GetFace(f);

                    _faces.Add(definition, faces);
                }

                int value = 0;
                float score = definition.Effect switch
                {
                    Dice.DiceEffect.SwapTotals when context.FinisherMinTotal > 0 => float.NegativeInfinity,
                    Dice.DiceEffect.SwapTotals => context.RollCount + 1 >= Dice.DiceRoller.MaxRollsPerTurn || (context.RollableMask & (context.RollableMask - 1)) == 0
                        ? EnemyRollPolicy.StopScore(context.TargetNumber * 2 / 3, context.TargetNumber, profile)
                        : float.NegativeInfinity,
                    Dice.DiceEffect.Fate => EnemyRollPolicy.EvaluateFate(context.RawTotal, context.TargetNumber, profile, out _, out _, context.FinisherMinTotal),
                    Dice.DiceEffect.CopyLastFace => lastFace.HasValue
                        ? EnemyRollPolicy.EvaluateFixedFace(lastFace.Value, context.RawTotal, context.TargetNumber, profile, out _, context.FinisherMinTotal)
                        : float.NegativeInfinity,
                    _ => EnemyRollPolicy.Evaluate(
                        faces,
                        definition.Mode == Dice.DiceRollMode.Choose,
                        context.RawTotal,
                        context.TargetNumber,
                        profile,
                        out value,
                        out _,
                        definition.Effect,
                        slot.UsesThisBattle,
                        context.FinisherMinTotal)
                };

                if (bestSlot >= 0 &&
                    score <= bestScore + EnemyRollPolicy.ScoreTolerance)
                {
                    continue;
                }

                bestSlot = i;
                bestValue = value;
                bestScore = score;
            }

            if (bestSlot < 0 ||
                bestScore <= stopScore + EnemyRollPolicy.ScoreTolerance)
            {
                return 0;
            }

            buffer[0] = new Dice.DiceSelection(
                bestSlot,
                bestValue);

            return 1;
        }

        private int DecideBossRoll(
            in Team.EnemyRollContext context,
            Dice.DiceSelection[] buffer,
            DiceRiskProfile profile,
            int? lastFace)
        {
            uint mask = 0;

            int count = Math.Min(
                32,
                Math.Min(
                    context.SlotCount,
                    context.Slots.Length));

            for (int i = 0; i < count; i++)
            {
                Dice.DiceSlot slot = context.Slots[i];

                if (slot == null ||
                    slot.Sealed ||
                    slot.UsageLimitReached ||
                    Dice.DiceRoller.WouldRollBeFatal(slot.Definition.Effect, context.SelfHp, context.SelfMaxHp))
                {
                    continue;
                }

                Dice.DiceDefinition definition = slot.Definition;
                bool available = (context.RollableMask & (1u << i)) != 0;
                if (!available && !(context.RollCount == 0 && definition.Effect == Dice.DiceEffect.CopyLastFace))
                    continue;

                if (!_faces.TryGetValue(
                    definition,
                    out int[] faces))
                {
                    faces = new int[definition.FaceCount];

                    for (int f = 0; f < faces.Length; f++)
                        faces[f] = definition.GetFace(f);

                    _faces.Add(definition, faces);
                }

                _planningFaces[i] = faces;

                _planningChoose[i] =
                    definition.Mode == Dice.DiceRollMode.Choose;

                mask |= 1u << i;
            }

            int depth =
                _intelligence == EnemyIntelligence.FinalBoss
                    ? 3
                    : 2;

            return _planner.Select(
                context,
                _planningFaces,
                _planningChoose,
                mask,
                depth,
                profile,
                buffer,
                lastFace);
        }

        public Team.BattleAction DecideAction(
            in Team.EnemyActionContext context)
        {
            if (!context.HasAiState)
            {
                throw new ArgumentException(
                    "BattleFlow의 AI 공개 상태 전달 코드를 적용하세요.");
            }

            var enemy = new BattleFighterState(
                context.SelfHp,
                context.SelfMaxHp,
                context.SelfAttack,
                context.SelfTotal,
                context.SelfCounterLeft,
                context.SelfCounterBanned,
                context.SelfOutcome == Team.RollOutcome.Burst,
                context.SelfEffect,
                context.SelfAttackBonus,
                context.SelfEffectState,
                context.SelfDiceBoost,
                context.SelfHealPower);

            var player = new BattleFighterState(
                context.OpponentHp,
                context.OpponentMaxHp,
                context.OpponentAttack,
                context.OpponentTotal,
                context.OpponentCounterLeft,
                context.OpponentCounterBanned,
                context.OpponentOutcome == Team.RollOutcome.Burst,
                diceBoost: context.OpponentDiceBoost,
                healPower: context.OpponentHealPower);

            var input = new EnemyActionContext(
                enemy,
                player,
                context.TargetNumber,
                context.PlayerComboCount,
                true,
                _lastAction,
                _repeatedActions,
                context.Rules);

            lastActionResult = EnemyActionDecision.Decide(
                input,
                _random.NextDouble(),
                _settings);

            switch (lastActionResult.action)
            {
                case EnemyActionType.Attack:
                    return Team.BattleAction.Attack;

                case EnemyActionType.Heal:
                    return Team.BattleAction.Heal;

                case EnemyActionType.Counter:
                    return Team.BattleAction.Counter;

                default:
                    return Team.BattleAction.None;
            }
        }

        public void OnTurnResolved(in Team.TurnResult result)
        {
            _rolledFaces.Clear();
            rollResultCount = 0;

            // 실제 실행된 행동만 이력에 반영한다.
            EnemyActionType action =
                result.Enemy.Acted || result.Enemy.CounterTriggered
                    ? (EnemyActionType)(int)result.Enemy.Action
                    : EnemyActionType.None;

            if (action == EnemyActionType.None)
            {
                _lastAction = EnemyActionType.None;
                _repeatedActions = 0;
                return;
            }

            _repeatedActions = action == _lastAction
                ? _repeatedActions + 1
                : 1;

            _lastAction = action;
        }

        public void OnRollResolved(in Dice.DiceRollBatch batch)
        {
            if (batch.Count != 1)
                throw new ArgumentException("한 번에 한 주사위의 굴림 결과만 전달하세요.");

            _rolledFaces.Add(batch.R0);
            _lastFace = batch.R0.Value;
            rollResultCount++;
        }
    }
}
