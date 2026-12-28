using System;
using UnityEngine;
using Core;
using Data;

namespace AI
{
    public class EnemyAIIntegrationTest : MonoBehaviour
    {
        [Serializable]
        private class TestDice
        {
            public string name = "일반 주사위";
            public int[] faces = { 1, 2, 3, 4, 5, 6 };
            public bool canChooseValue;
            public int perBattleLimit;
        }

        [SerializeField] private bool _useGameData = true;
        [SerializeField] private GameDatabase _database;
        [SerializeField] private string _monsterId = "MON_SLIME";
        [SerializeField] private int _loop = 1;
        [SerializeField] private LoopPhase _loopPhase = LoopPhase.Start;
        [SerializeField] private bool _applyLoopScaling;
        [SerializeField] private bool _useTestDiceIds;
        [SerializeField] private string[] _testDiceIds = { "DICE_NORMAL", "DICE_NORMAL" };
        [SerializeField] private int _targetNumber = 11;
        [SerializeField] private int _initialSum = 0;
        [SerializeField] private int _initialComboCount = 0;
        [SerializeField] private TestDice[] _diceList = { new TestDice { name = "일반 주사위 A" }, new TestDice { name = "일반 주사위 B" } };
        [SerializeField] private int _enemyHp = 100;
        [SerializeField] private int _enemyMaxHp = 100;
        [SerializeField] private int _enemyAttackPower = 0;
        [SerializeField] private int _remainingCounterCount = 1;
        [SerializeField] private bool _enemyCounterBanned;
        [SerializeField] private int _playerHp = 100;
        [SerializeField] private int _playerMaxHp = 100;
        [SerializeField] private int _playerAttackPower = 0;
        [SerializeField] private int _playerCounterCount = 1;
        [SerializeField] private bool _playerCounterBanned;
        [SerializeField] private bool _playerStopped;
        [SerializeField] private int _playerSum = 9;
        [SerializeField] private EnemyActionType _playerAction = EnemyActionType.Attack;
        [SerializeField] private DiceRiskProfile _riskProfile = DiceRiskProfile.Balanced;
        [SerializeField] private bool _aggressiveWhenLowHp = true;
        [SerializeField, Range(0f, 1f)] private float _healHpRatio = 0.3f;
        [SerializeField, Range(0f, 1f)] private float _actionVariety = 0.7f;
        [SerializeField] private float _actionRepeatPenalty = 8f;
        [SerializeField] private float _counterUseCost = 10f;
        [SerializeField, Range(0f, 1f)] private float _counterChanceCap = 0.4f;
        [SerializeField] private bool _useFixedActionSeed;
        [SerializeField] private int _actionSeed = 1737;
        [SerializeField] private bool _useFixedFaceIndex;
        [SerializeField] private int _fixedFaceIndex;

        private EnemyAITurn _turn;
        private string[] _diceNames;
        private BattleFighterState _player;
        private BattleFighterState _enemy;
        private EnemyActionType _confirmedPlayerAction;
        private bool _resolved;
        private int _comboCount;
        // 행동 힐의 허용 조건이 아니라, 굴리기 저체력 성향 전환에만 사용한다.
        private float _battleHealHpRatio;
        private System.Random _actionRandom;
        private EnemyActionType _lastEnemyAction = EnemyActionType.None;
        private int _consecutiveEnemyActions;
        private string _dataSummary = "초기화 전";
        private BattleOutcome _outcome;
        private string _report = "전투 초기화 후 테스트를 시작하세요.";

        public bool isInitialized => _turn != null;
        public bool useGameData => _useGameData;
        public string dataSummary => _dataSummary;
        public string actionHistoryText => _lastEnemyAction == EnemyActionType.None ? "없음" : $"{ActionName(_lastEnemyAction)} {_consecutiveEnemyActions}회 연속";
        public bool canRoll => isInitialized && _turn.phase == EnemyAITurnPhase.Rolling && _outcome == BattleOutcome.Ongoing;
        public bool canReveal => isInitialized && _turn.phase == EnemyAITurnPhase.WaitingForReveal;
        public bool canResolve => isInitialized && _turn.phase == EnemyAITurnPhase.ActionChosen && !_resolved;
        public bool canBeginNextTurn => _resolved && _outcome == BattleOutcome.Ongoing;
        public int turnNumber => isInitialized ? _turn.turnNumber : 0;
        public int currentSum => isInitialized ? _turn.currentSum : 0;
        public int rawTotal => isInitialized ? _turn.rawTotal : 0;
        public int comboCount => _comboCount;
        public int usedCount => isInitialized ? _turn.usedCount : 0;
        public int remainingCount => isInitialized ? _turn.remainingCount : 0;
        public string hpText => isInitialized ? $"플레이어 {_player.hp}/{_player.maxHp} · 적 {_enemy.hp}/{_enemy.maxHp}" : "초기화 전";
        public string counterText => isInitialized ? $"플레이어 {_player.counterCount}회 · 적 {_enemy.counterCount}회" : "초기화 전";
        public string report => _report;
        public string phaseText => !isInitialized ? "초기화 전" : _resolved ? BattleTurnResolver.GetOutcomeText(_outcome) : canRoll ? "굴리기·스탑" : canReveal ? "공개 대기" : "행동 확정 · 전투 처리 대기";

        public void InitializeTest()
        {
            Run(() =>
            {
                if (_initialComboCount < 0) throw new ArgumentException("시작 콤보는 0 이상이어야 합니다.");
                EnemyDiceDefinition[] definitions;
                int target = _targetNumber, enemyHp = _enemyHp, enemyAttack = _enemyAttackPower, maxRollCount = 3;
                int enemyHealPower = 0;
                int enemyMaxHp = _enemyMaxHp;
                float healRatio = _healHpRatio;
                string summary;
                if (_useGameData)
                {
                    if (_database != null) GameData.Init(_database);
                    EnemyBattleData loaded = EnemyGameDataAdapter.Load(_monsterId, _loop, _loopPhase, _applyLoopScaling, _useTestDiceIds ? _testDiceIds ?? Array.Empty<string>() : null);
                    definitions = loaded.CopyDice();
                    target = loaded.targetNumber;
                    enemyHp = loaded.hp;
                    enemyMaxHp = loaded.hp;
                    enemyAttack = loaded.attackPower;
                    enemyHealPower = loaded.healPower;
                    maxRollCount = loaded.maxRollCount;
                    healRatio = loaded.healHpRatio;
                    summary = loaded.summary;
                }
                else
                {
                    if (_diceList == null || _diceList.Length == 0 || _diceList.Length > 5) throw new ArgumentException("수동 주사위는 1~5개로 설정하세요.");
                    if (!(healRatio >= 0f && healRatio <= 1f)) throw new ArgumentException("힐 기준은 0부터 1 사이여야 합니다.");
                    definitions = new EnemyDiceDefinition[_diceList.Length];
                    for (int i = 0; i < definitions.Length; i++)
                    {
                        TestDice dice = _diceList[i];
                        if (dice == null) throw new ArgumentException("수동 주사위가 비어 있습니다.");
                        definitions[i] = new EnemyDiceDefinition($"MANUAL_{i}", dice.name, dice.faces, dice.canChooseValue, dice.perBattleLimit);
                    }
                    summary = $"수동 입력 모드 · 적 HP {enemyHp}/{enemyMaxHp} · 공격력 {enemyAttack} · 목표 {target}";
                }
                string[] names = new string[definitions.Length];
                for (int i = 0; i < definitions.Length; i++) names[i] = definitions[i].name;
                BattleFighterState player = new BattleFighterState(_playerHp, _playerMaxHp, _playerAttackPower, 0, _playerCounterCount, _playerCounterBanned);
                BattleFighterState enemy = new BattleFighterState(enemyHp, enemyMaxHp, enemyAttack, 0, _remainingCounterCount, _enemyCounterBanned, healPower: enemyHealPower);
                BattleTurnResolver.ValidateFighter(player);
                BattleTurnResolver.ValidateFighter(enemy);
                if (player.hp <= 0 || player.hp > player.maxHp || enemy.hp <= 0 || enemy.hp > enemy.maxHp || player.attackPower < 0 || enemy.attackPower < 0)
                    throw new ArgumentException("시작 HP는 1부터 최대 HP 사이, 공격력은 0 이상이어야 합니다.");
                EnemyAITurn turn = new EnemyAITurn(definitions, _initialSum, target, _riskProfile, maxRollCount);
                _turn = turn;
                _diceNames = names;
                _player = player;
                _enemy = enemy;
                _resolved = false;
                _comboCount = _initialComboCount;
                _battleHealHpRatio = healRatio;
                _actionRandom = new System.Random(_useFixedActionSeed ? _actionSeed : Guid.NewGuid().GetHashCode());
                _lastEnemyAction = EnemyActionType.None;
                _consecutiveEnemyActions = 0;
                _dataSummary = summary;
                _outcome = BattleOutcome.Ongoing;
                _playerStopped = false;
                SetReport("전투 시작", "#67D5FF", "새 전투 초기화 · HP와 카운터를 시작 설정값으로 복구했습니다.");
                foreach (string line in summary.Split('\n')) Log("데이터", "#67D5FF", line);
            });
        }

        public void EvaluateRoll()
        {
            Run(() =>
            {
                PrepareRoll();
                RollStopDecisionResult result = _turn.EvaluateRoll();
                SetReport("판단", "#FFD166", DecisionText(result) + "\n평가만 수행했습니다.");
            });
        }

        public void ExecuteRollStep()
        {
            Run(() =>
            {
                PrepareRoll();
                RollStopDecisionResult result = _turn.ExecuteRollStep(count => _useFixedFaceIndex ? _fixedFaceIndex : UnityEngine.Random.Range(0, count));
                int[] values = _turn.lastRolledValues;
                int[] indices = _turn.lastRolledIndices;
                string text = DecisionText(result);
                for (int i = 0; i < values.Length; i++) text += $"\n{_diceNames[indices[i]]} · 나온 눈금 {values[i]}";
                text += $"\n원본 합계 : {_turn.rawTotal} · 판정 총합 : {_turn.currentSum} · {phaseText}";
                if (canReveal) text += $"\n{_turn.stopReason}";
                _report = text;
                Log("판단", "#FFD166", DecisionText(result).Replace("\n", " | "));
                for (int i = 0; i < values.Length; i++) Log("굴리기", "#DCE3ED", $"{_diceNames[indices[i]]} · 나온 눈금 {values[i]}");
                Log("총합", "#67D5FF", $"원본 합계 {_turn.rawTotal} · 판정 총합 {_turn.currentSum}");
                if (canReveal) Log("스탑", "#FFD166", _turn.stopReason);
            });
        }

        public void RevealAndChooseAction()
        {
            Run(() =>
            {
                if (!Enum.IsDefined(typeof(EnemyActionType), _playerAction)) throw new ArgumentException("행동 설정을 확인하세요.");
                EnemyActionContext context = CreateActionContext();
                EnemyActionDecisionResult result = _turn.RevealAndChooseAction(context, _actionRandom.NextDouble(), ActionSettings());
                _player = context.player;
                _enemy = context.enemy;
                _confirmedPlayerAction = _playerAction;
                _report = $"적 선택 : {ActionName(result.action)}\n{result.reason}\n{AnalysisText(result.analysis)}";
                Log("공개", "#C792EA", $"총합 플레이어 {context.playerSum} / 적 {context.enemySum}");
                LogAnalysis(result.analysis);
                Log("행동 확정", "#80CBC4", $"{ActionName(result.action)} · {result.reason}");
            });
        }

        public void EvaluateAction()
        {
            Run(() =>
            {
                EnemyActionAnalysis analysis = EnemyActionDecision.Analyze(CreateActionContext(), ActionSettings());
                _report = AnalysisText(analysis) + "\n평가만 수행 · 선택 확정·난수 소비·이력 변경 없음";
                LogAnalysis(analysis);
            });
        }

        public void ResolveCombat()
        {
            Run(() =>
            {
                if (!canResolve) throw new InvalidOperationException("행동을 확정해야 하며, 같은 턴을 중복 처리할 수 없습니다.");
                BattleTurnResult result = BattleTurnResolver.Resolve(_player, _confirmedPlayerAction, _enemy, _turn.actionResult.action, _turn.targetNumber, _comboCount);
                _player = result.player;
                _enemy = result.enemy;
                _outcome = result.outcome;
                _resolved = true;
                _comboCount = result.comboCountAfter;
                EnemyActionType executed = result.enemyResult.acted || result.enemyResult.counterTriggered ? result.enemyResult.action : EnemyActionType.None;
                if (executed == EnemyActionType.None)
                {
                    _lastEnemyAction = EnemyActionType.None;
                    _consecutiveEnemyActions = 0;
                }
                else
                {
                    _consecutiveEnemyActions = executed == _lastEnemyAction ? _consecutiveEnemyActions + 1 : 1;
                    _lastEnemyAction = executed;
                }
                _report = string.Join("\n", result.logs);
                foreach (string entry in result.logs) Log("전투 처리", "#80CBC4", entry);
            });
        }

        public void BeginNextTurn()
        {
            Run(() =>
            {
                if (!canBeginNextTurn) throw new InvalidOperationException("턴 처리가 끝나고 양쪽이 생존했을 때만 다음 턴을 시작할 수 있습니다.");
                _turn.BeginNextTurn();
                _player = _player.Copy(sum: 0);
                _enemy = _enemy.Copy(sum: 0);
                _playerStopped = false;
                _resolved = false;
                SetReport("다음 턴", "#67D5FF", "주사위와 총합 초기화 · HP·카운터·콤보 유지");
            });
        }

        private void PrepareRoll()
        {
            if (!canRoll) throw new InvalidOperationException("굴리기 단계에서 실행하세요.");
            bool lowHp = (float)_enemy.hp / _enemy.maxHp <= _battleHealHpRatio;
            _turn.SetRiskProfile(_aggressiveWhenLowHp && lowHp ? DiceRiskProfile.Aggressive : _riskProfile);
        }

        private EnemyActionContext CreateActionContext()
        {
            if (!canReveal || !_playerStopped) throw new InvalidOperationException("양쪽이 모두 스탑한 뒤 행동을 평가하세요.");
            // _playerAction은 전달하지 않는다. 공개된 수치와 지난 적 행동만 전달한다.
            return new EnemyActionContext(_enemy.Copy(sum: _turn.rawTotal), _player.Copy(sum: _playerSum), _turn.targetNumber, _comboCount, true, _lastEnemyAction, _consecutiveEnemyActions);
        }

        private EnemyActionSettings ActionSettings()
        {
            return new EnemyActionSettings(_actionVariety, _actionRepeatPenalty, _counterUseCost, _counterChanceCap);
        }

        private string AnalysisText(EnemyActionAnalysis analysis)
        {
            if (analysis == null) return "평가 정보 없음";
            string text = $"공개 정보로 추정한 상대 행동: 공격 {analysis.playerAttackEstimate:P0} / 힐 {analysis.playerHealEstimate:P0} / 카운터 {analysis.playerCounterEstimate:P0}";
            foreach (EnemyActionOption option in analysis.options) text += $"\n{ActionName(option.action)} · 예상 점수 {option.score:F2} · 선택 확률 {option.probability:P1}";
            return text + $"\n{analysis.reason}";
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void LogAnalysis(EnemyActionAnalysis analysis)
        {
            Log("상대 추정", "#C792EA", $"공격 {analysis.playerAttackEstimate:P0} / 힐 {analysis.playerHealEstimate:P0} / 카운터 {analysis.playerCounterEstimate:P0} · 실제 선택 미참조");
            foreach (EnemyActionOption option in analysis.options) Log("행동 후보", "#FFD166", $"{ActionName(option.action)} · 예상 점수 {option.score:F2} · 선택 확률 {option.probability:P1}");
        }

        private string DecisionText(RollStopDecisionResult result)
        {
            string rollScore = result.diceDecision.selectedIndices == null ? "후보 없음" : result.diceDecision.score.ToString("F2");
            return $"성향 : {_turn.riskName}\n스탑 {result.stopScore:F2} / 굴리기 {rollScore}\n판단 : {(result.shouldRoll ? "굴리기" : "스탑")} · {result.reason}";
        }

        private void SetReport(string stage, string color, string text)
        {
            _report = text;
            Log(stage, color, text.Replace("\n", " | "));
        }

        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void Log(string stage, string color, string text)
        {
            Utils.Log($"<color={color}>[{stage}][{turnNumber}턴] {text}</color>");
        }

        private void Run(Action action)
        {
            try { action(); }
            catch (Exception exception) when (exception is ArgumentException || exception is InvalidOperationException || exception is OverflowException || exception is NotSupportedException)
            {
                _report = exception.Message;
                Utils.LogWarning($"<color=#FFB454>[확인] {exception.Message}</color>");
            }
        }

        private string ActionName(EnemyActionType action)
        {
            switch (action)
            {
                case EnemyActionType.Attack: return "공격";
                case EnemyActionType.Heal: return "힐";
                case EnemyActionType.Counter: return "카운터";
                default: return "행동 없음";
            }
        }
    }
}
