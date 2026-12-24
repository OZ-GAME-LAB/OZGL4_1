using System;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;

namespace Data
{
    /// <summary>
    /// [임시] 전투 흐름을 돌려 보기 위한 단순 AI. AI 파트의 IEnemyBrain 구현이 나오면 이 파일은 지운다.
    /// 교체: factory.CreateBrain = enc => new 실제AI();
    /// - 굴리기: 평균값으로 목표 숫자에 가장 가까워지는 주사위를 고른다. 넘길 것 같으면 스탑.
    /// - 행동: HP가 낮으면 힐, 플레이어 총합이 높으면 카운터, 그 외 공격 (기획서 8장).
    /// </summary>
    public sealed class TempEnemyBrain : IEnemyBrain, IEnemyBattleLifecycle
    {
        private const float HighTotalRatio = 0.8f;   // 플레이어 총합이 목표의 80% 이상이면 "높은 합"

        private int _lastFace;

        void IEnemyBattleLifecycle.OnBattleStarted() => _lastFace = 0;
        void IEnemyBattleLifecycle.OnRollResolved(in DiceRollBatch batch) => _lastFace = batch.R0.Value;
        void IEnemyBattleLifecycle.OnTurnResolved(in TurnResult result) => _lastFace = 0;

        public int DecideRoll(in EnemyRollContext context, DiceSelection[] buffer)
        {
            if (context.RawTotal >= context.TargetNumber) return 0;

            bool firstRoll = context.RollCount == 0;   // 첫 굴림은 반드시 한다
            float bestGap = firstRoll ? float.MaxValue : context.TargetNumber - context.RawTotal;
            bool found = false;

            for (int i = 0; i < context.SlotCount; i++)
            {
                if ((context.RollableMask & (1u << i)) == 0) continue;

                DiceDefinition def = context.Slots[i].Definition;
                if (DiceRoller.WouldRollBeFatal(def.Effect, context.SelfHp, context.SelfMaxHp)) continue;
                if (def.Effect == DiceEffect.Fate)
                {
                    long face = DiceRoller.GetFateFace(context.RawTotal, context.TargetNumber);
                    if (face <= int.MaxValue)
                        Consider(i, face, 0, context, buffer);
                }
                else if (def.Effect == DiceEffect.CopyLastFace)
                {
                    if (context.RollCount > 0)
                        Consider(i, _lastFace, 0, context, buffer);
                }
                else if (def.Mode == DiceRollMode.Choose)
                {
                    for (int f = 0; f < def.FaceCount; f++)
                        Consider(i, def.GetFace(f), def.GetFace(f), context, buffer);
                }
                else
                {
                    Consider(i, Average(context.Slots[i], context.RawTotal, context.TargetNumber), 0, context, buffer);
                }
            }
            return found ? 1 : 0;

            void Consider(int slot, float expected, int chosen, in EnemyRollContext ctx, DiceSelection[] output)
            {
                float total = ctx.RawTotal + expected;
                if (!firstRoll && total > ctx.TargetNumber) return;

                float gap = Math.Abs(ctx.TargetNumber - total);
                if (gap >= bestGap) return;

                bestGap = gap;
                found = true;
                output[0] = new DiceSelection(slot, chosen);
            }
        }

        public BattleAction DecideAction(in EnemyActionContext context)
        {
            if (context.SelfHp <= context.SelfMaxHp * GameData.Config.enemyHealHpRatio) return BattleAction.Heal;
            if (context.CanCounter && context.OpponentTotal >= context.TargetNumber * HighTotalRatio) return BattleAction.Counter;
            return BattleAction.Attack;
        }

        private static float Average(DiceSlot slot, int rawTotal, int targetNumber)
        {
            DiceDefinition def = slot.Definition;
            long sum = 0;
            for (int i = 0; i < def.FaceCount; i++) sum += DiceRoller.GetAdjustedFace(def.GetFace(i), def.Effect, slot.UsesThisBattle, rawTotal, targetNumber);
            return (float)sum / def.FaceCount;
        }
    }
}
