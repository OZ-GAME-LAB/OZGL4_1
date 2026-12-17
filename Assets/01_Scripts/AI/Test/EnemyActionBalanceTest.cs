using System;
using Core;
using UnityEngine;

namespace AI.Tests
{
    /// <summary>회복 가중치와 선후공 판단을 고정 입력으로 확인한다. 실제 전투·데이터·저장 파일은 변경하지 않는다.</summary>
    public sealed class EnemyActionBalanceTest : MonoBehaviour
    {
        [ContextMenu("공통 AI 회복·선공 테스트 실행")]
        public void RunTest()
        {
            try { Utils.Log($"<color=#8DE5A1>[회복·선공 테스트] {Verify()}개 통과</color>"); }
            catch (Exception error) { Utils.LogError($"[회복·선공 테스트] 실패: {error.Message}"); }
        }

        public static int Verify()
        {
            int count = 0;
            var settings = EnemyActionSettings.Default;
            var player = new BattleFighterState(100, 100, 0, 6, 0);
            var enemy = new BattleFighterState(60, 100, 0, 8, 0);
            var context = new EnemyActionContext(enemy, player, 21, 0, true);
            var analysis = EnemyActionDecision.Analyze(context, settings);
            Check(Find(analysis, EnemyActionType.Attack).probability > Find(analysis, EnemyActionType.Heal).probability, "일반 회복보다 유효한 공격 선호", ref count);
            Check(Find(analysis, EnemyActionType.Heal).probability > 0d, "체력 60%에서도 힐 후보 유지", ref count);
            Check(analysis.reason.Contains("플레이어 선공"), "총합이 낮은 플레이어 선공 표시", ref count);

            enemy = new BattleFighterState(5, 100, 1, 1, 0);
            player = new BattleFighterState(100, 100, 1, 5, 0);
            context = new EnemyActionContext(enemy, player, 21, 0, true);
            analysis = EnemyActionDecision.Analyze(context, settings);
            var heal = BattleTurnResolver.Preview(player, EnemyActionType.Attack, enemy, EnemyActionType.Heal, 21);
            var attack = BattleTurnResolver.Preview(player, EnemyActionType.Attack, enemy, EnemyActionType.Attack, 21);
            Check(!heal.playerActedFirst && heal.enemy.hp == 1, "선공 힐로 치명타 생존", ref count);
            Check(attack.enemy.hp == 0, "같은 상황에서 공격하면 사망", ref count);
            Check(Find(analysis, EnemyActionType.Heal).probability > Find(analysis, EnemyActionType.Attack).probability, "생존용 선공 힐 우선", ref count);
            Check(analysis.reason.Contains("적 선공"), "총합이 낮은 적 선공 표시", ref count);

            enemy = new BattleFighterState(5, 100, 0, 8, 1);
            player = new BattleFighterState(100, 100, 0, 6, 0);
            context = new EnemyActionContext(enemy, player, 21, 0, true);
            analysis = EnemyActionDecision.Analyze(context, settings);
            heal = BattleTurnResolver.Preview(player, EnemyActionType.Attack, enemy, EnemyActionType.Heal, 21);
            Check(heal.playerActedFirst && !heal.enemyResult.acted && heal.enemyResult.healedAmount == 0, "후공 힐 전에 사망하면 회복량 0", ref count);
            Check(Find(analysis, EnemyActionType.Counter).probability > Find(analysis, EnemyActionType.Heal).probability, "후공 회복보다 생존 가능한 카운터 고려", ref count);

            enemy = new BattleFighterState(50, 100, 2, 3, 0);
            player = new BattleFighterState(5, 100, 0, 7, 0);
            analysis = EnemyActionDecision.Analyze(new EnemyActionContext(enemy, player, 21, 0, true), settings);
            Check(Find(analysis, EnemyActionType.Attack).probability == 1d, "선공 확정 처치 기회 유지", ref count);

            enemy = new BattleFighterState(5, 100, 1, 5, 0);
            player = new BattleFighterState(100, 100, 0, 5, 0);
            context = new EnemyActionContext(enemy, player, 21, 0, true);
            analysis = EnemyActionDecision.Analyze(context, settings);
            heal = BattleTurnResolver.Preview(player, EnemyActionType.Attack, enemy, EnemyActionType.Heal, 21);
            Check(heal.playerActedFirst && !heal.enemyResult.acted, "동점은 플레이어 선공", ref count);
            Check(analysis.reason.Contains("동점"), "동점 선공 규칙 표시", ref count);

            enemy = new BattleFighterState(100, 100, 0, 8, 0);
            analysis = EnemyActionDecision.Analyze(new EnemyActionContext(enemy, player, 21, 0, true), settings);
            Check(!Has(analysis, EnemyActionType.Heal), "최대 체력에서 힐 제외", ref count);
            enemy = new BattleFighterState(50, 100, 0, 22, 0);
            analysis = EnemyActionDecision.Analyze(new EnemyActionContext(enemy, player, 21, 0, true), settings);
            Check(analysis.options.Count == 0, "적 버스트 시 행동 없음", ref count);
            return count;
        }

        private static bool Has(EnemyActionAnalysis analysis, EnemyActionType action)
        {
            foreach (var option in analysis.options) if (option.action == action) return true;
            return false;
        }

        private static EnemyActionOption Find(EnemyActionAnalysis analysis, EnemyActionType action)
        {
            foreach (var option in analysis.options) if (option.action == action) return option;
            throw new InvalidOperationException($"행동 후보 없음: {action}");
        }

        private static void Check(bool passed, string name, ref int count)
        {
            if (!passed) throw new InvalidOperationException(name);
            count++;
            Utils.Log($"<color=#8DE5A1>[회복·선공 확인] {name}</color>");
        }
    }
}