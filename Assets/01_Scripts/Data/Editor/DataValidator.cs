using System.Linq;
using DiceHero.GameSystem.Items;
using UnityEngine;

namespace Data.EditorTools
{
    /// <summary>
    /// 탭끼리 맞물리는 값 검사 (임포트 후 실행).
    /// 여기서 나온 오류는 이미 저장된 데이터에 대한 경고이므로, 시트를 고친 뒤 다시 임포트할 것.
    /// </summary>
    public static class DataValidator
    {
        public static void Validate(GameDatabase db, ImportLog log)
        {
            CheckConfig(db, log);
            CheckMonsters(db, log);
            CheckBossDebuffs(db, log);
            CheckRewards(db, log);
            CheckDropRates(db, log);
            CheckShop(db, log);
            CheckEnemyDiceRates(db, log);
            CheckShopTalk(db, log);
            CheckTutorialLines(db, log);
            CheckCharacters(db, log);
            CheckItems(db, log);
        }

        // 캐릭터 목록 (Character 탭 → 캐릭터 에셋). 시작 주사위가 Dice 탭·시작 칸 수와 맞는지 확인
        private static void CheckCharacters(GameDatabase db, ImportLog log)
        {
            CharacterCatalog catalog = CharacterImporter.FindCatalog();
            if (catalog == null || db.dice == null) return;

            foreach (CharacterDefinition c in catalog.Characters)
            {
                if (c == null)
                {
                    log.Warn("[Character] CharacterCatalog에 빈 칸이 있습니다.");
                    continue;
                }

                foreach (string id in c.StartDice)
                {
                    DiceData dice = db.dice.Get(id);
                    if (dice == null) log.Error($"[Character] {c.Id}: StartDice의 '{id}'가 Dice 탭에 없습니다.");
                    else if (!dice.enabled) log.Warn($"[Character] {c.Id}: StartDice의 '{id}'가 Dice 탭에서 꺼져 있습니다.");
                    else if (dice.usableBy == UsableBy.Enemy) log.Error($"[Character] {c.Id}: StartDice의 '{id}'는 적 전용 주사위입니다.");
                }

                if (c.StartDice.Length == 0)
                    log.Warn($"[Character] {c.Id}: StartDice가 비어 있어 Config의 StartDice로 시작합니다.");
                if (db.config != null && c.StartDice.Length > db.config.startSlot)
                    log.Error($"[Character] {c.Id}: StartDice 개수({c.StartDice.Length})가 StartSlot({db.config.startSlot})보다 많아 넘는 주사위는 빠집니다.");
                bool needsValue = c.UnlockKind == CharacterUnlockKind.BestScore || c.UnlockKind == CharacterUnlockKind.LoopClear
                                  || c.UnlockKind == CharacterUnlockKind.MaxDamage;
                if (needsValue && c.UnlockScore < 1)
                    log.Warn($"[Character] {c.Id}: UnlockType이 {c.UnlockKind}인데 UnlockValue가 0이라 처음부터 열립니다.");
                if (c.UnlockKind != CharacterUnlockKind.Default && string.IsNullOrWhiteSpace(c.UnlockHint))
                    log.Warn($"[Character] {c.Id}: 잠긴 캐릭터인데 UnlockHint(해금 조건 문구)가 비어 있습니다.");
            }
        }

        // 유물 (Item 탭). 수치가 빠져 효과가 없거나, 쿨타임이 빠져 매번 발동하는 줄을 찾는다
        private static void CheckItems(GameDatabase db, ImportLog log)
        {
            if (db.items == null) return;
            foreach (ItemData i in db.items.Rows.Where(i => i.enabled))
            {
                if (i.kind == ItemKind.DpPower && i.value < 1)
                    log.Error($"[Item] {i.id}: DpPower의 Value는 1 이상이어야 합니다 (DP 몇마다 공격력 +1인지).");
                else if (i.value == 0 && i.desc.Contains("{0}"))
                    log.Warn($"[Item] {i.id}: 설명에 {{0}}이 있는데 Value가 0입니다.");
                if (i.cooldown == 0 && i.desc.Contains("{1}"))
                    log.Warn($"[Item] {i.id}: 설명에 {{1}}이 있는데 Cooldown이 0이라 쉬지 않고 매번 발동합니다.");
                if (string.IsNullOrWhiteSpace(i.desc)) log.Warn($"[Item] {i.id}: Desc(설명)가 비어 있습니다.");
                if (i.grade != Grade.Epic && i.grade != Grade.Legend)
                    log.Warn($"[Item] {i.id}: 유물 등급은 Epic(영웅) 또는 Legend(전설)이어야 합니다.");
            }
        }

        // 상점 주인 대사 (Story 탭 Shop* 종류). 빠지면 그 상황에서 말풍선이 바뀌지 않으므로 경고
        private static readonly StoryType[] ShopTalkTypes =
        {
            StoryType.ShopEnter, StoryType.ShopBuy, StoryType.ShopNotEnough, StoryType.ShopSoldOut, StoryType.ShopNotUseful,
            StoryType.ShopReroll,
        };

        private static void CheckShopTalk(GameDatabase db, ImportLog log)
        {
            if (db.story == null)
            {
                log.Warn("[Story] Story 탭이 임포트되지 않아 상점 주인 대사가 나오지 않습니다 (SheetConfig에서 Story 켜기).");
                return;
            }

            var missing = ShopTalkTypes
                .Where(t => !db.story.Rows.Any(s => s.type == t && !string.IsNullOrWhiteSpace(s.text)))
                .ToList();
            if (missing.Count > 0)
                log.Warn($"[Story] 상점 주인 대사 행이 없습니다: {string.Join(", ", missing)} " +
                         "(입장·구매는 대사 없이, DP 부족·품절·효과 없음은 코드 기본 문구로 나옵니다)");
        }

        // 튜토리얼 대사 (Story 탭 Tutorial). TutorialController가 ID로 찾으므로 ID가 빠지거나 틀리면 코드 기본 문구가 나온다
        private const int TutorialLineCount = 15;

        private static void CheckTutorialLines(GameDatabase db, ImportLog log)
        {
            if (db.story == null) return;   // 탭 누락은 CheckShopTalk에서 경고

            var expected = Enumerable.Range(1, TutorialLineCount).Select(n => $"TUT_{n:00}").ToList();
            var missing = expected.Where(id => string.IsNullOrWhiteSpace(db.story.Get(id)?.text)).ToList();
            if (missing.Count > 0)
                log.Warn($"[Story] 튜토리얼 대사가 없거나 비어 있습니다: {string.Join(", ", missing)} (코드 기본 문구로 나옵니다)");

            var unknown = db.story.Rows.Where(s => s.type == StoryType.Tutorial && !expected.Contains(s.id)).Select(s => s.id).ToList();
            if (unknown.Count > 0)
                log.Warn($"[Story] 튜토리얼에서 쓰지 않는 ID입니다: {string.Join(", ", unknown)} (TUT_01 ~ TUT_{TutorialLineCount:00}만 씁니다)");
        }

        private static void CheckConfig(GameDatabase db, ImportLog log)
        {
            if (db.config == null || db.dice == null) return;
            foreach (var id in db.config.startDice)
            {
                if (db.dice.Get(id) == null) log.Error($"[Config] StartDice의 '{id}'가 Dice 탭에 없습니다.");
            }
            if (db.config.startDice.Length > db.config.startSlot)
                log.Error($"[Config] StartDice 개수({db.config.startDice.Length})가 StartSlot({db.config.startSlot})보다 많습니다.");

            var c = db.config;
            if (c.normalBattleMin < 1 || c.normalBattleMax < c.normalBattleMin)
                log.Error($"[Config] NormalBattleMin/Max({c.normalBattleMin}/{c.normalBattleMax})가 올바르지 않습니다.");
            if (c.midBossMin < 0 || c.midBossMax < c.midBossMin)
                log.Error($"[Config] MidBossMin/Max({c.midBossMin}/{c.midBossMax})가 올바르지 않습니다.");
            if (c.shopMin < 0 || c.shopMax < c.shopMin)
                log.Error($"[Config] ShopMin/Max({c.shopMin}/{c.shopMax})가 올바르지 않습니다.");

            // 루프 노드 수는 고정하기로 했다 (12/15, 10개). 각 개수를 따로 뽑아 더하므로 Min과 Max가 모두 같아야 고정된다.
            // 기대 개수(10)는 GameFlowCoordinator가 들고 있어 여기서는 고정 여부만 보고, 개수는 안내로 남긴다.
            int minNodes = c.normalBattleMin + c.midBossMin + c.shopMin + 1;   // +1 = 최종 보스
            int maxNodes = c.normalBattleMax + c.midBossMax + c.shopMax + 1;
            if (minNodes != maxNodes)
                log.Warn($"[Config] 루프 노드 수가 {minNodes}~{maxNodes}개로 루프마다 달라집니다. 고정하려면 NormalBattle / MidBoss / Shop의 " +
                         $"Min과 Max를 같게 하세요 (지금 {c.normalBattleMin}~{c.normalBattleMax} / {c.midBossMin}~{c.midBossMax} / {c.shopMin}~{c.shopMax}).");
            else
                log.Info($"[Config] 루프 노드 {minNodes}개 고정 (일반 {c.normalBattleMin} + 중간 보스 {c.midBossMin} + 상점 {c.shopMin} + 최종 보스 1)");

            if (c.endingLoop < 1)
                log.Error($"[Config] EndingLoop({c.endingLoop})는 1 이상이어야 합니다.");
            if (c.loopHpStep < 0f || c.loopAtkStepNormal < 0 || c.loopAtkStepMidBoss < 0 || c.loopAtkStepBoss < 0)
                log.Error($"[Config] LoopHpStep({c.loopHpStep}), LoopAtkStepNormal/MidBoss/Boss({c.loopAtkStepNormal}/{c.loopAtkStepMidBoss}/{c.loopAtkStepBoss})는 " +
                          "0 이상이어야 합니다 (음수면 루프마다 적이 약해짐).");

            if (c.startGold < 0)
                log.Error($"[Config] StartGold({c.startGold})는 0 이상이어야 합니다.");
            else if (c.startGold > 0)
                log.Warn($"[Config] StartGold가 {c.startGold}입니다. 테스트용이면 커밋 전에 0으로 되돌려 주세요.");

            // 상점 다시 굴리기 비용 (첫 비용 + 증가량 × 굴린 횟수)
            if (c.shopRerollCost < 0 || c.shopRerollCostStep < 0)
                log.Error($"[Config] ShopRerollCost({c.shopRerollCost}) / ShopRerollCostStep({c.shopRerollCostStep})는 0 이상이어야 합니다.");
            else if (c.shopRerollCost % ShopGenerator.PriceStep != 0 || c.shopRerollCostStep % ShopGenerator.PriceStep != 0)
                log.Warn($"[Config] ShopRerollCost({c.shopRerollCost}) / ShopRerollCostStep({c.shopRerollCostStep})가 " +
                         $"상점 가격 단위({ShopGenerator.PriceStep})의 배수가 아닙니다.");
        }

        private static void CheckMonsters(GameDatabase db, ImportLog log)
        {
            if (db.monsters == null) return;
            foreach (var m in db.monsters.Rows)
            {
                if (m.hp <= 0) log.Error($"[Monster] {m.id}: HP가 0 이하입니다.");
                // DiceIds가 비어 있으면 EnemyDiceRate 확률 배분을 쓴다
                if (m.diceIds.Length == 0 && m.enabled)
                {
                    if (db.enemyDiceRates == null)
                        log.Error($"[Monster] {m.id}: DiceIds가 비어 있는데 EnemyDiceRate 탭이 임포트되지 않았습니다 (SheetConfig에서 켜기).");
                    else if (!db.enemyDiceRates.Rows.Any(row => row.tier == m.tier && row.minLoop <= 1))
                        log.Error($"[Monster] {m.id}: DiceIds가 비어 있는데 EnemyDiceRate 탭에 {m.tier} 행이 없습니다.");
                }
                if (db.dice == null) continue;

                foreach (var diceId in m.diceIds)
                {
                    var dice = db.dice.Get(diceId);
                    if (dice == null) log.Error($"[Monster] {m.id}: 주사위 '{diceId}'가 Dice 탭에 없습니다.");
                    else if (dice.usableBy == UsableBy.Player) log.Warn($"[Monster] {m.id}: '{diceId}'는 플레이어 전용 주사위입니다.");
                }
            }

            if (!db.monsters.Rows.Any(m => m.enabled && m.tier == MonsterTier.Boss))
                log.Warn("[Monster] 사용 중(Enabled)인 보스가 하나도 없습니다.");
        }

        private static void CheckBossDebuffs(GameDatabase db, ImportLog log)
        {
            if (db.bossDebuffs == null || db.monsters == null) return;
            foreach (var d in db.bossDebuffs.Rows)
            {
                var boss = db.monsters.Get(d.bossId);
                if (boss == null) log.Error($"[BossDebuff] {d.id}: BossId '{d.bossId}'가 Monster 탭에 없습니다.");
                else if (boss.tier != MonsterTier.Boss) log.Error($"[BossDebuff] {d.id}: '{d.bossId}'의 Tier가 Boss가 아닙니다.");
            }
        }

        private static void CheckRewards(GameDatabase db, ImportLog log)
        {
            if (db.rewards == null) return;
            foreach (var r in db.rewards.Rows.Where(r => r.enabled))
            {
                if (r.weight <= 0) log.Error($"[Reward] {r.id}: Weight가 0 이하입니다.");
                if (r.type == RewardType.Item)
                {
                    if (r.diceGrade != Grade.Epic && r.diceGrade != Grade.Legend)
                        log.Error($"[Reward] {r.id}: 유물 보상의 Value(등급)는 Epic 또는 Legend여야 합니다.");
                    else if (db.items != null && !db.items.Rows.Any(i => i.enabled && i.grade == r.diceGrade))
                        log.Error($"[Reward] {r.id}: 지급할 {r.diceGrade} 등급 유물이 Item 탭에 없습니다 (Enabled 확인).");
                    continue;
                }
                if (r.type != RewardType.Dice || db.dice == null) continue;

                bool hasPool = db.dice.Rows.Any(d =>
                    d.enabled && d.inRewardPool && d.grade == r.diceGrade && d.usableBy != UsableBy.Enemy);
                if (!hasPool) log.Error($"[Reward] {r.id}: 지급할 {r.diceGrade} 등급 주사위가 Dice 탭에 없습니다 (InRewardPool 확인).");
            }
        }

        private static void CheckDropRates(GameDatabase db, ImportLog log)
        {
            if (db.dropRates == null) return;
            foreach (var d in db.dropRates.Rows)
            {
                float sum = d.Sum;
                if (Mathf.Abs(sum - 100f) > 0.01f) log.Error($"[DropRate] {d.source}: 확률 합계가 {sum}입니다 (100이어야 함).");
                if (GradeOrder.LowToHigh.Any(g => d.GetRate(g) < 0f)) log.Error($"[DropRate] {d.source}: 음수 확률이 있습니다.");
            }
        }

        private static void CheckShop(GameDatabase db, ImportLog log)
        {
            if (db.shop == null) return;
            foreach (var grade in GradeOrder.LowToHigh)
            {
                if (!db.shop.TryGet(grade.ToString(), out _))
                    log.Warn($"[Shop] {grade} 등급 줄이 없어 상점에 나오지 않습니다.");
            }

            foreach (var s in db.shop.Rows)
            {
                if (s.priceMin > s.priceMax) log.Error($"[Shop] {s.grade}: PriceMin({s.priceMin})이 PriceMax({s.priceMax})보다 큽니다.");
                if (s.count < 0) log.Error($"[Shop] {s.grade}: Count가 음수입니다.");
                if (s.count <= 0 || db.rewards == null) continue;

                // 골드 보상은 상점에서 제외되므로 세지 않는다
                int sellable = db.rewards.Rows.Count(r =>
                    r.enabled && r.inShop && r.grade == s.grade && r.type != RewardType.Gold);
                if (sellable < s.count)
                    log.Warn($"[Shop] {s.grade}: 판매 가능한 보상({sellable}개)이 Count({s.count})보다 적습니다 (Reward 탭 InShop 확인).");
            }

            if (db.rewards != null)
            {
                foreach (var r in db.rewards.Rows.Where(r => r.enabled && r.inShop && r.type == RewardType.Gold))
                    log.Warn($"[Reward] {r.id}: 골드 보상은 상점에서 팔지 않습니다 (InShop을 끄세요).");
            }
        }

        private static void CheckEnemyDiceRates(GameDatabase db, ImportLog log)
        {
            if (db.enemyDiceRates == null) return;
            foreach (var e in db.enemyDiceRates.Rows)
            {
                if (e.hasGradeRanges)
                {
                    CheckEnemyPool(db, log, e.tier, Grade.Common, e.hasGradeWeights && e.commonWeight == 0 ? 0 : e.commonMax);
                    CheckEnemyPool(db, log, e.tier, Grade.Rare, e.hasGradeWeights && e.rareWeight == 0 ? 0 : e.rareMax);
                    CheckEnemyPool(db, log, e.tier, Grade.Epic, e.hasGradeWeights && e.epicWeight == 0 ? 0 : e.epicMax);
                    CheckEnemyPool(db, log, e.tier, Grade.Legend, e.hasGradeWeights && e.legendWeight == 0 ? 0 : e.legendMax);
                    continue;
                }

                int sum = e.common + e.rare + e.legend;
                if (sum != 100) log.Error($"[EnemyDiceRate] {e.tier}: 확률 합계가 {sum}입니다 (100이어야 함).");
                if (e.diceCount < 1 || e.diceCountAfterMidBoss < 1)
                    log.Error($"[EnemyDiceRate] {e.tier}: DiceCount / DiceCountAfterMidBoss는 1 이상이어야 합니다.");

                if (db.dice == null) continue;
                CheckEnemyPool(db, log, e.tier, Grade.Common, e.common);
                CheckEnemyPool(db, log, e.tier, Grade.Rare, e.rare);
                CheckEnemyPool(db, log, e.tier, Grade.Legend, e.legend);
            }
        }

        // 확률이 0보다 큰 등급에 적이 쓸 수 있는 주사위가 실제로 있는지
        private static void CheckEnemyPool(GameDatabase db, ImportLog log, MonsterTier tier, Grade grade, int rate)
        {
            if (rate <= 0 || db.dice == null) return;
            bool hasPool = db.dice.Rows.Any(d => d.enabled && d.grade == grade && d.usableBy != UsableBy.Player);
            if (!hasPool)
                log.Error($"[EnemyDiceRate] {tier}: {grade} 확률이 {rate}%인데 적이 쓸 수 있는 {grade} 주사위가 Dice 탭에 없습니다.");
        }
    }
}
