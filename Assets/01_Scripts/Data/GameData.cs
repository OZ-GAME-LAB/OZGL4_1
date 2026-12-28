using System;
using System.Collections.Generic;
using System.Linq;
using Core;
using UnityEngine;

namespace Data
{
    /// <summary>
    /// 게임 데이터 조회 창구. 다른 파트는 이 클래스로만 데이터를 읽는다.
    ///
    /// 시작: GameDataLoader 컴포넌트(또는 GameManager)가 GameData.Init(db)를 호출한다.
    ///       에디터에서는 Init 없이 실행해도 DT_GameDatabase를 자동으로 찾아 불러온다 (테스트 씬용).
    ///
    /// ⚠ 읽기 전용: 여기서 받은 데이터의 값을 바꾸지 말 것.
    ///   에디터에서 SO 값을 바꾸면 플레이를 멈춰도 에셋에 그대로 저장된다.
    ///   전투 중 바뀌는 값(현재 HP 등)은 따로 복사해서 쓴다.
    /// </summary>
    public static class GameData
    {
        private static GameDatabase _db;

        public static bool IsReady => _db != null;

        public static void Init(GameDatabase database)
        {
            _db = database != null ? database : throw new ArgumentNullException(nameof(database));
        }

        // Enter Play Mode 옵션으로 도메인 리로드를 꺼도 이전 플레이의 값이 남지 않게
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => _db = null;

        // ───────────────────────── 테이블 ─────────────────────────

        public static GameConfig Config => Require(Db.config, "Config");
        public static DiceTable Dice => Require(Db.dice, "Dice");
        public static MonsterTable Monsters => Require(Db.monsters, "Monster");
        public static BossDebuffTable BossDebuffs => Require(Db.bossDebuffs, "BossDebuff");
        public static RewardTable Rewards => Require(Db.rewards, "Reward");
        public static DropRateTable DropRates => Require(Db.dropRates, "DropRate");
        public static ShopTable Shop => Require(Db.shop, "Shop");
        public static TargetStageTable TargetStages => Require(Db.targetStages, "TargetStage");
        public static StoryTable Story => Require(Db.story, "Story");
        public static EnemyDiceRateTable EnemyDiceRates => Require(Db.enemyDiceRates, "EnemyDiceRate");

        // ───────────────────────── ID로 하나 찾기 ─────────────────────────
        // 없으면 null을 돌려주고 Console에 오류를 남긴다.

        public static DiceData GetDice(string id) => Find(Dice, id);
        public static MonsterData GetMonster(string id) => Find(Monsters, id);
        public static RewardData GetReward(string id) => Find(Rewards, id);
        public static StoryData GetStory(string id) => Find(Story, id);

        public static DropRateData GetDropRate(DropSource source) => Find(DropRates, source.ToString());
        public static ShopData GetShop(Grade grade) => Find(Shop, grade.ToString());
        public static EnemyDiceRateData GetEnemyDiceRate(MonsterTier tier, int loop = 1)
        {
            EnemyDiceRateData selected = null;
            int currentLoop = Math.Max(1, loop);
            foreach (var row in EnemyDiceRates.Rows)
            {
                if (row.tier != tier || Math.Max(1, row.minLoop) > currentLoop) continue;
                if (selected == null || row.minLoop > selected.minLoop) selected = row;
            }
            return selected;
        }

        /// <summary>보스 ID로 디버프 찾기. 디버프가 없거나 꺼져 있으면 null.</summary>
        public static BossDebuffData GetBossDebuff(string bossId)
        {
            return BossDebuffs.Rows.FirstOrDefault(d => d.enabled && d.bossId == bossId);
        }

        // ───────────────────────── 조건으로 여러 개 찾기 ─────────────────────────
        // 매번 새 리스트를 돌려주므로 받은 쪽에서 섞거나 지워도 된다.

        /// <summary>보상·상점에서 플레이어에게 줄 수 있는 주사위 (등급별).</summary>
        public static List<DiceData> GetRewardDicePool(Grade grade)
        {
            return Dice.Rows
                .Where(d => d.enabled && d.inRewardPool && d.grade == grade && d.usableBy != UsableBy.Enemy)
                .ToList();
        }

        /// <summary>적이 가질 수 있는 주사위 (등급별).</summary>
        public static List<DiceData> GetEnemyDicePool(Grade grade)
        {
            return Dice.Rows
                .Where(d => d.enabled && d.grade == grade && d.usableBy != UsableBy.Player)
                .ToList();
        }

        /// <summary>사용 중(Enabled)인 몬스터 (구분별).</summary>
        public static List<MonsterData> GetMonsters(MonsterTier tier)
        {
            return Monsters.Rows.Where(m => m.enabled && m.tier == tier).ToList();
        }

        /// <summary>사용 중인 보상 (등급별). shopOnly면 상점 판매 품목만.</summary>
        public static List<RewardData> GetRewards(Grade grade, bool shopOnly = false)
        {
            return Rewards.Rows
                .Where(r => r.enabled && r.grade == grade && (!shopOnly || r.inShop))
                .ToList();
        }

        /// <summary>종류별 스토리 문구, Order 순.</summary>
        public static List<StoryData> GetStories(StoryType type)
        {
            return Story.Rows.Where(s => s.type == type).OrderBy(s => s.order).ToList();
        }

        // ───────────────────────── 진행 관련 계산 ─────────────────────────

        /// <summary>
        /// 현재 진행도에 맞는 목표 숫자 (TargetStage 탭, 기획서 4-3).
        /// loop는 1부터 센다. phase는 이번 루프에서 지금까지 도달한 지점.
        /// 1루프: 시작 11 → 중간 보스 조우부터 16 → 최종 보스 조우부터 21.
        /// 2루프부터(엔드리스 포함)는 phase와 상관없이 마지막 단계(21) 고정.
        /// </summary>
        public static int GetTargetNumber(int loop, LoopPhase phase)
        {
            var stages = TargetStages.Rows.OrderBy(s => s.stage).ToList();
            if (stages.Count == 0)
            {
                Utils.LogError("[GameData] TargetStage 탭이 비어 있습니다.");
                return 21;
            }

            if (loop > 1) return stages[stages.Count - 1].target;

            int target = stages[0].target;
            foreach (var s in stages)
            {
                if (phase >= s.phase) target = s.target;
            }
            return target;
        }

        /// <summary>
        /// 이번 전투에서 적이 들고 나올 주사위 ID 목록 (기획서 8-4).
        /// Monster 탭의 DiceIds가 채워져 있으면 그 주사위를 그대로 쓰고(고정),
        /// 비어 있으면 EnemyDiceRate 탭의 확률로 뽑는다(배분).
        /// afterMidBoss: 이번 루프에서 중간 보스를 만난 뒤인지 (일반 몬스터 주사위 2개 → 3개).
        /// 전투 시작 때 한 번만 호출하고 결과를 들고 있을 것. 그중 뭘 굴릴지는 AI가 정한다.
        /// </summary>
        public static List<string> GetEnemyDice(MonsterData monster, bool afterMidBoss)
        {
            if (monster.diceIds != null && monster.diceIds.Length > 0)
                return new List<string>(monster.diceIds);

            return RollEnemyDice(monster.tier, afterMidBoss);
        }

        /// <summary>
        /// EnemyDiceRate 탭의 확률로 적 주사위를 뽑는다. 개수만큼 등급을 하나씩 뽑고,
        /// 그 등급에서 적이 쓸 수 있는 주사위 중 하나를 고른다 (중복 가능).
        /// </summary>
        public static List<string> RollEnemyDice(MonsterTier tier, bool afterMidBoss)
        {
            var result = new List<string>();
            var rate = GetEnemyDiceRate(tier);
            if (rate == null) return result;
            if (rate.hasGradeRanges) return EnemyDiceGenerator.Generate(new MonsterData { tier = tier }, afterMidBoss);

            int count = afterMidBoss ? rate.diceCountAfterMidBoss : rate.diceCount;
            for (int i = 0; i < count; i++)
            {
                Grade grade = RollGrade(rate.common, rate.rare, rate.legend);
                var pool = GetEnemyDicePool(grade);
                if (pool.Count == 0)
                {
                    Utils.LogWarning($"[GameData] 적이 쓸 수 있는 {grade} 등급 주사위가 없어 일반 등급에서 뽑습니다.");
                    pool = GetEnemyDicePool(Grade.Common);
                    if (pool.Count == 0) break;
                }
                result.Add(pool[UnityEngine.Random.Range(0, pool.Count)].id);
            }
            return result;
        }

        /// <summary>일반 / 희귀 / 전설 확률(%, 합 100)로 등급 하나를 뽑는다.</summary>
        public static Grade RollGrade(int common, int rare, int legend)
        {
            int total = common + rare + legend;
            if (total <= 0) return Grade.Common;

            int r = UnityEngine.Random.Range(0, total);
            if (r < common) return Grade.Common;
            if (r < common + rare) return Grade.Rare;
            return Grade.Legend;
        }

        /// <summary>
        /// 루프별 적 강화 배율 (LoopScaling 탭). 표보다 높은 루프는 마지막 행 값을 쓴다.
        /// 탭이 없으면(MVP) 1배.
        /// </summary>
        public static (float hpMul, float atkMul) GetLoopScaling(int loop)
        {
            var table = Db.loopScaling;
            if (table == null || table.Rows.Count == 0) return (1f, 1f);

            var row = table.Rows.Where(r => r.loop <= loop).OrderByDescending(r => r.loop).FirstOrDefault();
            return row != null ? (row.hpMul, row.atkMul) : (1f, 1f);
        }

        /// <summary>현재 루프 이하의 최신 행과 그 직전 행. 행 순서에 관계없이 루프 번호로 찾는다.</summary>
        internal static LoopScalingData FindEnemyLoopScaling(int loop, out LoopScalingData previous, out bool beyondTable)
        {
            LoopScalingData current = null;
            previous = null;
            beyondTable = true;
            var table = Db.loopScaling;
            if (table == null) return null;
            foreach (var row in table.Rows)
            {
                if (row == null || row.loop < 1) continue;
                if (row.loop >= loop) beyondTable = false;
                if (row.loop > loop) continue;
                if (current == null || row.loop > current.loop)
                {
                    previous = current;
                    current = row;
                }
                else if (row.loop < current.loop && (previous == null || row.loop > previous.loop))
                {
                    previous = row;
                }
            }
            return current;
        }

        // ───────────────────────── 내부 ─────────────────────────

        private static GameDatabase Db
        {
            get
            {
                if (_db == null) AutoLoad();
                return _db;
            }
        }

        private static void AutoLoad()
        {
#if UNITY_EDITOR
            string[] guids = UnityEditor.AssetDatabase.FindAssets("t:" + nameof(GameDatabase));
            if (guids.Length > 0)
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guids[0]);
                _db = UnityEditor.AssetDatabase.LoadAssetAtPath<GameDatabase>(path);
                Utils.LogWarning($"[GameData] Init 없이 호출되어 에디터에서 자동으로 불러왔습니다: {path}\n" +
                                 "빌드에서는 GameDataLoader(또는 GameManager)가 GameData.Init을 호출해야 합니다.");
                return;
            }
            throw new InvalidOperationException(
                "[GameData] GameDatabase 에셋이 없습니다. Tools → Data → Import All을 먼저 실행하세요.");
#else
            throw new InvalidOperationException(
                "[GameData] GameData.Init이 호출되지 않았습니다. 첫 씬에 GameDataLoader를 배치하세요.");
#endif
        }

        private static T Require<T>(T table, string tabName) where T : UnityEngine.Object
        {
            if (table == null)
                throw new InvalidOperationException($"[GameData] {tabName} 탭이 임포트되지 않았습니다. Tools → Data → Import All을 확인하세요.");
            return table;
        }

        private static T Find<T>(DataTable<T> table, string key) where T : class, IDataRow
        {
            var row = table.Get(key);
            if (row == null) Utils.LogError($"[GameData] {table.name}에 '{key}'가 없습니다.");
            return row;
        }
    }
}
