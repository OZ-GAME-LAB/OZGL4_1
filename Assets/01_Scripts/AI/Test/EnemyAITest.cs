using UnityEngine;

namespace AI

// 적 AI의 주사위 및 행동 판단을 검증하는 테스트 클래스.
{
    public class EnemyAITest : MonoBehaviour
    {
        [Header("Battle Settings")]
        [SerializeField] private int _targetNumber = 11;
        [SerializeField] private int _currentSum = 5;

        [Header("Dice Settings")]
        [SerializeField]
        private int[] _diceFaces =
        {
            1, 2, 3, 4, 5, 6
        };

        public int targetNumber => _targetNumber;
        public int currentSum => _currentSum;

        [ContextMenu("Run AI Test")]
        public void RunTest()
        {
            if (_diceFaces == null || _diceFaces.Length == 0)
            {
                Debug.LogWarning("주사위 눈금이 비어 있습니다.");
                return;
            }

            float blackjack =
                DiceProbability.CalculateBlackjackProbability(
                    _diceFaces, _currentSum, _targetNumber);

            float burst =
                DiceProbability.CalculateBurstProbability(
                    _diceFaces, _currentSum, _targetNumber);

            float normal = 1f - blackjack - burst;

            float expectedValue =
                DiceProbability.CalculateExpectedValue(_diceFaces);

            float expectedSum =
                DiceProbability.CalculateExpectedSum(
                    _diceFaces, _currentSum);

            Debug.Log(
                "========== AI TEST ==========\n" +
                $"목표 숫자 : {_targetNumber}\n" +
                $"현재 총합 : {_currentSum}\n" +
                $"주사위 눈금 : {string.Join(", ", _diceFaces)}\n" +
                "---------- 확률 계산 ----------\n" +
                $"일반 성공 확률 : {normal:P2}\n" +
                $"블랙잭 확률 : {blackjack:P2}\n" +
                $"버스트 확률 : {burst:P2}\n" +
                $"주사위 기대값 : {expectedValue:F2}\n" +
                $"예상 총합 : {expectedSum:F2}\n" +
                "============================="
            );
        }
    }
}