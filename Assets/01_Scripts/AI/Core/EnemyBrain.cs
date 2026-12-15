using System;
using System.Collections.Generic;
using Team = DiceHero.GameSystem.Battle;
using Dice = DiceHero.GameSystem.Dice;

namespace AI
{
    // 판단만 반환한다. 실제 굴림·HP·카운터 소모는 팀 코드가 관리한다.
    public sealed class EnemyBrain : Team.IEnemyBrain, Team.IEnemyBattleLifecycle
    {
        private readonly Dictionary<Dice.DiceDefinition, int[]> _faces = new Dictionary<Dice.DiceDefinition, int[]>();
        private readonly EnemyActionSettings _settings;
        private readonly DiceRiskProfile _profile;
        private readonly float _lowHpRatio;
        private readonly bool _aggressiveWhenLowHp;
        private readonly int _seed;
        private System.Random _random;
        private EnemyActionType _lastAction;
        private int _repeatedActions;
        private readonly Dice.DiceFaceResult[] _rolledFaces = new Dice.DiceFaceResult[Dice.DiceRoller.MaxRollsPerTurn];

        public EnemyActionDecisionResult lastActionResult { get; private set; }
        public int rollResultCount { get; private set; }

        // 기록은 총합 공개 이후에만 UI·로그에 표시한다.
        public Dice.DiceFaceResult GetRollResult(int index)
        {
            if ((uint)index >= (uint)rollResultCount) throw new ArgumentOutOfRangeException(nameof(index));
            return _rolledFaces[index];
        }

        public EnemyBrain(EnemyActionSettings? settings = null, DiceRiskProfile profile = DiceRiskProfile.Balanced, float lowHpRatio = 0.3f, bool aggressiveWhenLowHp = true, int? seed = null)
        {
            if (!Enum.IsDefined(typeof(DiceRiskProfile), profile)) throw new ArgumentOutOfRangeException(nameof(profile));
            if (!(lowHpRatio >= 0f && lowHpRatio <= 1f)) throw new ArgumentOutOfRangeException(nameof(lowHpRatio));
            _settings = settings ?? EnemyActionSettings.Default;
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
            _lastAction = EnemyActionType.None;
            _repeatedActions = 0;
            lastActionResult = default;
            rollResultCount = 0;
        }

        public int DecideRoll(in Team.EnemyRollContext context, Dice.DiceSelection[] buffer)
        {
            if (buffer == null || buffer.Length == 0) throw new ArgumentException("선택 결과 버퍼가 필요합니다.");
            if (context.TargetNumber <= 0 || context.RollCount < 0) throw new ArgumentException("목표 숫자와 굴림 횟수를 확인하세요.");
            if (context.Slots == null || context.RollCount >= Dice.DiceRoller.MaxRollsPerTurn || context.RollableMask == 0 || Math.Max(0, context.RawTotal) >= context.TargetNumber)
                return 0;

            DiceRiskProfile profile = _aggressiveWhenLowHp && context.SelfHp <= context.SelfMaxHp * _lowHpRatio ? DiceRiskProfile.Aggressive : _profile;
            float stopScore = EnemyRollPolicy.StopScore(context.RawTotal, context.TargetNumber, profile);
            float bestScore = float.NegativeInfinity;
            int bestSlot = -1, bestValue = 0;
            int count = Math.Min(32, Math.Min(context.SlotCount, context.Slots.Length));
            for (int i = 0; i < count; i++)
            {
                if ((context.RollableMask & (1u << i)) == 0) continue;
                Dice.DiceSlot slot = context.Slots[i];
                if (slot == null || slot.Sealed || slot.UsageLimitReached) continue;
                Dice.DiceDefinition definition = slot.Definition;
                if (!_faces.TryGetValue(definition, out int[] faces))
                {
                    faces = new int[definition.FaceCount];
                    for (int f = 0; f < faces.Length; f++) faces[f] = definition.GetFace(f);
                    _faces.Add(definition, faces);
                }

                float score = EnemyRollPolicy.Evaluate(faces, definition.Mode == Dice.DiceRollMode.Choose, context.RawTotal, context.TargetNumber, profile, out int value, out _);
                if (bestSlot >= 0 && score <= bestScore + EnemyRollPolicy.ScoreTolerance) continue;
                bestSlot = i;
                bestValue = value;
                bestScore = score;
            }

            if (bestSlot < 0 || bestScore <= stopScore + EnemyRollPolicy.ScoreTolerance) return 0;
            buffer[0] = new Dice.DiceSelection(bestSlot, bestValue);
            return 1;
        }

        public Team.BattleAction DecideAction(in Team.EnemyActionContext context)
        {
            if (!context.HasAiState) throw new ArgumentException("BattleFlow의 AI 공개 상태 전달 코드를 적용하세요.");
            var enemy = new BattleFighterState(context.SelfHp, context.SelfMaxHp, context.SelfAttack, context.SelfTotal, context.SelfCounterLeft, context.SelfCounterBanned);
            var player = new BattleFighterState(context.OpponentHp, context.OpponentMaxHp, context.OpponentAttack, context.OpponentTotal, context.OpponentCounterLeft, context.OpponentCounterBanned);
            var input = new EnemyActionContext(enemy, player, context.TargetNumber, context.PlayerComboCount, true, _lastAction, _repeatedActions, context.Rules);
            lastActionResult = EnemyActionDecision.Decide(input, _random.NextDouble(), _settings);
            switch (lastActionResult.action)
            {
                case EnemyActionType.Attack: return Team.BattleAction.Attack;
                case EnemyActionType.Heal: return Team.BattleAction.Heal;
                case EnemyActionType.Counter: return Team.BattleAction.Counter;
                default: return Team.BattleAction.None;
            }
        }

        public void OnTurnResolved(in Team.TurnResult result)
        {
            rollResultCount = 0;
            // 단순 평가·선택 확정이 아니라 실제 실행된 결과로만 이력을 갱신한다.
            EnemyActionType action = result.Enemy.Acted || result.Enemy.CounterTriggered ? (EnemyActionType)(int)result.Enemy.Action : EnemyActionType.None;
            if (action == EnemyActionType.None)
            {
                _lastAction = EnemyActionType.None;
                _repeatedActions = 0;
                return;
            }
            _repeatedActions = action == _lastAction ? _repeatedActions + 1 : 1;
            _lastAction = action;
        }

        public void OnRollResolved(in Dice.DiceRollBatch batch)
        {
            if (batch.Count != 1 || rollResultCount >= _rolledFaces.Length)
                throw new ArgumentException("한 번에 1개·턴당 최대 3회의 실제 굴림 결과만 전달하세요.");
            _rolledFaces[rollResultCount++] = batch.R0;
        }
    }
}
