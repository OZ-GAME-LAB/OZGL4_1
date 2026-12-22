using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Data.EditorTools
{
    /// <summary>
    /// Character 탭 → 캐릭터 에셋(CharacterDefinition)과 캐릭터 목록(CharacterCatalog).
    ///
    /// 다른 탭과 달리 DT_ 표를 만들지 않고, 이미 있는 캐릭터 에셋에 값만 덮어쓴다.
    /// - 시트가 채우는 값: 이름, 체력, 공격력, 시작 DP, 시작 주사위, 해금 조건
    /// - Unity에서 넣는 값: 초상화 (임포트해도 그대로 남는다)
    /// - 시트에만 있는 Id: 새 캐릭터 에셋을 만든다 → 초상화를 넣어 줄 것
    /// - 목록 순서 = 시트의 행 순서. Enabled가 FALSE인 캐릭터는 목록에서 빠진다 (에셋은 남는다).
    /// </summary>
    public static class CharacterImporter
    {
        private const string Tab = "Character";
        private const string CharFolder = "Assets/03_Data/Char";
        private const string IdPrefix = "CHAR_";

        private class Row
        {
            public string Id, Name, Hint;
            public int Hp, Atk, Dp, UnlockValue;
            public string[] StartDice;
            public CharacterUnlockKind Unlock;
            public bool Enabled;
        }

        public static void Import(CsvTable table, ImportLog log)
        {
            if (!TryParse(table, log, out List<Row> rows)) return;

            CharacterCatalog catalog = FindCatalog();
            if (catalog == null)
            {
                log.Error($"[{Tab}] CharacterCatalog 에셋이 없어 저장하지 않았습니다 (Create → DiceHero → Character Catalog).");
                return;
            }

            List<CharacterDefinition> assets = LoadAll<CharacterDefinition>();
            var used = new HashSet<CharacterDefinition>();
            var listed = new List<CharacterDefinition>();
            int created = 0;

            foreach (Row row in rows)
            {
                CharacterDefinition asset = FindAsset(assets, row.Id);
                if (asset == null)
                {
                    asset = Create(row.Id);
                    created++;
                    log.Warn($"[{Tab}] {row.Id}: 새 캐릭터 에셋을 만들었습니다 → {AssetDatabase.GetAssetPath(asset)}");
                }

                Apply(asset, row);
                used.Add(asset);
                if (!row.Enabled) continue;

                listed.Add(asset);
                if (asset.Portrait == null)
                    log.Warn($"[{Tab}] {row.Id}({row.Name}): 초상화(Portrait)가 비어 있습니다. 캐릭터 에셋에서 넣어 주세요.");
            }

            foreach (CharacterDefinition asset in assets.Where(a => !used.Contains(a)))
                log.Warn($"[{Tab}] '{asset.Id}'({asset.name}.asset)가 시트에 없어 캐릭터 목록에서 뺐습니다.");

            SetCatalog(catalog, listed);
            log.Info($"[{Tab}] {rows.Count}행 (목록 {listed.Count}명, 새로 만듦 {created}명)");
        }

        // ───────────────────────── 시트 읽기 ─────────────────────────

        /// <summary>오류가 하나라도 있으면 false (에셋을 건드리지 않는다).</summary>
        private static bool TryParse(CsvTable table, ImportLog log, out List<Row> rows)
        {
            rows = new List<Row>();
            var seen = new Dictionary<string, int>();
            int errors = 0;

            foreach (CsvRow r in table.Rows)
            {
                try
                {
                    var row = new Row
                    {
                        Id = r.Str("Id", true),
                        Name = r.Str("Name", true),
                        Hp = r.Int("HP"),
                        Atk = r.Int("ATK", 0),
                        Dp = r.Int("DP", 0),
                        StartDice = r.StrList("StartDice"),
                        Unlock = r.Enum<CharacterUnlockKind>("UnlockType"),
                        UnlockValue = r.Int("UnlockValue", 0),
                        Hint = r.Str("UnlockHint"),
                        Enabled = r.Bool("Enabled", true),
                    };

                    if (row.Hp < 1) throw new CsvDataException(r, "HP", "1 이상이어야 합니다", r.Raw("HP"));
                    if (row.Atk < 0) throw new CsvDataException(r, "ATK", "0 이상이어야 합니다", r.Raw("ATK"));
                    if (row.Dp < 0) throw new CsvDataException(r, "DP", "0 이상이어야 합니다", r.Raw("DP"));
                    if (row.UnlockValue < 0) throw new CsvDataException(r, "UnlockValue", "0 이상이어야 합니다", r.Raw("UnlockValue"));
                    if (seen.TryGetValue(row.Id, out int first))
                        throw new CsvDataException(r, "Id", $"{first}행과 중복됩니다", row.Id);

                    seen.Add(row.Id, r.RowNumber);
                    rows.Add(row);
                }
                catch (CsvDataException e)
                {
                    log.Error(e.Message);
                    errors++;
                }
            }

            if (errors == 0 && !rows.Any(r => r.Enabled && r.Unlock == CharacterUnlockKind.Default))
            {
                log.Error($"[{Tab}] 처음부터 고를 수 있는 캐릭터(Enabled = TRUE, UnlockType = Default)가 1명 이상 있어야 합니다.");
                errors++;
            }

            if (errors > 0) log.Error($"[{Tab}] 오류 {errors}개 → 저장하지 않고 기존 데이터를 유지합니다.");
            return errors == 0;
        }

        // ───────────────────────── 에셋 쓰기 ─────────────────────────

        // CharacterDefinition의 값은 private이라 SerializedObject로 쓴다 (필드 이름이 바뀌면 여기도 고칠 것).
        private static void Apply(CharacterDefinition asset, Row row)
        {
            var so = new SerializedObject(asset);
            so.FindProperty("_id").stringValue = row.Id;
            so.FindProperty("_displayName").stringValue = row.Name;
            so.FindProperty("_hp").intValue = row.Hp;
            so.FindProperty("_atk").intValue = row.Atk;
            so.FindProperty("_dp").intValue = row.Dp;
            so.FindProperty("_unlockKind").intValue = (int)row.Unlock;
            so.FindProperty("_unlockScore").intValue = row.UnlockValue;
            so.FindProperty("_unlockHint").stringValue = row.Hint;

            SerializedProperty dice = so.FindProperty("_startDice");
            dice.arraySize = row.StartDice.Length;
            for (int i = 0; i < row.StartDice.Length; i++)
                dice.GetArrayElementAtIndex(i).stringValue = row.StartDice[i];

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        private static void SetCatalog(CharacterCatalog catalog, List<CharacterDefinition> list)
        {
            var so = new SerializedObject(catalog);
            SerializedProperty array = so.FindProperty("_characters");
            array.arraySize = list.Count;
            for (int i = 0; i < list.Count; i++)
                array.GetArrayElementAtIndex(i).objectReferenceValue = list[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(catalog);
        }

        private static CharacterDefinition Create(string id)
        {
            var asset = ScriptableObject.CreateInstance<CharacterDefinition>();
            AssetDatabase.CreateAsset(asset, AssetDatabase.GenerateUniqueAssetPath($"{CharFolder}/{id}.asset"));
            return asset;
        }

        // ───────────────────────── 찾기 ─────────────────────────

        // 예전 ID("00")로 남아 있는 에셋은 시트의 "CHAR_00"과 같은 캐릭터로 본다. 한 번 임포트하면 새 ID로 바뀐다.
        private static CharacterDefinition FindAsset(List<CharacterDefinition> assets, string id) =>
            assets.FirstOrDefault(a => a.Id == id) ?? assets.FirstOrDefault(a => IdPrefix + a.Id == id);

        /// <summary>캐릭터 목록 에셋. 없으면 null.</summary>
        public static CharacterCatalog FindCatalog() => LoadAll<CharacterCatalog>().FirstOrDefault();

        private static List<T> LoadAll<T>() where T : ScriptableObject =>
            AssetDatabase.FindAssets("t:" + typeof(T).Name)
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<T>)
                .Where(a => a != null)
                .ToList();
    }
}
