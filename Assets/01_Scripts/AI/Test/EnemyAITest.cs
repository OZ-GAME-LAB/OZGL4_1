using System;
using System.Collections.Generic;
using UnityEngine;
using Core;

namespace AI
{
    // 주사위 조합, 굴리기 및 스탑 판단과 턴 상태 테스트

    public class EnemyAITest : MonoBehaviour
    {
        [Serializable]
        private class TestDice
        {
            public string name = "일반 주사위";
            public int[] faces = { 1, 2, 3, 4, 5, 6 };
        }

        [Header("Battle Settings")]
        [SerializeField] private int _targetNumber = 11;
        [SerializeField] private int _currentSum = 4;

        [Header("Dice Settings")]
        [SerializeField]
        private TestDice[] _diceList =
        {
            new TestDice
            {
                name = "일반 주사위 A"
            },

            new TestDice
            {
                name = "일반 주사위 B"
            }
        };

        private DiceTurnState _turnState;
        private int _turnSum;
        private bool _isStopped;
        private string _stopReason;

        public int targetNumber => _targetNumber;
        public int currentSum => _turnState == null ? _currentSum : _turnSum;
        public bool isInitialized => _turnState != null;
        public bool isStopped => _isStopped;
        public string stopReason => _stopReason;
        public int turnNumber => _turnState == null ? 0 : _turnState.turnNumber;
        public int usedCount => _turnState == null ? 0 : _turnState.usedCount;
        public int remainingCount => _turnState == null ? 0 : _turnState.remainingCount;

        [ContextMenu("Initialize Turn Test")]
        public void InitializeTest()
        {
            if (!ValidateSettings())
            {
                return;
            }

            _turnState = new DiceTurnState(_diceList.Length);
            _turnSum = _currentSum;
            _isStopped = false;
            _stopReason = string.Empty;

            Utils.Log("========== 턴 테스트 초기화 ==========");
            LogTurnState();
        }

        [ContextMenu("Run AI Test")]
        public void RunTest()
        {
            if (!EnsureInitialized())
            {
                return;
            }

            Utils.Log("========== 굴리기 / 스탑 평가 ==========");
            LogTurnState();

            if (_isStopped)
            {
                Utils.Log($"이미 스탑한 턴입니다. 사유 : {_stopReason}");
                return;
            }

            int[][] availableFaces = GetAvailableDiceFaces(out int[] originalIndices);

            if (_turnSum < _targetNumber && availableFaces.Length > 0)
            {
                List<DiceDecisionResult> combinations = DiceDecision.EvaluateCombinations(availableFaces, _turnSum, _targetNumber);

                Utils.Log($"전체 조합 개수 : {combinations.Count}");

                foreach (DiceDecisionResult combination in combinations)
                {
                    int[] selectedIndices = ConvertToOriginalIndices(combination.selectedIndices, originalIndices);

                    Utils.Log($"{GetDiceNames(selectedIndices)} | 블랙잭 : {combination.probability.blackjackProbability:P2} | 버스트 : {combination.probability.burstProbability:P2} | 점수 : {combination.score:F2}");
                }
            }

            RollStopDecisionResult decision = DiceRollDecision.Decide(availableFaces, _turnSum, _targetNumber);

            LogDecision(decision, originalIndices);

            Utils.Log("평가만 수행했습니다. 턴 상태는 변경되지 않았습니다.");
        }

        [ContextMenu("Execute AI Step")]
        public void ExecuteAIAction()
        {
            if (!EnsureInitialized())
            {
                return;
            }

            if (_isStopped)
            {
                Utils.Log($"이미 스탑한 턴입니다. 다음 턴을 시작해주세요. 사유 : {_stopReason}");
                return;
            }

            int[][] availableFaces = GetAvailableDiceFaces(out int[] originalIndices);

            RollStopDecisionResult decision = DiceRollDecision.Decide(availableFaces, _turnSum, _targetNumber);

            Utils.Log("========== AI 판단 실행 ==========");
            LogDecision(decision, originalIndices);

            if (!decision.shouldRoll)
            {
                StopTurn(decision.reason);
                LogTurnState();
                return;
            }

            int[] selectedIndices = ConvertToOriginalIndices(decision.diceDecision.selectedIndices, originalIndices);

            long rolledSum = 0;
            string[] rollDetails = new string[selectedIndices.Length];

            for (int i = 0; i < selectedIndices.Length; i++)
            {
                int originalIndex = selectedIndices[i];
                TestDice dice = _diceList[originalIndex];

                int faceIndex = UnityEngine.Random.Range(0, dice.faces.Length);
                int faceValue = dice.faces[faceIndex];

                rolledSum += faceValue;
                rollDetails[i] = $"{dice.name}[인덱스 {originalIndex}] : {faceValue}";
            }

            long finalSum = Math.Max(0L, _turnSum + rolledSum);

            if (finalSum > int.MaxValue)
            {
                Utils.LogError("총합이 int 범위를 초과했습니다. 테스트 눈금을 확인해주세요.");
                return;
            }

            if (!_turnState.TryUseDice(selectedIndices))
            {
                Utils.LogError("주사위 사용 처리에 실패했습니다.");
                return;
            }

            int previousSum = _turnSum;
            _turnSum = (int)finalSum;

            foreach (string detail in rollDetails)
            {
                Utils.Log(detail);
            }

            Utils.Log($"이번 눈금 합 : {rolledSum}");
            Utils.Log($"현재 총합 : {previousSum} → {_turnSum}");

            if (_turnSum > _targetNumber)
            {
                StopTurn("버스트로 이번 턴은 행동불능입니다.");
            }
            else if (_turnSum == _targetNumber)
            {
                StopTurn("블랙잭을 달성했습니다.");
            }
            else if (_turnState.remainingCount == 0)
            {
                StopTurn("모든 주사위를 사용했습니다.");
            }
            else
            {
                Utils.Log("다음 Execute AI Step에서 굴리기 / 스탑을 다시 판단합니다.");
            }

            LogTurnState();
        }

        [ContextMenu("Begin Next Turn")]
        public void BeginNextTurn()
        {
            if (!EnsureInitialized())
            {
                return;
            }

            _turnState.BeginNextTurn();
            _turnSum = 0;
            _isStopped = false;
            _stopReason = string.Empty;

            Utils.Log("========== 다음 턴 시작 ==========");
            LogTurnState();
        }

        private void StopTurn(string reason)
        {
            _isStopped = true;
            _stopReason = reason;

            Utils.Log($"스탑 확정 : {reason}");
        }

        private void LogDecision(RollStopDecisionResult decision, int[] originalIndices)
        {
            Utils.Log($"스탑 점수 : {decision.stopScore:F2}");

            if (decision.diceDecision.selectedIndices != null)
            {
                int[] selectedIndices = ConvertToOriginalIndices(decision.diceDecision.selectedIndices, originalIndices);

                Utils.Log($"최적 굴리기 조합 : {GetDiceNames(selectedIndices)}");
                Utils.Log($"굴리기 점수 : {decision.diceDecision.score:F2}");
            }

            Utils.Log($"AI 판단 : {(decision.shouldRoll ? "굴리기" : "스탑")}");
            Utils.Log($"판단 사유 : {decision.reason}");
        }

        private bool ValidateSettings()
        {
            if (_diceList == null || _diceList.Length == 0 || _diceList.Length > 5)
            {
                Utils.LogWarning("테스트 주사위는 1~5개까지 설정해주세요.");
                return false;
            }

            if (_targetNumber <= 0)
            {
                Utils.LogWarning("목표 숫자는 0보다 커야 합니다.");
                return false;
            }

            if (_currentSum < 0)
            {
                Utils.LogWarning("시작 총합은 0 이상이어야 합니다.");
                return false;
            }

            for (int i = 0; i < _diceList.Length; i++)
            {
                if (_diceList[i] == null || _diceList[i].faces == null || _diceList[i].faces.Length == 0)
                {
                    Utils.LogWarning($"주사위 인덱스 {i}의 눈금이 비어 있습니다.");
                    return false;
                }
            }

            return true;
        }

        private bool EnsureInitialized()
        {
            if (!ValidateSettings())
            {
                return false;
            }

            if (_turnState == null)
            {
                InitializeTest();
            }

            if (_turnState.diceCount != _diceList.Length)
            {
                Utils.LogWarning("주사위 개수가 변경되었습니다. Initialize Turn Test를 눌러주세요.");
                return false;
            }

            return true;
        }

        private int[][] GetAvailableDiceFaces(out int[] originalIndices)
        {
            originalIndices = _turnState.GetAvailableIndices();

            int[][] availableFaces = new int[originalIndices.Length][];

            for (int i = 0; i < originalIndices.Length; i++)
            {
                availableFaces[i] = _diceList[originalIndices[i]].faces;
            }

            return availableFaces;
        }

        private int[] ConvertToOriginalIndices(int[] selectedIndices, int[] originalIndices)
        {
            int[] convertedIndices = new int[selectedIndices.Length];

            for (int i = 0; i < selectedIndices.Length; i++)
            {
                convertedIndices[i] = originalIndices[selectedIndices[i]];
            }

            return convertedIndices;
        }

        private string GetDiceNames(int[] indices)
        {
            string[] names = new string[indices.Length];

            for (int i = 0; i < indices.Length; i++)
            {
                int index = indices[i];
                names[i] = $"{_diceList[index].name}[인덱스 {index}]";
            }

            return string.Join(" + ", names);
        }

        private void LogTurnState()
        {
            Utils.Log($"턴 : {_turnState.turnNumber}");
            Utils.Log($"목표 숫자 : {_targetNumber}");
            Utils.Log($"현재 총합 : {_turnSum}");
            Utils.Log($"사용 : {_turnState.usedCount} / 남음 : {_turnState.remainingCount}");
            Utils.Log($"턴 상태 : {(_isStopped ? "스탑" : "판단 가능")}");

            for (int i = 0; i < _diceList.Length; i++)
            {
                string state = _turnState.IsUsed(i) ? "사용 완료" : "사용 가능";

                Utils.Log($"{_diceList[i].name}[인덱스 {i}] : {state}");
            }
        }
    }
}