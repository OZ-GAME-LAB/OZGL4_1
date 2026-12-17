using System;
using AI.MidBoss;
using Core;
using UnityEngine;
using Team = DiceHero.GameSystem.Battle;

namespace AI.Tests
{
    /// <summary>등록·공격 성향·효과 판정·실제 상태 로그를 독립 입력으로 확인한다. GameData와 저장 파일은 변경하지 않는다.</summary>
    public sealed class MidBossTest : MonoBehaviour
    {
        [ContextMenu("공통 중간 보스 테스트 실행")]
        public void RunTest()
        {
            try { Utils.Log($"<color=#8DE5A1>[중간 보스 테스트] {Verify()}개 통과</color>"); }
            catch (Exception error) { Utils.LogError($"[중간 보스 테스트] 실패: {error.Message}"); }
        }

        public static int Verify()
        {
            int count = 0;
            var rule = MidBossRegistry.Get("MON_MID_OGRE");
            Check(rule == Ogre.Instance, "오우거 등록", ref count);
            Check(MidBossRegistry.Get("MON_SLIME") == null && MidBossRegistry.Get(null) == null, "일반 몬스터와 빈 ID 제외", ref count);
            Check(!rule.IsEffectActive(15, 30) && rule.IsEffectActive(14, 30), "50% 미만 경계", ref count);
            Check(!rule.IsEffectActive(0, 30), "사망 시 효과 해제", ref count);
            Check(rule.GetAttackBonus(Team.BattleAction.Attack, 15, 30) == 0, "평상시 추가 공격력 없음", ref count);
            Check(rule.GetAttackBonus(Team.BattleAction.Attack, 14, 30) == 2, "분노 공격만 +2", ref count);
            Check(rule.GetAttackBonus(Team.BattleAction.Heal, 14, 30) == 0 && rule.GetAttackBonus(Team.BattleAction.Counter, 14, 30) == 0, "힐과 카운터 강화 없음", ref count);

            var settings = new EnemyActionSettings(0.49f, 8f, 10f, 0.4f);
            var player = new BattleFighterState(45, 100, 0, 5, 1);
            var enemy = new BattleFighterState(15, 30, 1, 9, 0, attackModifier: rule);
            var normal = new BattleFighterState(15, 30, 1, 9, 0, attackModifier: new EffectOnly());
            var analysis = EnemyActionDecision.Analyze(new EnemyActionContext(enemy, player, 16, 0, true), settings);
            var baseline = EnemyActionDecision.Analyze(new EnemyActionContext(normal, player, 16, 0, true), settings);
            Check(Math.Abs(Find(analysis, EnemyActionType.Attack).score - Find(baseline, EnemyActionType.Attack).score - 20d) < 0.00001d, "평상시 공격 성향 +20", ref count);
            Check(Find(analysis, EnemyActionType.Attack).probability > Find(baseline, EnemyActionType.Attack).probability, "공격 확률 증가", ref count);
            Check(Find(analysis, EnemyActionType.Heal).probability > 0d, "힐 후보 유지", ref count);
            Check(rule.ActionProfile.GetBias(EnemyActionType.Attack, true) == 35d, "분노 시 공격 성향 +35", ref count);

            enemy = new BattleFighterState(5, 30, 1, 1, 0, attackModifier: rule);
            player = new BattleFighterState(100, 100, 1, 5, 0);
            analysis = EnemyActionDecision.Analyze(new EnemyActionContext(enemy, player, 16, 0, true), settings);
            Check(Find(analysis, EnemyActionType.Heal).probability > Find(analysis, EnemyActionType.Attack).probability, "공격보다 생존 힐이 필요한 상황", ref count);

            var p = new Team.SideInput(5, 45, 100, 0, 1, false, Team.BattleAction.Attack);
            var e = new Team.SideInput(9, 19, 30, 1, 0, false, Team.BattleAction.Heal, rule);
            var input = new Team.TurnInput(in p, in e, 16, 0);
            var rules = Team.BattleRuleSet.Default;
            var result = Team.BattleResolver.Resolve(in input, in rules);
            Check(result.Enemy.HpAfter == 24 && result.Enemy.Power == 10, "14/30 조건 충족 후 힐로 24/30 해제", ref count);
            var controller = new MidBossController();
            controller.Begin(new Team.EnemyBattleData { MaxHp = 30, Attack = 1, AttackModifier = rule });
            controller.OnTurnResolved(in input, in result);
            e = new Team.SideInput(9, 19, 30, 1, 0, false, Team.BattleAction.Attack, rule);
            input = new Team.TurnInput(in p, in e, 16, 0);
            result = Team.BattleResolver.Resolve(in input, in rules);
            Check(result.Enemy.Power == 12 && result.Enemy.HpAfter == 14, "피해 직후 분노 공격 계산", ref count);
            controller.OnTurnResolved(in input, in result);
            controller.End();
            return count;
        }

        private sealed class EffectOnly : IAttackModifier
        {
            public int GetAttackBonus(Team.BattleAction action, int hp, int maxHp) => Ogre.Instance.GetAttackBonus(action, hp, maxHp);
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
            Utils.Log($"<color=#8DE5A1>[중간 보스 확인] {name}</color>");
        }
    }
}