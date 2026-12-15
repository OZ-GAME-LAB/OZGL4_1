using System;
using System.Collections.Generic;
using Core;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Run;
using UnityEngine;

namespace Data
{
    /// <summary>
    /// 노드 정보(NodeEncounter) → 전투 1회 설정(BattleSetup). 시트 데이터로 적을 만들어 전투에 넘긴다.
    ///
    ///   var factory = new BattleSetupFactory(inventory);
    ///   battleFlow.Begin(factory.Create(encounter));   // 실패하면 null → Begin이 false
    ///
    /// 다른 파트가 만든 로직으로 갈아 끼우는 곳 (팩토리 코드는 고치지 않아도 된다):
    ///   factory.PickEnemyDice = enc => 적 주사위 ID 목록;   // 주사위 (기본: 노드에 저장된 목록, EnemyDiceGenerator)
    ///   factory.CreateBrain   = enc => new 실제AI();        // 적 AI (기본: 임시 TempEnemyBrain)
    /// </summary>
    public sealed class BattleSetupFactory
    {
        private readonly DiceInventory _inventory;
        private readonly DiceRng _seedRng;

        /// <summary>적이 들고 나올 주사위 ID 목록. 전투마다 한 번 호출한다.</summary>
        public Func<NodeEncounter, IReadOnlyList<string>> PickEnemyDice { get; set; }

        /// <summary>적 AI. 전투마다 한 번 호출한다.</summary>
        public Func<NodeEncounter, IEnemyBrain> CreateBrain { get; set; } = _ => new TempEnemyBrain();

        /// <param name="seed">굴리기 난수 시드. 비우면 현재 시각 (테스트에서만 고정값 사용).</param>
        public BattleSetupFactory(DiceInventory inventory, ulong? seed = null)
        {
            _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
            _seedRng = new DiceRng(seed ?? (ulong)DateTime.Now.Ticks);
            PickEnemyDice = DefaultPickEnemyDice;
        }

        /// <summary>전투 설정 생성. 상점 노드이거나 몬스터·주사위 데이터가 잘못됐으면 오류를 남기고 null.</summary>
        public BattleSetup Create(NodeEncounter enc)
        {
            if (!enc.IsBattle) return Fail("상점 노드에는 전투가 없습니다.");

            MonsterData monster = enc.Monster;
            if (monster == null) return Fail($"몬스터 '{enc.MonsterId}'가 Monster 탭에 없습니다.");

            DiceSlot[] slots = BuildSlots(PickEnemyDice(enc));
            if (slots == null) return Fail($"'{monster.id}'의 주사위가 비어 있거나 없는 ID입니다.");

            IEnemyBrain brain = CreateBrain(enc);
            if (brain == null) return Fail($"'{monster.id}'의 AI가 없습니다.");

            var setup = new BattleSetup
            {
                Player = _inventory.Run,
                Inventory = _inventory,
                PlayerRng = NextRng(),
                TargetNumber = enc.TargetNumber,
                Rules = BuildRules(GameData.Config),
                Enemy = new EnemyBattleData
                {
                    // EnemyId(int)는 쓰지 않는다. 몬스터 정보는 NodeEncounter.MonsterId로 찾을 것.
                    MaxHp = EnemyHp(monster, enc.LoopIndex, GameData.Config),
                    Attack = EnemyAtk(monster, enc.LoopIndex, GameData.Config),
                    Slots = slots,
                    SlotCount = slots.Length,
                    Rng = NextRng(),
                    Brain = brain,
                },
            };

            ApplyBossDebuff(setup, enc.BossDebuff);
            return setup;
        }

        // ───────────────────────── 내부 ─────────────────────────

        // 지금 런의 지금 노드면 노드에 저장된 목록 (RunFlow가 진입 때 정해 둠, 없으면 여기서 정해서 넣음).
        // 런 밖에서 만든 노드 정보(테스트 등)는 그 자리에서 뽑는다. 마이너스 보정은 둘 다 적용.
        private IReadOnlyList<string> DefaultPickEnemyDice(NodeEncounter enc)
        {
            RunState run = _inventory.Run;
            bool isCurrentNode = run != null && run.Loop == enc.LoopIndex && run.NodeIndex == enc.NodeIndex
                                 && run.CurrentNode != null && run.CurrentNode.monsterId == enc.MonsterId;
            return isCurrentNode ? EnemyDiceGenerator.GetOrCreate(run)
                                 : EnemyDiceGenerator.Generate(enc.Monster, enc.AfterMidBoss);
        }

        private static DiceSlot[] BuildSlots(IReadOnlyList<string> diceIds)
        {
            if (diceIds == null || diceIds.Count == 0) return null;

            var slots = new DiceSlot[diceIds.Count];
            for (int i = 0; i < slots.Length; i++)
            {
                DiceDefinition def = DiceDefinitions.Get(diceIds[i]);
                if (def == null) return null;
                slots[i] = new DiceSlot(def);
            }
            return slots;
        }

        // 루프별 적 강화 (Config 탭 LoopHpStep / LoopAtkStepNormal·MidBoss·Boss). 엔드리스도 같은 폭으로 계속 강해진다.
        // HP는 배율: 기본 × (1 + LoopHpStep × 지난 루프 수), 반올림
        private static int EnemyHp(MonsterData monster, int loop, GameConfig cfg)
        {
            double multiplier = 1.0 + (double)cfg.loopHpStep * PassedLoops(loop);
            return Math.Max(1, (int)Math.Round(monster.hp * multiplier, MidpointRounding.AwayFromZero));
        }

        // 공격력은 더하기: 기본값이 0~2로 작아서 배율로는 거의 오르지 않는다
        private static int EnemyAtk(MonsterData monster, int loop, GameConfig cfg)
            => Math.Max(0, monster.atk + cfg.GetLoopAtkStep(monster.tier) * PassedLoops(loop));

        private static int PassedLoops(int loop) => Math.Max(0, loop - 1);

        // Config 탭의 콤보 배율 (2 / 0.25 / 3) → 정수 퍼센트. 적은 콤보 없이 기본 배율 고정 (기획서 8장).
        private static BattleRuleSet BuildRules(GameConfig cfg)
        {
            int basePercent = Mathf.RoundToInt(cfg.comboBase * 100f);
            return new BattleRuleSet(basePercent, Mathf.RoundToInt(cfg.comboStep * 100f),
                                     Mathf.RoundToInt(cfg.comboMax * 100f), basePercent);
        }

        // BattleSetup에 자리가 있는 디버프만 연결. 나머지(강제 버스트, 봉인, 눈 숨김, 강제 굴림)는 디버프 담당이 구현.
        private static void ApplyBossDebuff(BattleSetup setup, BossDebuffData debuff)
        {
            if (debuff == null) return;
            switch (debuff.debuffType)
            {
                case DebuffType.AtkDown:
                    setup.PlayerAttackPenalty = Mathf.RoundToInt(debuff.param);
                    break;
                case DebuffType.BanCounter:
                    setup.PlayerCounterBanned = true;
                    break;
                default:
                    Utils.LogWarning($"[BattleSetupFactory] 디버프 {debuff.debuffType}는 아직 전투에 연결되지 않았습니다.");
                    break;
            }
        }

        private DiceRng NextRng() => new DiceRng(((ulong)_seedRng.NextUInt() << 32) | _seedRng.NextUInt());

        private static BattleSetup Fail(string reason)
        {
            Utils.LogError($"[BattleSetupFactory] {reason}");
            return null;
        }
    }
}
