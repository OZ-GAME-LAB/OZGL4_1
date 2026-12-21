using System;
using DiceHero.GameSystem.Battle;

namespace AI.BossDebuff
{
    /// <summary>
    /// 적 전투 특성을 켜는 디버프. BattleSetup.Rules에 특성 플래그를 얹고, 끝나면 이 디버프가 켠 것만 되돌린다.
    /// 규칙 묶음(BattleRuleSet)에 실리므로 BattleResolver와 적 AI의 가상 계산이 같은 규칙을 쓴다.
    /// </summary>
    public sealed class EnemyTraitDebuff : IBossDebuff
    {
        private readonly EnemyTrait _trait;

        private BattleSetup _setup;
        private EnemyTrait _added;

        public EnemyTraitDebuff(EnemyTrait trait)
        {
            if (trait == EnemyTrait.None)
                throw new ArgumentOutOfRangeException(nameof(trait));

            _trait = trait;
        }

        public void Begin(BattleSetup setup)
        {
            if (setup == null)
                throw new ArgumentNullException(nameof(setup));

            End();

            _setup = setup;
            _added = _trait & ~setup.Rules.EnemyTrait;   // 이미 켜져 있던 것은 건드리지 않는다
            setup.Rules = setup.Rules.WithEnemyTrait(setup.Rules.EnemyTrait | _trait);
        }

        public void End()
        {
            if (_setup == null)
                return;

            _setup.Rules = _setup.Rules.WithEnemyTrait(_setup.Rules.EnemyTrait & ~_added);
            _setup = null;
            _added = EnemyTrait.None;
        }
    }
}
