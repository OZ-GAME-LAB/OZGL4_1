using System;
using System.Collections.Generic;
using System.Linq;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Inventory;
using DiceHero.GameSystem.Run;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Data.EditorTools
{
    public enum PlayerSkill
    {
        Simple,    // 단순: 적의 카운터나 회복을 신경 쓰지 않는다
        Skilled,   // 능숙: 적 카운터를 피하고, 맞지 않는 턴에 회복한다
    }

    /// <summary>시뮬레이션에서만 쓰는 몬스터 수치.</summary>
    public sealed class MonsterStat
    {
        public string Id, Name;
        public int Hp, Atk;
    }

    /// <summary>시뮬레이션 조건. 수치를 바꿔도 시트와 에셋은 그대로다 (데이터 사본에만 적용).</summary>
    public sealed class BalanceSettings
    {
        public int Runs = 1000;        // 처음부터 다시 시작하는 판 수
        public int MaxLoop = 3;
        public int Seed = 1;           // 같으면 같은 결과 → 수치를 바꾸기 전과 후를 공평하게 비교
        public PlayerSkill Skill = PlayerSkill.Skilled;
        public bool CarryHp = true;    // false: 매 전투 HP 가득, 져도 계속 진행 (전투 하나씩의 난이도를 볼 때)
        public float LoopHpStep;
        public int LoopAtkStepNormal, LoopAtkStepMidBoss, LoopAtkStepBoss;
        public List<MonsterStat> Monsters = new List<MonsterStat>();
    }

    /// <summary>전투 종류 한 줄. 시작 HP·공격력 등은 그 전투에 들어갈 때의 평균이고 비율은 0~1.</summary>
    public sealed class BalanceRow
    {
        public string Key;             // 직전 결과와 짝을 맞추는 용도
        public int Loop, Order;
        public string Stage, Monster;
        public int EnemyHp, EnemyAtk, Target;
        public int Count, Wins, Deaths, Timeouts;   // Timeouts: 턴 제한을 넘긴 전투 (패배로 셈)
        public bool DebuffIgnored;     // 아직 전투에 연결되지 않은 보스 디버프
        public float StartHp, MaxHp, Atk, Dice, Turns, HpLost, Blackjack, Burst;
        public float WinRate => Count > 0 ? Wins / (float)Count : 0f;
    }

    /// <summary>루프 한 줄. 성장 수치는 그 루프를 깬 판의 평균 (최종 보스 보상까지 받은 뒤).</summary>
    public sealed class LoopSummary
    {
        public int Loop, Reached, Cleared;
        public float MaxHp, Atk, Dice, Slots, Counter;
    }

    public sealed class BalanceResult
    {
        public int Runs;
        public float Score;            // 평균 클리어 노드 수 (상점 포함, 게임의 점수와 같음)
        public List<LoopSummary> Loops = new List<LoopSummary>();
        public List<BalanceRow> Rows = new List<BalanceRow>();
    }

    /// <summary>
    /// 게임 한 판(맵 → 전투 → 보상 → 상점 → 다음 루프)을 자동으로 반복해 난이도를 잰다. 창은 BalanceSimulatorWindow.
    /// 맵·전투·보상·상점은 게임과 같은 코드(RunMapGenerator, BattleSetupFactory, BattleFlow, RewardRoller, ShopGenerator)를 쓰고,
    /// 플레이어의 선택만 아래 규칙으로 대신한다.
    /// HP는 전투 사이에 이어지고, 최종 보스를 잡아 루프가 끝나면 가득 회복한다.
    /// - 보상: 빈칸이 있으면 주사위, HP가 낮으면 회복, 그 외에는 등급이 높은 것. 상점도 같은 기준으로 살 수 있는 만큼 산다.
    /// - 굴리기: 주사위 하나를 더 굴렸을 때 기대 수치가 지금보다 크면 굴린다.
    /// - 행동: PlayerSkill 참고.
    /// RunFlow는 실제 저장 파일을 지우고 쓰므로 여기서 쓰지 않는다.
    /// 사람이 아니므로 확률은 절대값보다 수정 전후를 비교하는 용도로 볼 것.
    /// </summary>
    public static class BalanceSimulator
    {
        private const int MaxTurns = 100;
        private const float HighTotalRatio = 0.8f;   // 적 임시 AI가 카운터를 쓰는 기준 (TempEnemyBrain)

        private static TotalsRevealedEvent _revealed;
        private static int _turns, _blackjacks, _bursts;

        /// <param name="progress">(진행률) → 취소하려면 true.</param>
        /// <returns>취소하면 null.</returns>
        public static BalanceResult Run(GameDatabase db, BalanceSettings settings, Func<float, bool> progress = null)
        {
            GameDatabase copy = Object.Instantiate(db);
            copy.config = Object.Instantiate(db.config);
            copy.monsters = Object.Instantiate(db.monsters);
            copy.config.loopHpStep = settings.LoopHpStep;
            copy.config.loopAtkStepNormal = settings.LoopAtkStepNormal;
            copy.config.loopAtkStepMidBoss = settings.LoopAtkStepMidBoss;
            copy.config.loopAtkStepBoss = settings.LoopAtkStepBoss;
            foreach (MonsterStat stat in settings.Monsters)
            {
                MonsterData monster = copy.monsters.Get(stat.Id);
                if (monster == null) continue;
                monster.hp = stat.Hp;
                monster.atk = stat.Atk;
            }

            var randomState = UnityEngine.Random.state;
            var logFilter = Debug.unityLogger.filterLogType;

            GameData.Init(copy);
            Debug.unityLogger.filterLogType = LogType.Error;   // 같은 경고가 전투마다 반복되지 않게
            SystemEventBus.Subscribe<TotalsRevealedEvent>(OnRevealed);
            try
            {
                return RunAll(settings, progress);
            }
            finally
            {
                SystemEventBus.Unsubscribe<TotalsRevealedEvent>(OnRevealed);
                Debug.unityLogger.filterLogType = logFilter;
                UnityEngine.Random.state = randomState;
                GameData.Init(db);
                Object.DestroyImmediate(copy.monsters);
                Object.DestroyImmediate(copy.config);
                Object.DestroyImmediate(copy);
            }
        }

        // ───────────────────────── 한 판 ─────────────────────────

        private static BalanceResult RunAll(BalanceSettings settings, Func<float, bool> progress)
        {
            var result = new BalanceResult { Runs = settings.Runs };
            for (int loop = 1; loop <= settings.MaxLoop; loop++) result.Loops.Add(new LoopSummary { Loop = loop });

            var rows = new Dictionary<string, BalanceRow>();
            RunConfig map = RunConfig.FromGameData();

            for (int i = 0; i < settings.Runs; i++)
            {
                if (progress != null && i % 10 == 0 && progress((float)i / settings.Runs)) return null;
                PlayRun(settings, i, map, result, rows);
            }

            result.Score /= settings.Runs;
            foreach (LoopSummary loop in result.Loops.Where(l => l.Cleared > 0))
            {
                float n = loop.Cleared;
                loop.MaxHp /= n; loop.Atk /= n; loop.Dice /= n; loop.Slots /= n; loop.Counter /= n;
            }
            foreach (BalanceRow row in rows.Values)
            {
                float n = row.Count, turns = Mathf.Max(1f, row.Turns);
                row.Blackjack /= turns; row.Burst /= turns;
                row.StartHp /= n; row.MaxHp /= n; row.Atk /= n; row.Dice /= n; row.Turns /= n; row.HpLost /= n;
            }
            result.Rows = rows.Values.OrderBy(r => r.Loop).ThenBy(r => r.Order).ThenBy(r => r.Monster).ToList();
            return result;
        }

        private static void PlayRun(BalanceSettings settings, int index, RunConfig map, BalanceResult result, Dictionary<string, BalanceRow> rows)
        {
            int seed = unchecked(settings.Seed * 100003 + index);
            UnityEngine.Random.InitState(seed);
            var mapRng = new DiceRng((ulong)(uint)seed);

            RunState run = RunState.CreateNew();
            var inventory = new DiceInventory(run);
            var factory = new BattleSetupFactory(inventory, (ulong)(uint)seed + 1);
            try
            {
                foreach (LoopSummary loop in result.Loops)
                {
                    if (loop.Loop > 1) run.NextLoop();
                    run.SetNodes(RunMapGenerator.Generate(map, mapRng, loop.Loop).Select(type => new NodeData(type)));
                    loop.Reached++;

                    while (!run.IsLoopFinished)
                    {
                        NodeType node = run.CurrentNode.type;
                        if (node == NodeType.Shop) VisitShop(run);
                        else
                        {
                            if (!PlayBattle(settings, run, inventory, factory, node, rows)) return;
                            if (node == NodeType.Boss) run.SetHpFromBattle(run.MaxHp);   // 루프가 끝나면 회복. 회복 보상을 고르지 않게 보상보다 먼저
                            TakeReward(run, node);
                            if (!settings.CarryHp) run.SetHpFromBattle(run.MaxHp);
                        }
                        run.ClearNode();
                    }

                    loop.Cleared++;
                    loop.MaxHp += run.MaxHp; loop.Atk += run.Atk; loop.Dice += run.DiceCount;
                    loop.Slots += run.SlotCount; loop.Counter += run.CounterCount;
                }
            }
            finally
            {
                result.Score += run.Score;
                inventory.Dispose();
            }
        }

        // 판이 이어지면 true
        private static bool PlayBattle(BalanceSettings settings, RunState run, DiceInventory inventory, BattleSetupFactory factory,
                                       NodeType node, Dictionary<string, BalanceRow> rows)
        {
            MonsterData monster = PickMonster(run, node);
            run.SetNodeMonster(run.NodeIndex, monster.id);   // 실제 게임처럼 노드에 몬스터를 넣어야 적 주사위도 노드에 저장된다
            EnemyDiceGenerator.GetOrCreate(run);
            var encounter = new NodeEncounter(node, run.Loop, run.NodeIndex, run.TargetNumber, 0, run.IsAfterMidBoss,
                                              monster.id, node.ToDropSource());
            BattleSetup setup = factory.Create(encounter);
            if (setup == null) throw new InvalidOperationException($"{monster.name}의 전투 설정을 만들지 못했습니다. Console을 확인하세요.");

            BalanceRow row = GetRow(rows, encounter, monster, setup);
            int hpBefore = run.Hp;
            row.Count++;
            row.StartHp += run.Hp; row.MaxHp += run.MaxHp; row.Atk += run.Atk; row.Dice += run.DiceCount;

            _turns = _blackjacks = _bursts = 0;
            bool finished = Fight(setup, settings.Skill);
            bool won = finished && !run.IsDead;

            row.Turns += _turns; row.Blackjack += _blackjacks; row.Burst += _bursts;
            row.HpLost += (hpBefore - run.Hp) / (float)run.MaxHp;
            if (won) row.Wins++;
            else row.Deaths++;
            if (!finished) row.Timeouts++;
            return won || !settings.CarryHp;
        }

        private static BalanceRow GetRow(Dictionary<string, BalanceRow> rows, in NodeEncounter enc, MonsterData monster, BattleSetup setup)
        {
            // 1루프만 중간 보스 이후 목표 숫자와 적 주사위 수가 바뀌므로 일반 전투를 둘로 나눈다
            bool late = enc.LoopIndex == 1 && enc.AfterMidBoss;
            var (stage, order) = enc.Type switch
            {
                NodeType.MidBoss => ("중간 보스", 1),
                NodeType.Boss => ("최종 보스", 3),
                _ => enc.LoopIndex > 1 ? ("일반", 0) : late ? ("일반 (후반)", 2) : ("일반 (초반)", 0),
            };

            string key = $"{enc.LoopIndex}/{stage}/{monster.id}";
            if (!rows.TryGetValue(key, out BalanceRow row))
            {
                BossDebuffData debuff = enc.BossDebuff;
                rows[key] = row = new BalanceRow
                {
                    Key = key, Loop = enc.LoopIndex, Order = order, Stage = stage, Monster = monster.name,
                    EnemyHp = setup.Enemy.MaxHp, EnemyAtk = setup.Enemy.Attack, Target = enc.TargetNumber,
                    // BattleSetupFactory.ApplyBossDebuff가 연결하는 2종 외에는 전투에 영향이 없다
                    DebuffIgnored = debuff != null && debuff.debuffType != DebuffType.AtkDown && debuff.debuffType != DebuffType.BanCounter,
                };
            }
            return row;
        }

        // RunFlow와 같은 기준: 보스는 등장 조건을 만족하고 아직 안 만난 보스 우선
        private static MonsterData PickMonster(RunState run, NodeType node)
        {
            List<MonsterData> pool = GameData.GetMonsters(node.ToMonsterTier());
            if (pool.Count == 0) throw new InvalidOperationException($"사용 중인 {node.ToMonsterTier()} 몬스터가 없습니다 (Monster 탭 확인).");
            if (node != NodeType.Boss) return pool[UnityEngine.Random.Range(0, pool.Count)];

            List<MonsterData> allowed = pool.FindAll(b => CanAppear(b, run));
            if (allowed.Count == 0) allowed = pool;
            List<MonsterData> unused = allowed.FindAll(b => !run.IsBossUsed(b.id));
            if (unused.Count == 0) { run.ClearUsedBosses(); unused = allowed; }

            MonsterData boss = unused[UnityEngine.Random.Range(0, unused.Count)];
            run.MarkBossUsed(boss.id);
            return boss;
        }

        private static bool CanAppear(MonsterData boss, RunState run)
        {
            BossDebuffData debuff = GameData.GetBossDebuff(boss.id);
            if (debuff == null) return true;
            return debuff.conditionType switch
            {
                SpawnConditionType.MinDiceCount => run.DiceCount >= debuff.conditionValue,
                SpawnConditionType.MinLoop => run.Loop >= debuff.conditionValue,
                _ => true,
            };
        }

        // ───────────────────────── 플레이어 성장 ─────────────────────────

        private static void TakeReward(RunState run, NodeType node)
        {
            RewardOffer best = null;
            float bestValue = float.MinValue;
            foreach (RewardOffer offer in RewardRoller.Roll(node, run))
            {
                float value = Value(offer, run);
                if (value > bestValue) { bestValue = value; best = offer; }
            }
            if (best != null) PlaceDice(run, RewardRoller.Apply(best, run));
        }

        private static void VisitShop(RunState run)
        {
            IReadOnlyList<ShopItem> items = ShopGenerator.GetOrCreate(run);
            while (true)
            {
                int best = -1;
                float bestValue = 0f;   // 쓸모없는 품목(0 이하)은 사지 않는다
                for (int i = 0; i < items.Count; i++)
                {
                    if (ShopGenerator.CanBuy(run, i) != BuyResult.Ok) continue;
                    float value = Value(items[i].Offer, run);
                    if (value > bestValue) { bestValue = value; best = i; }
                }
                if (best < 0 || ShopGenerator.TryBuy(run, best, out string diceId) != BuyResult.Ok) return;
                PlaceDice(run, diceId);
            }
        }

        // 클수록 먼저 고른다. 등급 한 단계 = 10점
        private static float Value(RewardOffer offer, RunState run)
        {
            float value = 1f + offer.Reward.grade.Rank() * 10f;
            switch (offer.Reward.type)
            {
                case RewardType.Dice:
                    if (!WantsDice(run, offer.diceId, out _)) return -1f;
                    return run.IsInventoryFull ? value : value + 15f;
                case RewardType.Heal:
                    float ratio = run.Hp / (float)run.MaxHp;
                    return ratio < 0.5f ? value + 25f : ratio < 0.8f ? value + 5f : value - 5f;
                case RewardType.Gold:
                    return value - 8f;
                default:
                    return value;
            }
        }

        // 빈칸이 있으면 slot = -1. 꽉 찼으면 평균 눈이 가장 낮은 주사위와 비교해 더 좋을 때만
        private static bool WantsDice(RunState run, string diceId, out int slot)
        {
            slot = -1;
            float average = Average(DiceDefinitions.Get(diceId));
            if (!run.IsInventoryFull) return average > 0f;   // 마이너스 주사위는 받지 않는다

            for (int i = 0; i < run.SlotCount; i++)
            {
                float owned = Average(DiceDefinitions.Get(run.GetDiceId(i)));
                if (owned < average) { average = owned; slot = i; }
            }
            return slot >= 0;
        }

        private static void PlaceDice(RunState run, string diceId)
        {
            if (diceId == null || !WantsDice(run, diceId, out int slot)) return;
            if (slot < 0) run.TryAddDice(diceId);
            else run.TryReplaceDice(slot, diceId);
        }

        private static float Average(DiceDefinition def)
        {
            float sum = 0f;
            for (int i = 0; i < def.FaceCount; i++) sum += def.GetFace(i);
            return sum / def.FaceCount;
        }

        // ───────────────────────── 전투 ─────────────────────────

        private static void OnRevealed(in TotalsRevealedEvent e)
        {
            _revealed = e;
            _turns++;
            if (e.PlayerOutcome == RollOutcome.Blackjack) _blackjacks++;
            else if (e.PlayerOutcome == RollOutcome.Burst) _bursts++;
        }

        // 끝까지 진행했으면 true, MaxTurns를 넘기면 false
        private static bool Fight(BattleSetup setup, PlayerSkill skill)
        {
            var battle = new BattleFlow { AutoAdvancePresentation = true };
            if (!battle.Begin(setup)) throw new InvalidOperationException("전투를 시작하지 못했습니다. Console을 확인하세요.");

            while (battle.IsActive)
            {
                if (battle.TurnIndex > MaxTurns) { battle.Abort(); return false; }

                if (battle.Phase == BattlePhase.Rolling) RollTurn(battle, setup);
                if (battle.Phase == BattlePhase.ChoosingAction)
                    battle.TryChooseAction(skill == PlayerSkill.Simple ? SimpleAction(battle, setup) : SkilledAction(battle, setup), out _);
            }
            return true;
        }

        private static void RollTurn(BattleFlow battle, BattleSetup setup)
        {
            int turn = battle.TurnIndex;
            uint rolled = 0;
            bool first = true;

            // 버스트하면 굴리는 도중에 다음 턴으로 넘어갈 수 있다
            while (battle.Phase == BattlePhase.Rolling && battle.TurnIndex == turn)
            {
                if (!PickDice(battle, setup, rolled, first, out int slot, out int chosen)
                    || !battle.TryPlayerRoll(slot, chosen, out _))
                {
                    if (!battle.TryPlayerStop(out BattleFlowError error))
                        throw new InvalidOperationException($"플레이어가 턴을 끝내지 못했습니다: {error}");
                    return;
                }
                rolled |= 1u << slot;
                first = false;
            }
        }

        // 하나 더 굴렸을 때의 기대 수치가 멈췄을 때보다 큰 주사위 중 가장 좋은 것. 첫 굴림은 반드시 고른다.
        private static bool PickDice(BattleFlow battle, BattleSetup setup, uint rolled, bool first, out int slot, out int chosen)
        {
            slot = -1;
            chosen = 0;
            double best = first ? double.MinValue : Power(setup, battle.PlayerRunningTotal);

            DiceInventory inventory = setup.Inventory;
            for (int i = 0; i < inventory.Capacity; i++)
            {
                DiceSlot dice = inventory.GetSlot(i);
                if (dice == null || dice.Sealed || dice.UsageLimitReached || (rolled & (1u << i)) != 0) continue;

                DiceDefinition def = dice.Definition;
                double sum = 0;
                for (int f = 0; f < def.FaceCount; f++)
                {
                    double value = Power(setup, battle.PlayerRunningTotal + def.GetFace(f));
                    sum += value;
                    if (def.Mode == DiceRollMode.Choose && value > best) { best = value; slot = i; chosen = def.GetFace(f); }
                }

                double expected = sum / def.FaceCount;
                if (def.Mode != DiceRollMode.Choose && expected > best) { best = expected; slot = i; chosen = 0; }
            }
            return slot >= 0;
        }

        private static double Power(BattleSetup setup, int total)
        {
            total = BattleResolver.ClampTotal(total);
            RollOutcome outcome = BattleResolver.Judge(total, setup.TargetNumber);
            if (outcome == RollOutcome.Burst) return 0;

            int percent = outcome == RollOutcome.Blackjack ? setup.Rules.PlayerBlackjackPercent(setup.Player.Combo + 1) : 100;
            return BattleResolver.ComputePower(total, setup.Player.Atk - setup.PlayerAttackPenalty, percent);
        }

        private static int EnemyHp(BattleFlow battle, BattleSetup setup)
            => battle.TurnIndex > 1 ? battle.LastResult.Enemy.HpAfter : setup.Enemy.MaxHp;

        // 이길 수 있으면 공격 → HP 30% 이하면 힐 → 적 총합이 높으면 카운터 → 공격
        private static BattleAction SimpleAction(BattleFlow battle, BattleSetup setup)
        {
            if (Power(setup, _revealed.PlayerTotal) >= EnemyHp(battle, setup)) return BattleAction.Attack;
            if (setup.Player.Hp <= setup.Player.MaxHp * 0.3f) return BattleAction.Heal;
            if (_revealed.PlayerCanCounter && _revealed.EnemyTotal >= setup.TargetNumber * HighTotalRatio) return BattleAction.Counter;
            return BattleAction.Attack;
        }

        // 적 AI의 습관(HP가 낮으면 힐, 내 총합이 높으면 카운터)을 아는 플레이어
        private static BattleAction SkilledAction(BattleFlow battle, BattleSetup setup)
        {
            int enemyHp = EnemyHp(battle, setup);
            int enemyCounter = battle.TurnIndex > 1 ? battle.LastResult.Enemy.CounterLeftAfter : setup.Enemy.CounterCapacity;
            float hpRatio = setup.Player.Hp / (float)setup.Player.MaxHp;

            bool enemyActs = _revealed.EnemyOutcome != RollOutcome.Burst;
            bool enemyHeals = enemyActs && enemyHp <= setup.Enemy.MaxHp * GameData.Config.enemyHealHpRatio;
            bool enemyCounters = enemyActs && !enemyHeals && enemyCounter > 0
                                 && _revealed.PlayerTotal >= setup.TargetNumber * HighTotalRatio;
            bool enemyAttacks = enemyActs && !enemyHeals && !enemyCounters;

            if (enemyCounters) return BattleAction.Heal;   // 공격하면 반사당한다
            if (!enemyAttacks && hpRatio < 0.6f) return BattleAction.Heal;   // 맞지 않는 턴: 이길 수 있어도 HP부터 채운다
            if (Power(setup, _revealed.PlayerTotal) >= enemyHp) return BattleAction.Attack;
            if (!enemyAttacks) return BattleAction.Attack;
            if (_revealed.PlayerCanCounter && _revealed.EnemyTotal >= setup.TargetNumber * 0.6f) return BattleAction.Counter;
            return hpRatio < 0.4f ? BattleAction.Heal : BattleAction.Attack;
        }
    }
}
