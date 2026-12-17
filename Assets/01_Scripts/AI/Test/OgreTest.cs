using System;
using AI.MidBoss;
using Core;
using UnityEngine;
using Team = DiceHero.GameSystem.Battle;

namespace AI.Tests
{
    /// <summary>분노 경계값·선후공·회복·AI 가상 계산을 검사한다. GameData와 저장 파일은 변경하지 않는다.</summary>
    public sealed class OgreTest : MonoBehaviour
    {
        [ContextMenu("오우거 분노 테스트 실행")]
        public void RunTest()
        {
            try
            {
                int count = Verify();
                Utils.Log($"<color=#FFAA55>[오우거 분노 테스트] {count}개 통과</color>");
            }
            catch (Exception exception)
            {
                Utils.LogError($"[오우거 분노 테스트] 실패: {exception.Message}");
            }
        }

        public static int Verify()
        {
            int count = 0;
            var rage = Ogre.Instance;
            Check(rage.GetAttackBonus(Team.BattleAction.Attack, 51, 100) == 0, "51% 비활성", ref count);
            Check(rage.GetAttackBonus(Team.BattleAction.Attack, 50, 100) == 0, "정확히 50% 비활성", ref count);
            Check(rage.GetAttackBonus(Team.BattleAction.Attack, 49, 100) == 2, "49% 활성", ref count);
            Check(rage.GetAttackBonus(Team.BattleAction.Attack, 50, 101) == 2, "소수 경계 아래", ref count);
            Check(rage.GetAttackBonus(Team.BattleAction.Attack, 51, 101) == 0, "소수 경계 위", ref count);
            Check(rage.GetAttackBonus(Team.BattleAction.Attack, 0, 100) == 0, "사망 시 비활성", ref count);
            Check(rage.GetAttackBonus(Team.BattleAction.Attack, 1, 0) == 0, "잘못된 최대 체력", ref count);
            Check(rage.GetAttackBonus(Team.BattleAction.Heal, 49, 100) == 0, "힐 강화 없음", ref count);
            Check(rage.GetAttackBonus(Team.BattleAction.Counter, 49, 100) == 0, "카운터 강화 없음", ref count);

            var player = new Team.SideInput(1, 200, 200, 1, 1, false, Team.BattleAction.Attack);
            var enemy = new Team.SideInput(5, 50, 100, 10, 1, false, Team.BattleAction.Attack, rage);
            var input = new Team.TurnInput(in player, in enemy, 21, 0);
            var rules = Team.BattleRuleSet.Default;
            var result = Team.BattleResolver.Resolve(in input, in rules);
            Check(result.PlayerActedFirst && result.Enemy.HpAfter == 48 && result.Enemy.Power == 17, "선공 피해로 즉시 분노", ref count);
            Check(enemy.Attack == 10, "원본 공격력 유지", ref count);
            var repeated = Team.BattleResolver.Resolve(in input, in rules);
            Check(repeated.Enemy.Power == 17, "반복 계산 중첩 없음", ref count);

            var aiPlayer = new BattleFighterState(200, 200, 1, 1, 1);
            var aiEnemy = new BattleFighterState(50, 100, 10, 5, 1, attackModifier: rage);
            var preview = BattleTurnResolver.Preview(aiPlayer, EnemyActionType.Attack, aiEnemy, EnemyActionType.Attack, 21);
            Check(preview.enemyResult.power == result.Enemy.Power && preview.player.hp == result.Player.HpAfter, "AI 미리보기와 실제 판정 일치", ref count);
            Check(aiEnemy.Copy(hp: 49).attackModifier == rage, "AI 상태 복사 시 효과 유지", ref count);

            player = new Team.SideInput(1, 200, 200, 1, 1, false, Team.BattleAction.Heal);
            enemy = new Team.SideInput(5, 35, 100, 10, 1, false, Team.BattleAction.Heal, rage);
            input = new Team.TurnInput(in player, in enemy, 21, 0);
            result = Team.BattleResolver.Resolve(in input, in rules);
            Check(result.Enemy.Power == 15 && result.Enemy.HpAfter == 50, "회복량은 기본 위력", ref count);
            enemy = new Team.SideInput(5, result.Enemy.HpAfter, 100, 10, 1, false, Team.BattleAction.Attack, rage);
            input = new Team.TurnInput(in player, in enemy, 21, 0);
            result = Team.BattleResolver.Resolve(in input, in rules);
            Check(result.Enemy.Power == 15, "정확히 50%까지 회복 후 분노 해제", ref count);

            player = new Team.SideInput(5, 200, 200, 0, 1, false, Team.BattleAction.Attack);
            enemy = new Team.SideInput(1, 50, 100, 10, 1, false, Team.BattleAction.Attack, rage);
            input = new Team.TurnInput(in player, in enemy, 21, 0);
            result = Team.BattleResolver.Resolve(in input, in rules);
            Check(!result.PlayerActedFirst && result.Enemy.Power == 11 && result.Enemy.HpAfter == 45, "오우거 선공에는 이후 피해를 소급하지 않음", ref count);

            player = new Team.SideInput(1, 200, 200, 0, 1, false, Team.BattleAction.Heal);
            enemy = new Team.SideInput(21, 49, 100, 10, 1, false, Team.BattleAction.Attack, rage);
            input = new Team.TurnInput(in player, in enemy, 21, 0);
            result = Team.BattleResolver.Resolve(in input, in rules);
            Check(result.Enemy.Power == 66, "블랙잭 배율 전 공격력 추가", ref count);
            enemy = new Team.SideInput(22, 49, 100, 10, 1, false, Team.BattleAction.Attack, rage);
            input = new Team.TurnInput(in player, in enemy, 21, 0);
            result = Team.BattleResolver.Resolve(in input, in rules);
            Check(!result.Enemy.Acted && result.Enemy.Power == 0, "버스트 행동 불가 유지", ref count);
            enemy = new Team.SideInput(5, 49, 100, 10, 1, false, Team.BattleAction.Attack);
            input = new Team.TurnInput(in player, in enemy, 21, 0);
            result = Team.BattleResolver.Resolve(in input, in rules);
            Check(result.Enemy.Power == 15, "효과 없는 적은 기존 계산", ref count);
            return count;
        }

        private static void Check(bool passed, string name, ref int count)
        {
            if (!passed) throw new InvalidOperationException(name);
            count++;
            Utils.Log($"<color=#8DE5A1>[분노 확인] {name}</color>");
        }
    }
}