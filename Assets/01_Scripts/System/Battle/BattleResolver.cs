using Core;

namespace DiceHero.GameSystem.Battle
{
    /// <summary>
    /// 전투 1턴 판정 로직. 순수 C#(상태 없음, 할당 없음, MonoBehaviour 비의존)이라 EditMode 테스트가 쉽다.
    /// 흐름: 총합 보정 → 블랙잭/버스트 판정 → 콤보·배율 → 행동 유효성 보정 → 선공 순으로 실행(선공이 죽이면 후공 취소).
    /// </summary>
    public static class BattleResolver
    {
        public static int ClampTotal(int total) => total < 0 ? 0 : total;

        /// <summary>(총합 + 공격력) x 배율. 판정과 AI 미리보기가 같은 식을 쓰도록 공개. total은 0 보정된 값.</summary>
        public static int ComputePower(int total, int attack, int percent)
            => Scale(total + (attack > 0 ? attack : 0), percent);

        /// <summary>행동 시점의 체력으로 고유 효과를 계산한다. 원본 공격력은 변경하지 않는다.</summary>
        public static int ComputeActionPower(in SideInput input, int currentHp, int percent)
        {
            int bonus = input.AttackModifier?.GetAttackBonus(input.Action, currentHp, input.MaxHp) ?? 0;
            if (input.Action == BattleAction.Attack) bonus += input.AttackBonus;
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
                Execute(ref p, ref e, in input.Player);
                if (p.HpAfter > 0 && e.HpAfter > 0) Execute(ref e, ref p, in input.Enemy);
            }
            else
            {
                Execute(ref e, ref p, in input.Enemy);
                if (p.HpAfter > 0 && e.HpAfter > 0) Execute(ref p, ref e, in input.Player);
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
            var effective = new SideInput(s.Total, s.Hp, s.MaxHp, s.Attack, s.CounterLeft, s.CounterBanned, action, s.ForceBurst, s.AttackModifier, s.AttackBonus);
            r.Power = ComputeActionPower(in effective, r.HpAfter, percent);
            return r;
        }

        // actor의 행동 1회 실행. 카운터는 수동형이라 "공격이 들어왔을 때" 공격자 쪽 실행에서 처리한다.
        private static void Execute(ref SideResult actor, ref SideResult target, in SideInput input)
        {
            if (actor.Action == BattleAction.None) return;
            var effective = new SideInput(input.Total, input.Hp, input.MaxHp, input.Attack, input.CounterLeft, input.CounterBanned, actor.Action, input.ForceBurst, input.AttackModifier, input.AttackBonus);
            actor.Power = ComputeActionPower(in effective, actor.HpAfter, actor.MultiplierPercent);
            switch (actor.Action)
            {
                case BattleAction.Attack:
                    actor.Acted = true;
                    if (target.Action == BattleAction.Counter)
                    {
                        actor.WasBlocked = true;
                        target.CounterTriggered = true;
                        target.DamageDealt = ApplyDamage(ref actor, target.Power);   // 카운터 쪽 수치만큼 반사
                    }
                    else
                    {
                        actor.DamageDealt = ApplyDamage(ref target, actor.Power);
                    }
                    break;

                case BattleAction.Heal:
                    actor.Acted = true;
                    int room = actor.MaxHp - actor.HpAfter;
                    int healed = actor.Power < room ? actor.Power : room;
                    actor.HpAfter += healed;
                    actor.HealedAmount = healed;
                    break;

                case BattleAction.Counter:
                    actor.Acted = true;
                    break;
            }
        }

        private static void ApplyTurnEffect(in SideInput input, ref SideResult self, in SideResult opponent)
        {
            if (input.AttackModifier is AI.MidBoss.IMidBossTurnEffect effect)
                effect.OnTurnResolved(in input, ref self, in opponent);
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
