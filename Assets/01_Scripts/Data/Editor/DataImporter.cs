using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Core;
using DiceHero.GameSystem.Items;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace Data.EditorTools
{
    /// <summary>
    /// 구글 시트 → CSV → ScriptableObject 임포터.
    ///
    /// Tools/Data/Import All          : 시트에서 CSV를 받아 03_Data/Sheets에 저장한 뒤 SO 갱신
    /// Tools/Data/Import From Local CSV : 이미 받아 둔 CSV로만 SO 갱신 (오프라인용)
    /// Tools/Data/Open Google Sheet   : 시트를 브라우저로 열기
    ///
    /// 탭에 오류가 하나라도 있으면 그 탭은 저장하지 않고 기존 데이터를 유지한다.
    /// </summary>
    public static class DataImporter
    {
        private const string SheetsFolder = "Assets/03_Data/Sheets";
        private const string TablesFolder = "Assets/03_Data/Tables";
        private const string DatabasePath = "Assets/03_Data/DT_GameDatabase.asset";
        private const int TimeoutSeconds = 30;

        // ───────────────────────── 메뉴 ─────────────────────────

        [MenuItem("Tools/Data/Import All", priority = 0)]
        public static async void ImportAll()
        {
            var config = FindConfig();
            if (config == null) return;

            if (string.IsNullOrWhiteSpace(config.sheetId))
            {
                EditorUtility.DisplayDialog("Data Import", "SheetConfig에 시트 ID가 비어 있습니다.", "확인");
                Selection.activeObject = config;
                return;
            }

            var tabs = config.tabs.Where(t => t.enabled && !string.IsNullOrWhiteSpace(t.name)).ToList();
            var log = new ImportLog();
            var downloaded = new List<string>();
            Directory.CreateDirectory(SheetsFolder);

            try
            {
                for (int i = 0; i < tabs.Count; i++)
                {
                    var tab = tabs[i];
                    EditorUtility.DisplayProgressBar("Data Import", $"{tab.name} 받는 중... ({i + 1}/{tabs.Count})",
                        (float)i / tabs.Count);

                    if (string.IsNullOrWhiteSpace(tab.gid))
                    {
                        log.Error($"[{tab.name}] gid가 비어 있습니다. SheetConfig를 확인하세요.");
                        continue;
                    }

                    try
                    {
                        string csv = await Download(config.GetCsvUrl(tab));
                        if (LooksLikeHtml(csv))
                            throw new Exception("CSV 대신 웹페이지가 왔습니다. 시트 공유가 '링크가 있는 모든 사용자: 뷰어'인지, gid가 맞는지 확인하세요.");

                        File.WriteAllText(SheetPath(tab.name), csv, new UTF8Encoding(false));
                        downloaded.Add(tab.name);
                    }
                    catch (Exception e)
                    {
                        log.Error($"[{tab.name}] 다운로드 실패: {e.Message}");
                    }
                }
            }
            catch (Exception e)
            {
                log.Error($"다운로드 중 예외: {e}");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            AssetDatabase.Refresh();
            ImportTabs(downloaded, log);
        }

        [MenuItem("Tools/Data/Import From Local CSV", priority = 1)]
        public static void ImportFromLocal()
        {
            var config = FindConfig(showDialog: false);
            IEnumerable<string> names = config != null
                ? config.tabs.Where(t => t.enabled).Select(t => t.name)
                : Directory.Exists(SheetsFolder)
                    ? Directory.GetFiles(SheetsFolder, "*.csv").Select(Path.GetFileNameWithoutExtension)
                    : Enumerable.Empty<string>();

            ImportTabs(names.ToList(), new ImportLog());
        }

        [MenuItem("Tools/Data/Open Google Sheet", priority = 20)]
        public static void OpenSheet()
        {
            var config = FindConfig();
            if (config != null && !string.IsNullOrWhiteSpace(config.sheetId)) Application.OpenURL(config.GetEditUrl());
        }

        // ───────────────────────── 임포트 ─────────────────────────

        private static void ImportTabs(List<string> tabNames, ImportLog log)
        {
            if (tabNames.Count == 0)
            {
                log.Warn("임포트할 탭이 없습니다.");
                log.Print();
                return;
            }

            var db = LoadOrCreate<GameDatabase>(DatabasePath);

            try
            {
                for (int i = 0; i < tabNames.Count; i++)
                {
                    string name = tabNames[i];
                    EditorUtility.DisplayProgressBar("Data Import", $"{name} 변환 중...", (float)i / tabNames.Count);

                    string path = SheetPath(name);
                    if (!File.Exists(path))
                    {
                        log.Error($"[{name}] CSV 파일이 없습니다: {path}");
                        continue;
                    }

                    try
                    {
                        var table = CsvParser.Parse(name, File.ReadAllText(path, Encoding.UTF8));
                        ImportTab(name, table, db, log);
                    }
                    catch (Exception e)
                    {
                        log.Error($"[{name}] {e.Message}");
                    }
                }

                DataValidator.Validate(db, log);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            EditorUtility.SetDirty(db);
            AssetDatabase.SaveAssets();
            log.Print();
        }

        private static void ImportTab(string name, CsvTable table, GameDatabase db, ImportLog log)
        {
            switch (name)
            {
                case "Config": db.config = ImportConfig(table, db.config, log); break;
                case "Dice": db.dice = ImportRows<DiceTable, DiceData>(table, ParseDice, log, SkipInactiveDiceDraft); break;
                case "Monster": db.monsters = ImportRows<MonsterTable, MonsterData>(table, ParseMonster, log); break;
                case "BossDebuff": db.bossDebuffs = ImportRows<BossDebuffTable, BossDebuffData>(table, ParseBossDebuff, log); break;
                case "Reward": db.rewards = ImportRows<RewardTable, RewardData>(table, ParseReward, log); break;
                case "DropRate": db.dropRates = ImportRows<DropRateTable, DropRateData>(table, ParseDropRate, log); break;
                case "Shop": db.shop = ImportRows<ShopTable, ShopData>(table, ParseShop, log); break;
                case "TargetStage": db.targetStages = ImportRows<TargetStageTable, TargetStageData>(table, ParseTargetStage, log); break;
                case "LoopScaling": db.loopScaling = ImportRows<LoopScalingTable, LoopScalingData>(table, ParseLoopScaling, log); break;
                case "EnemyDiceRate": db.enemyDiceRates = ImportRows<EnemyDiceRateTable, EnemyDiceRateData>(table, ParseEnemyDiceRate, log); break;
                case "Story": db.story = ImportRows<StoryTable, StoryData>(table, ParseStory, log); break;
                case "Item": db.items = ImportRows<ItemTable, ItemData>(table, ParseItem, log); break;
                case "Character": CharacterImporter.Import(table, log); break;   // 표 대신 캐릭터 에셋에 바로 쓴다
                default:
                    log.Warn($"[{name}] 임포터가 없는 탭이라 건너뜁니다. DataImporter.ImportTab에 추가하세요.");
                    break;
            }
        }

        /// <summary>행 단위 탭 공통 처리. 오류가 있으면 저장하지 않고 기존 에셋을 그대로 돌려준다.</summary>
        private static TTable ImportRows<TTable, TRow>(CsvTable table, Func<CsvRow, TRow> parse, ImportLog log, Func<CsvRow, bool> skip = null)
            where TTable : DataTable<TRow>
            where TRow : class, IDataRow
        {
            string assetPath = $"{TablesFolder}/DT_{table.Name}.asset";
            var rows = new List<TRow>();
            var seen = new Dictionary<string, int>();
            int errors = 0;

            foreach (var csvRow in table.Rows)
            {
                try
                {
                    if (skip != null && skip(csvRow)) continue;
                    var row = parse(csvRow);
                    if (string.IsNullOrEmpty(row.Key))
                    {
                        log.Error($"[{table.Name}] {csvRow.RowNumber}행: 키(Id)가 비어 있습니다.");
                        errors++;
                        continue;
                    }
                    if (seen.TryGetValue(row.Key, out int firstRow))
                    {
                        log.Error($"[{table.Name}] {csvRow.RowNumber}행: 키 '{row.Key}'가 {firstRow}행과 중복됩니다.");
                        errors++;
                        continue;
                    }
                    seen.Add(row.Key, csvRow.RowNumber);
                    rows.Add(row);
                }
                catch (CsvDataException e)
                {
                    log.Error(e.Message);
                    errors++;
                }
            }

            if (errors > 0)
            {
                log.Error($"[{table.Name}] 오류 {errors}개 → 저장하지 않고 기존 데이터를 유지합니다.");
                return AssetDatabase.LoadAssetAtPath<TTable>(assetPath);
            }

            var asset = LoadOrCreate<TTable>(assetPath);
            asset.SetRows(rows);
            EditorUtility.SetDirty(asset);
            log.Info($"[{table.Name}] {rows.Count}행");
            return asset;
        }

        /// <summary>Config 탭(Key/Value)을 GameConfig의 같은 이름 필드에 넣는다.</summary>
        private static GameConfig ImportConfig(CsvTable table, GameConfig current, ImportLog log)
        {
            var fields = typeof(GameConfig)
                .GetFields(BindingFlags.Public | BindingFlags.Instance)
                .ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);

            var values = new List<(FieldInfo field, object value)>();
            var assigned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int errors = 0;

            foreach (var row in table.Rows)
            {
                string key = row.Str("Key");
                if (key.Length == 0) continue;

                if (!fields.TryGetValue(key, out var field))
                {
                    log.Warn($"[Config] {row.RowNumber}행: GameConfig에 '{key}' 필드가 없어 건너뜁니다.");
                    continue;
                }

                try
                {
                    values.Add((field, ReadConfigValue(row, field.FieldType)));
                    assigned.Add(field.Name);
                }
                catch (CsvDataException e)
                {
                    log.Error(e.Message);
                    errors++;
                }
            }

            if (errors > 0)
            {
                log.Error($"[Config] 오류 {errors}개 → 저장하지 않고 기존 데이터를 유지합니다.");
                return current;
            }

            foreach (var name in fields.Keys.Where(n => !assigned.Contains(n)))
                log.Warn($"[Config] 시트에 '{name}' 값이 없어 기존 값을 유지합니다.");

            var config = LoadOrCreate<GameConfig>($"{TablesFolder}/DT_GameConfig.asset");
            foreach (var (field, value) in values) field.SetValue(config, value);
            EditorUtility.SetDirty(config);
            log.Info($"[Config] {values.Count}개 값");
            return config;
        }

        private static object ReadConfigValue(CsvRow row, Type type)
        {
            const string col = "Value";
            if (type == typeof(int)) return row.Int(col);
            if (type == typeof(float)) return row.Float(col);
            if (type == typeof(bool)) return row.Bool(col);
            if (type == typeof(string)) return row.Str(col);
            if (type == typeof(string[])) return row.StrList(col);
            if (type == typeof(int[])) return row.IntList(col);
            throw new CsvDataException(row, col, $"GameConfig 필드 타입 {type.Name}은 지원하지 않습니다", row.Raw(col));
        }

        // ───────────────────────── 탭별 행 변환 ─────────────────────────
        // 시트에 컬럼을 추가하면 여기와 DataRows.cs에 같이 추가한다.

        private static bool SkipInactiveDiceDraft(CsvRow r)
        {
            if (r.Bool("Enabled", true)) return false;
            return !Enum.TryParse(r.Str("EffectType"), true, out DiceEffectType effect)
                || !Enum.IsDefined(typeof(DiceEffectType), effect);
        }

        private static DiceData ParseDice(CsvRow r)
        {
            DiceEffectType effect = r.Enum<DiceEffectType>("EffectType");
            return new DiceData
            {
                id = r.Str("Id", true),
                name = r.Str("Name"),
                faces = (effect == DiceEffectType.Fate || effect == DiceEffectType.CopyLastFace || effect == DiceEffectType.SwapTotals) ? new[] { 0 } : r.IntList("Faces", true),
                grade = r.Enum<Grade>("Grade"),
                usableBy = r.Enum<UsableBy>("UsableBy"),
                effectType = effect,
                perBattleLimit = r.Int("PerBattleLimit", 0),
                inRewardPool = r.Bool("InRewardPool", true),
                enabled = r.Bool("Enabled", true),
                desc = r.Str("Desc"),
            };
        }

        private static MonsterData ParseMonster(CsvRow r) => new MonsterData
        {
            id = r.Str("Id", true),
            name = r.Str("Name"),
            tier = r.Enum<MonsterTier>("Tier"),
            hp = r.Int("HP"),
            atk = r.Int("ATK", 0),
            heal = ReadOptionalHealingPower(r, "Heal"),
            diceIds = r.StrList("DiceIds"),
            spriteKey = r.Str("SpriteKey"),
            enabled = r.Bool("Enabled", true),
            desc = r.Str("Desc"),
        };

        private static BossDebuffData ParseBossDebuff(CsvRow r) => new BossDebuffData
        {
            id = r.Str("Id", true),
            bossId = r.Str("BossId", true),
            debuffType = r.Enum<DebuffType>("DebuffType"),
            param = r.Float("Param", 0f),
            conditionType = r.Enum<SpawnConditionType>("ConditionType"),
            conditionValue = r.Int("ConditionValue", 0),
            enabled = r.Bool("Enabled", true),
            desc = r.Str("Desc"),
        };

        private static RewardData ParseReward(CsvRow r)
        {
            var type = r.Enum<RewardType>("Type");
            bool isPercent = false;
            // Dice 보상은 Value에 주사위 등급, Item 보상은 Value에 유물 등급(Epic / Legend), 나머지는 수치 (체력 회복은 "40%"처럼 비율도 가능)
            bool gradeValue = type == RewardType.Dice || type == RewardType.Item;
            int amount = gradeValue ? 0 : ReadRewardAmount(r, type, out isPercent);
            return new RewardData
            {
                id = r.Str("Id", true),
                name = r.Str("Name"),
                type = type,
                amount = amount,
                isPercent = isPercent,
                diceGrade = gradeValue ? r.Enum<Grade>("Value") : Grade.Common,
                grade = r.Enum<Grade>("Grade"),
                weight = r.Int("Weight", 1),
                inShop = r.Bool("InShop", true),
                enabled = r.Bool("Enabled", true),
                desc = r.Str("Desc"),
            };
        }

        private static int ReadRewardAmount(CsvRow r, RewardType type, out bool isPercent)
        {
            string raw = r.Raw("Value");
            isPercent = raw.EndsWith("%");
            if (!isPercent) return r.Int("Value");

            if (type != RewardType.Heal)
                throw new CsvDataException(r, "Value", "%는 체력 회복(Heal)에만 쓸 수 있습니다", raw);

            // 구글 시트가 "40.00%"로 내보내도 읽는다
            if (!float.TryParse(raw.TrimEnd('%').Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float percent)
                || percent != Mathf.Round(percent) || percent < 1f || percent > 100f)
                throw new CsvDataException(r, "Value", "1% ~ 100% 사이의 정수여야 합니다", raw);
            return (int)percent;
        }

        private static DropRateData ParseDropRate(CsvRow r) => new DropRateData
        {
            source = r.Enum<DropSource>("Source"),
            common = r.Float("Common"),
            rare = r.Float("Rare"),
            epic = r.HasColumn("Epic") ? r.Float("Epic") : 0f,   // 영웅 칸을 넣기 전 시트도 읽는다
            legend = r.Float("Legend"),
            desc = r.Str("Desc"),
        };

        private static ShopData ParseShop(CsvRow r) => new ShopData
        {
            grade = r.Enum<Grade>("Grade"),
            count = r.Int("Count"),
            priceMin = r.Int("PriceMin"),
            priceMax = r.Int("PriceMax"),
            desc = r.Str("Desc"),
        };

        private static TargetStageData ParseTargetStage(CsvRow r) => new TargetStageData
        {
            stage = r.Int("Stage"),
            phase = r.Enum<LoopPhase>("Phase"),
            target = r.Int("Target"),
            desc = r.Str("Desc"),
        };

        private static int ReadLoopAttackAdd(CsvRow row, string column)
        {
            int value = row.Int(column);
            if (value < 0)
                throw new CsvDataException(row, column, "공격력 가산값은 0 이상이어야 합니다.", row.Raw(column));
            return value;
        }

        private static int ReadOptionalHealingPower(CsvRow row, string column)
        {
            if (!row.HasColumn(column)) return 0;
            int value = row.Int(column, 0);
            if (value < 0)
                throw new CsvDataException(row, column, "치유력은 0 이상이어야 합니다.", row.Raw(column));
            return value;
        }

        private static LoopScalingData ParseLoopScaling(CsvRow r) => new LoopScalingData
        {
            loop = r.Int("Loop"),
            hpMul = r.Float("HpMul"),
            normalAtkAdd = ReadLoopAttackAdd(r, "NormalAtkAdd"),
            midBossAtkAdd = ReadLoopAttackAdd(r, "MidBossAtkAdd"),
            bossAtkAdd = ReadLoopAttackAdd(r, "BossAtkAdd"),
            normalHealAdd = ReadOptionalHealingPower(r, "NormalHealAdd"),
            midBossHealAdd = ReadOptionalHealingPower(r, "MidBossHealAdd"),
            bossHealAdd = ReadOptionalHealingPower(r, "BossHealAdd"),
            atkMul = r.Float("AtkMul"),
            desc = r.Str("Desc"),
        };

        private static EnemyDiceRateData ParseEnemyDiceRate(CsvRow r)
        {
            bool hasRanges = r.HasColumn("MinLoop");
            bool hasWeights = r.HasColumn("CommonWeight");
            int loop = hasRanges ? r.Int("MinLoop") : 1;
            int count = r.Int("DiceCount");
            var row = new EnemyDiceRateData
            {
                tier = r.Enum<MonsterTier>("Tier"),
                minLoop = loop,
                hasGradeRanges = hasRanges,
                hasGradeWeights = hasWeights,
                diceCount = count,
                diceCountAfterMidBoss = loop == 1 && r.HasColumn("DiceCountAfterMidBoss")
                    ? r.Int("DiceCountAfterMidBoss", count)
                    : count,
                desc = r.Str("Desc"),
            };

            if (!hasRanges)
            {
                row.common = r.Int("Common");
                row.rare = r.Int("Rare");
                row.legend = r.Int("Legend");
                return row;
            }

            if (row.minLoop < 1)
                throw new CsvDataException(r, "MinLoop", "1 이상이어야 합니다", r.Raw("MinLoop"));

            if (hasWeights)
            {
                (row.commonWeight, row.commonMax) = ReadEnemyDiceWeight(r, "Common");
                (row.rareWeight, row.rareMax) = ReadEnemyDiceWeight(r, "Rare");
                (row.epicWeight, row.epicMax) = ReadEnemyDiceWeight(r, "Epic");
                (row.legendWeight, row.legendMax) = ReadEnemyDiceWeight(r, "Legend");
                int capacity = (row.commonWeight > 0 ? row.commonMax : 0)
                    + (row.rareWeight > 0 ? row.rareMax : 0)
                    + (row.epicWeight > 0 ? row.epicMax : 0)
                    + (row.legendWeight > 0 ? row.legendMax : 0);
                CheckEnemyDiceCount(r, "DiceCount", row.diceCount, 1, capacity);
                if (loop == 1 && r.HasColumn("DiceCountAfterMidBoss"))
                    CheckEnemyDiceCount(r, "DiceCountAfterMidBoss", row.diceCountAfterMidBoss, 1, capacity);
                return row;
            }

            (row.commonMin, row.commonMax) = ReadEnemyDiceRange(r, "Common");
            (row.rareMin, row.rareMax) = ReadEnemyDiceRange(r, "Rare");
            (row.epicMin, row.epicMax) = ReadEnemyDiceRange(r, "Epic");
            (row.legendMin, row.legendMax) = ReadEnemyDiceRange(r, "Legend");
            int minimum = row.commonMin + row.rareMin + row.epicMin + row.legendMin;
            int maximum = row.commonMax + row.rareMax + row.epicMax + row.legendMax;
            CheckEnemyDiceCount(r, "DiceCount", row.diceCount, minimum, maximum);
            if (loop == 1 && r.HasColumn("DiceCountAfterMidBoss"))
                CheckEnemyDiceCount(r, "DiceCountAfterMidBoss", row.diceCountAfterMidBoss, minimum, maximum);
            return row;
        }

        private static (int weight, int max) ReadEnemyDiceWeight(CsvRow r, string grade)
        {
            string weightColumn = grade + "Weight";
            string maxColumn = grade + "Max";
            int weight = r.Int(weightColumn, 0);
            int max = r.Int(maxColumn, 0);
            if (weight < 0 || weight > 10000)
                throw new CsvDataException(r, weightColumn, "가중치는 0~10000 사이여야 합니다", r.Raw(weightColumn));
            if (max < 0 || max > 5)
                throw new CsvDataException(r, maxColumn, "최대 개수는 0~5 사이여야 합니다", r.Raw(maxColumn));
            return (weight, max);
        }

        private static (int min, int max) ReadEnemyDiceRange(CsvRow r, string grade)
        {
            string minColumn = grade + "Min";
            string maxColumn = grade + "Max";
            int min = r.Int(minColumn);
            int max = r.Int(maxColumn);
            if (min < 0 || max < min || max > 5)
                throw new CsvDataException(r, maxColumn, "0 ≤ 최소 ≤ 최대 ≤ 5이어야 합니다", r.Raw(maxColumn));
            return (min, max);
        }

        private static void CheckEnemyDiceCount(CsvRow r, string column, int count, int minimum, int maximum)
        {
            if (count < 1 || count > 5 || count < minimum || count > maximum)
                throw new CsvDataException(r, column, $"1~5개이며 등급별 합계 범위 {minimum}~{maximum}에 속해야 합니다", r.Raw(column));
        }

        private static StoryData ParseStory(CsvRow r) => new StoryData
        {
            id = r.Str("Id", true),
            type = r.Enum<StoryType>("Type"),
            order = r.Int("Order", 0),
            text = r.Str("Text"),
        };

        private static ItemData ParseItem(CsvRow r)
        {
            var kind = r.Enum<ItemKind>("Kind");
            if (kind == ItemKind.None) throw new CsvDataException(r, "Kind", "유물 효과 종류를 골라야 합니다", r.Raw("Kind"));

            int value = r.Int("Value", 0);
            if (value < 0) throw new CsvDataException(r, "Value", "0 이상이어야 합니다", r.Raw("Value"));
            int cooldown = r.Int("Cooldown", 0);
            if (cooldown < 0) throw new CsvDataException(r, "Cooldown", "0 이상이어야 합니다", r.Raw("Cooldown"));

            // 게임에서 문구를 만들 때 터지지 않게 여기서 미리 채워 본다
            string desc = r.Str("Desc");
            try { _ = string.Format(desc, value, cooldown); }
            catch (FormatException) { throw new CsvDataException(r, "Desc", "중괄호는 {0}(Value)과 {1}(Cooldown)만 쓸 수 있습니다", desc); }

            return new ItemData
            {
                id = r.Str("Id", true),
                name = r.Str("Name", true),
                kind = kind,
                value = value,
                cooldown = cooldown,
                grade = r.Enum<Grade>("Grade"),
                enabled = r.Bool("Enabled", true),
                desc = desc,
            };
        }

        // ───────────────────────── 유틸 ─────────────────────────

        private static string SheetPath(string tabName) => $"{SheetsFolder}/{tabName}.csv";

        private static SheetConfig FindConfig(bool showDialog = true)
        {
            string[] guids = AssetDatabase.FindAssets("t:" + nameof(SheetConfig));
            if (guids.Length == 0)
            {
                if (showDialog)
                {
                    EditorUtility.DisplayDialog("Data Import",
                        "SheetConfig 에셋이 없습니다.\nProject 창 우클릭 → Create → Data → Sheet Config로 만들어 주세요.", "확인");
                }
                return null;
            }

            if (guids.Length > 1)
                Utils.LogWarning($"[Data] SheetConfig가 {guids.Length}개 있습니다. 첫 번째 것을 사용합니다.");

            return AssetDatabase.LoadAssetAtPath<SheetConfig>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        private static Task<string> Download(string url)
        {
            var tcs = new TaskCompletionSource<string>();
            var request = UnityWebRequest.Get(url);
            request.timeout = TimeoutSeconds;

            request.SendWebRequest().completed += _ =>
            {
                try
                {
                    if (request.result == UnityWebRequest.Result.Success)
                        tcs.SetResult(request.downloadHandler.text);
                    else
                        tcs.SetException(new Exception($"{request.error} (HTTP {request.responseCode})"));
                }
                finally
                {
                    request.Dispose();
                }
            };

            return tcs.Task;
        }

        private static bool LooksLikeHtml(string text)
        {
            string head = text.TrimStart().Substring(0, Math.Min(200, text.TrimStart().Length)).ToLowerInvariant();
            return head.StartsWith("<!doctype html") || head.StartsWith("<html");
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;

            EnsureFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        private static void EnsureFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }

    /// <summary>임포트 결과를 모았다가 한 번에 출력한다.</summary>
    public class ImportLog
    {
        private readonly List<string> _infos = new List<string>();
        private readonly List<string> _warnings = new List<string>();
        private readonly List<string> _errors = new List<string>();

        public int ErrorCount => _errors.Count;

        public void Info(string message) => _infos.Add(message);
        public void Warn(string message) => _warnings.Add(message);
        public void Error(string message) => _errors.Add(message);

        public void Print()
        {
            foreach (var w in _warnings) Utils.LogWarning("[Data] " + w);
            foreach (var e in _errors) Utils.LogError("[Data] " + e);

            string summary = $"임포트 완료: 오류 {_errors.Count}개, 경고 {_warnings.Count}개\n" + string.Join("\n", _infos);
            if (_errors.Count > 0) Utils.LogError("[Data] " + summary);
            else Utils.Log("[Data] " + summary);

            EditorUtility.DisplayDialog("Data Import",
                _errors.Count > 0
                    ? $"오류 {_errors.Count}개가 있습니다. Console 창을 확인하세요.\n(오류가 난 탭은 기존 데이터를 유지합니다)"
                    : $"완료 (경고 {_warnings.Count}개)\n\n" + string.Join("\n", _infos),
                "확인");
        }
    }
}
