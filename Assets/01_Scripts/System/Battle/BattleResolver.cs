using Core;

namespace DiceHero.GameSystem.Battle
{
    /// <summary>
    /// 전투 1턴 판정 로직. 순수 C#(상태 없음, 할당 없음, MonoBehaviour 비의존)이라 EditMode 테스트가 쉽다.
    /// 흐름: 총합 보정 → 블랙잭/버스트 판정 → 콤보·배율 → 행동 유효성 보정 → 선공 순으로 실행(선공이 죽이면 후공 취소).
    /// </summary>
    public static class BattleResolver
    {
        /// <summary>카운터 약점 특성의 적이 카운터 이외로 입는 피해량.</summary>
        public const int ChipDamage = 1;

        public static int ClampTotal(int total) => total < 0 ? 0 : total;

        /// <summary>(총합 + 공격력) x 배율. 판정과 AI 미리보기가 같은 식을 쓰도록 공개. total은 0 보정된 값.</summary>
        public static int ComputePower(int total, int attack, int percent)
            => Scale(total + (attack > 0 ? attack : 0), percent);

        /// <summary>행동 시점의 체력으로 고유 효과를 계산한다. 원본 공격력은 변경하지 않는다.</summary>
        public static int ComputeActionPower(in SideInput input, int currentHp, int percent)
        {
            if (input.Action == BattleAction.Heal)
                return ComputePower(ClampTotal(input.Total), input.HealPower + input.DiceBoost.Heal, percent);

            int bonus = input.Effect?.GetAttackBonus(input.Action, currentHp, input.MaxHp) ?? 0;
            if (input.Action == BattleAction.Attack) bonus += input.AttackBonus + input.DiceBoost.Attack;
            return ComputePower(ClampTotal(input.Total), input.Attack + bonus, percent);
        }

        public static RollOutcome Judge(int total, int target)
            => total > target ? RollOutcome.Burst : (total == target ? RollOutcome.Blackjack : RollOutcome.Under);

        /// <summary>UI 버튼 활성화/AI 행동 후보 필터에 쓰는 카운터 사용 가능 여부.</summary>
        public static bool CanChooseCounter(in SideInput self, RollOutcome selfOutcome, RollOutcome opponentOutcome)
            => selfOutcome != RollOutcome.Burst
               && opponentOutcome != RollOutcome.Burst   // 상대 버스트 시 카운터 비활성화
               && !self.CounterBanned
               && self.CounterLeft > 0;

        public static TurnResult Resolve(in TurnInput input, in BattleRuleSet rules)
        {
            int target = input.TargetNumber;
            int pTotal = ClampTotal(input.Player.Total);
            int eTotal = ClampTotal(input.Enemy.Total);
            RollOutcome pOutcome = Judge(pTotal, target);
            RollOutcome eOutcome = Judge(eTotal, target);

            // 추가: 기존 판정 이후 강제 버스트만 반영한다.
            if (input.Player.ForceBurst)
                pOutcome = RollOutcome.Burst;

            // 콤보: 블랙잭이면 +1, 아니면(미만/버스트) 초기화
            int comboAfter = pOutcome == RollOutcome.Blackjack ? input.PlayerComboCount + 1 : 0;
            int pPercent = pOutcome == RollOutcome.Blackjack ? rules.PlayerBlackjackPercent(comboAfter) : 100;
            int ePercent = eOutcome == RollOutcome.Blackjack ? rules.EnemyBlackjackPercent : 100;

            SideResult p = Prepare(in input.Player, pTotal, pOutcome, eOutcome, pPercent);
            SideResult e = Prepare(in input.Enemy, eTotal, eOutcome, pOutcome, ePercent);

            // 총합이 낮은 쪽 선공, 동점이면 플레이어
            bool playerFirst = pTotal <= eTotal;
            if (playerFirst)
            {
                Execute(ref p, ref e, in input.Player, in input.Enemy, true, rules.EnemyTrait);
                if (p.HpAfter > 0 && e.HpAfter > 0) Execute(ref e, ref p, in input.Enemy, in input.Player, false, rules.EnemyTrait);
            }
            else
            {
                Execute(ref e, ref p, in input.Enemy, in input.Player, false, rules.EnemyTrait);
                if (p.HpAfter > 0 && e.HpAfter > 0) Execute(ref p, ref e, in input.Player, in input.Enemy, true, rules.EnemyTrait);
            }

            ApplyTurnEffect(in input.Player, ref p, in e);
            ApplyTurnEffect(in input.Enemy, ref e, in p);

            return new TurnResult
            {
                Player = p,
                Enemy = e,
                PlayerActedFirst = playerFirst,
                ComboCountAfter = comboAfter,
                State = e.HpAfter <= 0 ? BattleState.PlayerWon
                      : p.HpAfter <= 0 ? BattleState.PlayerLost
                      : BattleState.Ongoing
            };
        }

        // 행동 유효성 보정과 수치 계산
        private static SideResult Prepare(in SideInput s, int total, RollOutcome self, RollOutcome opponent, int percent)
        {
            var r = new SideResult
            {
                Total = total,
                Outcome = self,
                MultiplierPercent = percent,
                MaxHp = s.MaxHp,
                HpAfter = s.Hp < 0 ? 0 : (s.Hp > s.MaxHp ? s.MaxHp : s.Hp),
                CounterLeftAfter = s.CounterLeft,
                EffectState = s.EffectState,
                Action = BattleAction.None
            };

            if (self == RollOutcome.Burst) return r;   // 버스트: 행동불능

            BattleAction action = s.Action;
            if (action == BattleAction.Counter && !CanChooseCounter(in s, self, opponent))
            {
                Utils.LogWarning("[Battle] 사용할 수 없는 카운터가 선택되어 공격으로 보정됨");
                action = BattleAction.Attack;
            }
            else if (action == BattleAction.None)
            {
                Utils.LogWarning("[Battle] 행동 미선택 상태라 공격으로 보정됨");
                action = BattleAction.Attack;
            }

            if (action == BattleAction.Counter) r.CounterLeftAfter--;

            r.Action = action;
            var effective = new SideInput(s.Total, s.Hp, s.MaxHp, s.Attack, s.CounterLeft, s.CounterBanned, action, s.ForceBurst, s.Effect, s.AttackBonus, s.EffectState, s.DiceBoost, s.HealPower);
            r.Power = ComputeActionPower(in effective, r.HpAfter, percent);
            return r;
        }

        // actor의 행동 1회 실행. 카운터는 수동형이라 "공격이 들어왔을 때" 공격자 쪽 실행에서 처리한다.
        // 적 특성은 "플레이어가 행동하고 적이 대상일 때"만 적용된다 (적 자신의 행동과 카운터 반사는 평소대로).
        private static void Execute(ref SideResult actor, ref SideResult target, in SideInput input, in SideInput targetInput, bool actorIsPlayer, EnemyTrait trait)
        {
            if (actor.Action == BattleAction.None) return;
            EnemyTrait t = actorIsPlayer ? trait : EnemyTrait.None;
            bool counterOnly = (t & EnemyTrait.CounterWeakness) != 0;
            bool inverted = (t & EnemyTrait.InvertHealAttack) != 0;
            var effective = new SideInput(input.Total, input.Hp, input.MaxHp, input.Attack, input.CounterLeft, input.CounterBanned, actor.Action, input.ForceBurst, input.Effect, input.AttackBonus, input.EffectState, input.DiceBoost, input.HealPower);
            actor.Power = ComputeActionPower(in effective, actor.HpAfter, actor.MultiplierPercent);
            if (input.Effect != null)
                input.Effect.OnBeforeAction(in input, in targetInput, ref actor, in target);
            switch (actor.Action)
            {
                case BattleAction.Attack:
                    actor.Acted = true;
                    if (target.Action == BattleAction.Counter)
                    {
                        actor.WasBlocked = true;
                        target.CounterTriggered = true;
                        target.DamageDealt = ApplyDamage(ref actor, actor.Total + (actorIsPlayer ? 0 : targetInput.AttackBonus));   // 공격한 쪽 주사위 총합 + 플레이어 카운터 반사 보정(아이템)
                    }
                    else if (inverted)
                    {
                        // 공격이 오히려 적을 회복시킨다 (최대 체력까지)
                        target.HealedAmount += ApplyHeal(ref target, actor.Power);
                        actor.EffectReversed = true;
                    }
                    else if (counterOnly)
                    {
                        actor.EffectReduced = true;   // 카운터가 아닌 공격은 1만 들어간다
                        actor.DamageDealt = ApplyDamage(ref target, ChipDamage);
                    }
                    else
                    {
                        int damage = actor.Outcome == RollOutcome.Blackjack && input.DiceBoost.Tyrant
                            ? (int)System.Math.Min(int.MaxValue, (long)actor.Power * 2)
                            : actor.Power;
                        if (actorIsPlayer && targetInput.Effect != null)
                        {
                            int powerBeforeDefense = damage;
                            damage = targetInput.Effect.ModifyAttackDamage(damage, actor.Outcome, ref target);
                            if (damage < 0) damage = 0;
                            if (damage < powerBeforeDefense) target.DamagePrevented += powerBeforeDefense - damage;
                        }
                        actor.DamageDealt = ApplyDamage(ref target, damage);
                    }
                    break;

                case BattleAction.Heal:
                    actor.Acted = true;
                    actor.HealedAmount = ApplyHeal(ref actor, actor.Power);   // 내 회복은 평소대로 적용
                    if (inverted)
                    {
                        // 회복이 상대에게 피해로 돌아간다 (카운터와 무관하게 들어간다)
                        actor.EffectReversed = true;
                        if (counterOnly) actor.EffectReduced = true;
                        actor.DamageDealt = ApplyDamage(ref target, counterOnly ? ChipDamage : actor.Power);
                    }
                    break;

                case BattleAction.Counter:
                    actor.Acted = true;
                    break;
            }
            if (input.Effect != null)
                input.Effect.OnActionResolved(in input, in targetInput, ref actor, ref target);
        }

        private static void ApplyTurnEffect(in SideInput input, ref SideResult self, in SideResult opponent)
        {
            if (input.Effect != null)
                input.Effect.OnTurnResolved(in input, ref self, in opponent);
        }

        private static int ApplyHeal(ref SideResult side, int amount)
        {
            int room = side.MaxHp - side.HpAfter;
            int healed = amount < room ? amount : room;
            if (healed < 0) healed = 0;
            side.HpAfter += healed;
            return healed;
        }

        private static int ApplyDamage(ref SideResult victim, int amount)
        {
            int actual = amount < victim.HpAfter ? amount : victim.HpAfter;
            victim.HpAfter -= actual;
            return actual;
        }

        // 정수 퍼센트 곱 + 사사오입 (예: 27 * 200% = 54, 10 * 225% = 22.5 → 23)
        private static int Scale(int value, int percent) => (int)(((long)value * percent + 50) / 100);
    }
}
