using System;
using UnityEngine;
using Core;

namespace AI
{
    // Inspector에서 공격, 힐, 카운터 판단 테스트

    public class EnemyActionAITest : MonoBehaviour
    {
        [Header("Battle Settings")]
        [SerializeField] private int _targetNumber = 21;
        [SerializeField] private bool _totalsRevealed = true;

        [Header("Enemy Settings")]
        [SerializeField] private int _enemyHp = 100;
        [SerializeField] private int _enemyMaxHp = 100;
        [SerializeField] private int _enemySum = 10;
        [SerializeField] private int _remainingCounterCount = 1;

        [Header("Player Settings")]
        [SerializeField] private int _playerSum = 10;

        [Header("AI Settings")]
        [SerializeField, Range(0f, 1f)] private float _healHpRatio = 0.3f;
        [SerializeField, Range(0f, 1f)] private float _counterSumRatio = 0.8f;

        private bool _hasResult;
        private EnemyActionDecisionResult _lastResult;

        public bool hasResult => _hasResult;
        public string lastActionText => _hasResult ? GetActionName(_lastResult.action) : "평가 전";
        public string lastReason => _hasResult ? _lastResult.reason : string.Empty;

        [ContextMenu("Run Action AI Test")]
        public void RunTest()
        {
            _hasResult = false;

            EnemyActionContext context = new EnemyActionContext(_enemyHp, _enemyMaxHp, _enemySum, _playerSum, _targetNumber, _remainingCounterCount, _totalsRevealed);

            try
            {
                _lastResult = EnemyActionDecision.Decide(context, _healHpRatio, _counterSumRatio);
                _hasResult = true;
            }
            catch (ArgumentException exception)
            {
                Utils.LogWarning($"행동 AI 테스트 설정 오류 : {exception.Message}");
                return;
            }

            Utils.Log("========== 행동 AI 테스트 ==========");
            Utils.Log($"목표 숫자 : {_targetNumber}");
            Utils.Log($"양쪽 총합 공개 : {_totalsRevealed}");
            Utils.Log($"적 HP : {_enemyHp} / {_enemyMaxHp}");
            Utils.Log($"적 HP 비율 : {(float)_enemyHp / _enemyMaxHp:P2}");
            Utils.Log($"적 총합 : {_enemySum}");
            Utils.Log($"플레이어 총합 : {_playerSum}");
            Utils.Log($"남은 카운터 횟수 : {_remainingCounterCount}");
            Utils.Log($"힐 기준 : HP {_healHpRatio:P0} 이하");
            Utils.Log($"카운터 기준 : 목표 숫자의 {_counterSumRatio:P0} 이상");
            Utils.Log($"선택 행동 : {GetActionName(_lastResult.action)}");
            Utils.Log($"판단 사유 : {_lastResult.reason}");
            Utils.Log("판단만 수행했습니다. HP와 카운터 횟수는 변경되지 않았습니다.");
            Utils.Log("====================================");
        }

        private string GetActionName(EnemyActionType action)
        {
            switch (action)
            {
                case EnemyActionType.Attack:
                    return "공격";

                case EnemyActionType.Heal:
                    return "힐";

                case EnemyActionType.Counter:
                    return "카운터";

                default:
                    return "행동 없음";
            }
        }
    }
}