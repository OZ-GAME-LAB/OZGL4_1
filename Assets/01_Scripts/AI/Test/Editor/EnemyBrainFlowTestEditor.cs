using System;
using System.Collections.Generic;
using AI.BossDebuff;
using Data;
using UnityEditor;
using UnityEngine;
using Team = DiceHero.GameSystem.Battle;

namespace AI.TestEditors
{
    [CustomEditor(typeof(EnemyBrainFlowTest))]
    public sealed class EnemyBrainFlowTestEditor : UnityEditor.Editor
    {
        private bool _advanced;
        private Vector2 _scroll;

        private GameDatabase _cachedDatabase;
        private MonsterData[] _choices;
        private string[] _labels;
        private DiceTable _cachedDiceTable;
        private int _diceCount;
        private DiceData[] _playerDiceChoices;
        private DiceData[] _enemyDiceChoices;
        private string[] _playerDiceLabels;
        private string[] _enemyDiceLabels;

        private void OnEnable()
        {
            EditorApplication.projectChanged += Invalidate;
        }

        private void OnDisable()
        {
            EditorApplication.projectChanged -= Invalidate;
        }

        private void Invalidate()
        {
            _choices = null;
            _playerDiceChoices = null;
            _enemyDiceChoices = null;
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            var test = (EnemyBrainFlowTest)target;

            Section(
                "1. 전투 대상 · 모든 보스 선택",
                new Color(0.35f, 0.8f, 1f));

            Field("_database", "데이터베이스");

            MonsterData selected = DrawMonster();

            Field(
                "_allowDisabledMonster",
                "테스트에서 비활성 몬스터 허용");

            Field("_loop", "루프");

            var phase = serializedObject.FindProperty("_phase");

            phase.enumValueIndex = EditorGUILayout.Popup(
                "목표 숫자 단계",
                phase.enumValueIndex,
                new[]
                {
                    "시작",
                    "중간보스 이후",
                    "최종 보스 이후"
                });

            EditorGUILayout.LabelField("플레이어 시작 설정", EditorStyles.boldLabel);
            Field("_playerAttackOverride", "플레이어 공격력 · -1은 데이터값");
            Field("_usePlayerDiceIds", "플레이어 주사위 직접 구성");
            if (serializedObject.FindProperty("_usePlayerDiceIds").boolValue)
                DrawDiceList("_playerTestDiceIds", true);

            EditorGUILayout.LabelField("적 시작 설정", EditorStyles.boldLabel);
            Field("_useTestDiceIds", "적 주사위 직접 지정");

            if (serializedObject
                .FindProperty("_useTestDiceIds").boolValue)
            {
                DrawDiceList("_testDiceIds", false);
            }

            if (!serializedObject.FindProperty("_usePlayerDiceIds").boolValue)
                Field("_fillPlayerSlots", "플레이어 빈 슬롯을 일반 주사위로 채우기");
            Field("_useFixedPlayerFace", "플레이어 눈금 고정 · 테스트 전용");
            if (serializedObject.FindProperty("_useFixedPlayerFace").boolValue)
            {
                Field("_fixedPlayerFace", "고정 눈금 · 0과 음수도 가능");
                EditorGUILayout.HelpBox("고정 눈금을 켜면 플레이어의 모든 테스트 주사위가 해당 눈금만 나오도록 바뀝니다. 선택형의 원래 눈금을 고르려면 이 옵션을 끄세요.", MessageType.Info);
            }

            Field("_useFixedSeed", "Seed 고정");

            using (new EditorGUI.DisabledScope(
                !serializedObject
                    .FindProperty("_useFixedSeed").boolValue))
            {
                Field("_seed", "고정 Seed");
            }

            EditorGUILayout.LabelField(
                "마지막 실행 Seed",
                string.IsNullOrEmpty(test.Report)
                    ? "미실행"
                    : test.LastSeed.ToString());

            EditorGUILayout.HelpBox(
                "보스 선택 시 해당 디버프가 자동 연결됩니다. " +
                "수동 테스트는 자연 등장 조건을 검사하지 않으며 " +
                "원본 데이터와 실제 등장 설정은 바꾸지 않습니다. " +
                "설정은 새 전투부터 적용됩니다.",
                MessageType.Info);

            _advanced = EditorGUILayout.Foldout(
                _advanced,
                "AI 세부 설정",
                true);

            if (_advanced)
            {
                var risk =
                    serializedObject.FindProperty("_riskProfile");

                risk.enumValueIndex = EditorGUILayout.Popup(
                    "기본 성향",
                    risk.enumValueIndex,
                    new[]
                    {
                        "신중형",
                        "균형형",
                        "공격형"
                    });

                Field("_variety", "행동 다양성");
                Field("_repeatPenalty", "반복 행동 감점");
                Field("_counterCost", "카운터 보존 비용");
                Field("_counterCap", "평시 카운터 확률 상한");
                Field("_enemyCounterCount", "적 시작 카운터 횟수");
            }

            bool allowed =
                selected != null &&
                (selected.enabled ||
                 serializedObject
                     .FindProperty("_allowDisabledMonster").boolValue);

            Button(
                "선택한 몬스터로 새 전투 시작",
                Application.isPlaying && allowed,
                test.BeginTest);

            Button(
                "마지막 Seed를 고정 설정으로 복사",
                !string.IsNullOrEmpty(test.Report),
                () =>
                {
                    Undo.RecordObject(test, "Seed 재현 설정");
                    test.ReuseLastSeed();
                    EditorUtility.SetDirty(test);
                });

            Section(
                "2. 현재 상태",
                new Color(1f, 0.8f, 0.35f));

            EditorGUILayout.LabelField(
                $"{test.Turn}턴 · {PhaseName(test.Phase)}",
                EditorStyles.boldLabel);

            EditorGUILayout.HelpBox(
                "로직 테스트는 GameFlow, BattleUIBinder, " +
                "BattleInput, Canvas, 다른 AI 테스트를 끄고 실행하세요.",
                MessageType.Info);

            Section(
                "3. 빠른 테스트",
                new Color(0.45f, 0.85f, 0.5f));

            var action =
                serializedObject.FindProperty("_playerAction");

            int actionIndex = Math.Max(
                0,
                Math.Min(2, action.intValue - 1));

            action.intValue = EditorGUILayout.Popup(
                "플레이어 행동",
                actionIndex,
                new[]
                {
                    "공격",
                    "힐",
                    "카운터"
                }) + 1;

            EditorGUILayout.HelpBox(
                "빠른 실행은 강제 굴림 중이면 허용될 때까지 굴리고, 그 외에는 아직 굴리지 않았다면 " +
                "사용 가능한 주사위 하나를 굴린 뒤 스탑합니다. " +
                "결과에서 멈추며, 다음 턴은 별도 버튼으로 진행합니다.",
                MessageType.None);

            Button(
                "현재 턴 결과까지 한 번에 실행",
                Application.isPlaying &&
                test.HasBattle &&
                test.Phase != Team.BattlePhase.Resolving &&
                test.Phase != Team.BattlePhase.Ended,
                test.RunTurn);

            Button(
                "결과 확인 완료 · 다음 턴 / 전투 종료",
                Application.isPlaying &&
                test.Phase == Team.BattlePhase.Resolving,
                test.CompletePresentation);

            Section(
                "4. 단계별 테스트",
                new Color(0.65f, 0.65f, 1f));

            DrawPlayerSelection(test);

            Button(
                "사용 가능한 주사위 자동 선택·굴리기",
                Application.isPlaying && test.CanRoll,
                test.RollAvailable);

            Button(
                "선택한 플레이어 주사위 굴리기",
                Application.isPlaying && test.CanRoll,
                test.RollPlayer);

            Button(
                "스탑",
                Application.isPlaying && test.CanStop,
                test.StopPlayer);

            Button(
                "총합 공개 완료 · 행동 단계로",
                Application.isPlaying &&
                test.Phase == Team.BattlePhase.Revealing,
                test.CompletePresentation);

            Button(
                "선택한 행동 확정 · 전투 처리",
                Application.isPlaying && test.CanChoose,
                test.ChooseAction);

            Button(
                "테스트 종료",
                Application.isPlaying && test.HasBattle,
                test.EndTest);

            Section(
                "5. 테스트 기록",
                new Color(0.7f, 0.85f, 0.85f));

            _scroll = EditorGUILayout.BeginScrollView(
                _scroll,
                GUILayout.Height(230));

            EditorGUILayout.TextArea(
                test.Report ?? "",
                GUILayout.ExpandHeight(true));

            EditorGUILayout.EndScrollView();

            serializedObject.ApplyModifiedProperties();
        }

        private void EnsureDiceChoices(GameDatabase database)
        {
            var table = database?.dice;
            int count = table?.Rows.Count ?? 0;
            if (_playerDiceChoices != null && _cachedDiceTable == table && _diceCount == count) return;
            _cachedDiceTable = table;
            _diceCount = count;
            var player = new List<DiceData>();
            var enemy = new List<DiceData>();
            if (table != null)
            {
                foreach (DiceData row in table.Rows)
                {
                    if (row == null || !row.enabled || row.faces == null || row.faces.Length == 0 || row.perBattleLimit < 0) continue;
                    if (row.usableBy != UsableBy.Enemy) player.Add(row);
                    if (row.usableBy != UsableBy.Player && (row.effectType == DiceEffectType.None || row.effectType == DiceEffectType.Choose || row.effectType == DiceEffectType.Fate)) enemy.Add(row);
                }
            }
            _playerDiceChoices = player.ToArray();
            _enemyDiceChoices = enemy.ToArray();
            _playerDiceLabels = BuildDiceLabels(_playerDiceChoices);
            _enemyDiceLabels = BuildDiceLabels(_enemyDiceChoices);
        }

        private static string[] BuildDiceLabels(DiceData[] choices)
        {
            var labels = new string[choices.Length + 1];
            labels[0] = "선택하세요";
            for (int i = 0; i < choices.Length; i++) labels[i + 1] = $"{choices[i].name} ({choices[i].id})";
            return labels;
        }

        private void DrawDiceList(string propertyName, bool player)
        {
            var database = serializedObject.FindProperty("_database").objectReferenceValue as GameDatabase;
            EnsureDiceChoices(database);
            var choices = player ? _playerDiceChoices : _enemyDiceChoices;
            var labels = player ? _playerDiceLabels : _enemyDiceLabels;
            if (choices.Length == 0)
            {
                EditorGUILayout.HelpBox("데이터베이스의 사용 가능한 주사위를 확인하세요.", MessageType.Info);
                return;
            }
            var list = serializedObject.FindProperty(propertyName);
            int min = player ? Math.Max(1, database.config?.minDiceInInventory ?? 1) : 1;
            int max = database.config?.maxSlot ?? 5;
            list.arraySize = Math.Max(min, Math.Min(max, EditorGUILayout.IntField("주사위 개수", list.arraySize)));
            for (int i = 0; i < list.arraySize; i++)
            {
                var item = list.GetArrayElementAtIndex(i);
                int selected = -1;
                for (int d = 0; d < choices.Length; d++)
                    if (choices[d].id == item.stringValue) { selected = d; break; }
                int picked = EditorGUILayout.Popup($"주사위 {(char)('A' + i)}", selected + 1, labels) - 1;
                if (picked >= 0) item.stringValue = choices[picked].id;
            }
        }

        private void DrawPlayerSelection(EnemyBrainFlowTest test)
        {
            if (!test.HasBattle || test.PlayerSlotCount == 0)
            {
                EditorGUILayout.LabelField("굴릴 주사위", "전투 시작 후 이름으로 선택할 수 있습니다.");
                return;
            }
            var slot = serializedObject.FindProperty("_playerSlot");
            var labels = new string[test.PlayerSlotCount];
            for (int i = 0; i < labels.Length; i++) labels[i] = test.GetPlayerSlotLabel(i);
            int selected = Math.Max(0, Math.Min(labels.Length - 1, slot.intValue));
            slot.intValue = EditorGUILayout.Popup("굴릴 플레이어 주사위", selected, labels);
            var dice = test.GetPlayerSlot(slot.intValue);
            if (dice == null) return;
            var definition = dice.Definition;
            if (definition.Mode == DiceHero.GameSystem.Dice.DiceRollMode.Choose)
            {
                var chosen = serializedObject.FindProperty("_chosenValue");
                int index = Math.Max(0, definition.IndexOfFace(chosen.intValue));
                var values = new string[definition.FaceCount];
                for (int i = 0; i < values.Length; i++) values[i] = definition.GetFace(i).ToString();
                index = EditorGUILayout.Popup("선택할 눈금", index, values);
                chosen.intValue = definition.GetFace(index);
            }
            else
                EditorGUILayout.LabelField("굴림 방식", "주사위 눈금 구성에 따른 무작위 굴림");
        }

        private MonsterData DrawMonster()
        {
            var database = serializedObject
                .FindProperty("_database").objectReferenceValue
                as GameDatabase;

            EnsureChoices(database);

            if (_choices.Length == 0)
            {
                EditorGUILayout.HelpBox(
                    "Monster 테이블이 연결된 데이터베이스를 지정하세요.",
                    MessageType.Info);

                return null;
            }

            var id =
                serializedObject.FindProperty("_monsterId");

            int index = -1;

            for (int i = 0; i < _choices.Length; i++)
            {
                if (_choices[i]?.id == id.stringValue)
                {
                    index = i;
                    break;
                }
            }

            int picked = EditorGUILayout.Popup(
                "전투 대상",
                index + 1,
                _labels) - 1;

            if (picked < 0)
                return null;

            MonsterData monster = _choices[picked];

            if (monster == null)
                return null;

            id.stringValue = monster.id;

            EditorGUILayout.LabelField(
                "선택 ID",
                monster.id);

            BossDebuffData debuff = null;

            if (monster.tier == MonsterTier.Boss &&
                database.bossDebuffs != null)
            {
                foreach (BossDebuffData row in database.bossDebuffs.Rows)
                {
                    if (row == null || row.bossId != monster.id)
                        continue;

                    debuff = row;

                    if (row.enabled)
                        break;
                }
            }

            string text =
                "디버프: " + BossDebuffController.GetStatus(debuff);

            if (debuff != null)
            {
                text +=
                    $"\n{debuff.debuffType} / 수치 {debuff.param}" +
                    $"\n{debuff.desc}";
            }

            if (!monster.enabled)
            {
                text +=
                    "\n비활성 몬스터입니다. " +
                    "아래 테스트 허용 옵션으로만 실행할 수 있습니다.";
            }

            EditorGUILayout.HelpBox(text, MessageType.Info);

            return monster;
        }

        private void EnsureChoices(GameDatabase database)
        {
            int count = database?.monsters?.Rows.Count ?? 0;

            if (_choices != null &&
                _cachedDatabase == database &&
                _choices.Length == count)
            {
                return;
            }

            _cachedDatabase = database;
            _choices = new MonsterData[count];
            _labels = new string[count + 1];
            _labels[0] = "선택하세요";

            for (int i = 0; i < count; i++)
            {
                MonsterData row = database.monsters.Rows[i];
                _choices[i] = row;

                string tier =
                    row?.tier == MonsterTier.Boss
                        ? "최종 보스"
                        : row?.tier == MonsterTier.MidBoss
                            ? "중간보스"
                            : "일반";

                _labels[i + 1] = row == null
                    ? "빈 데이터"
                    : $"[{tier}] {row.name} ({row.id})" +
                      (row.enabled ? "" : " · 비활성");
            }
        }

        public override bool RequiresConstantRepaint() =>
            Application.isPlaying;

        private void Field(string name, string label)
        {
            EditorGUILayout.PropertyField(
                serializedObject.FindProperty(name),
                new GUIContent(label),
                true);
        }

        private void Button(
            string label,
            bool enabled,
            Action action)
        {
            using (new EditorGUI.DisabledScope(!enabled))
            {
                if (!GUILayout.Button(
                    label,
                    GUILayout.Height(29)))
                {
                    return;
                }

                serializedObject.ApplyModifiedProperties();
                action();
                serializedObject.Update();
            }
        }

        private static void Section(
            string title,
            Color color)
        {
            EditorGUILayout.Space(9);

            Rect rect =
                EditorGUILayout.GetControlRect(false, 25);

            EditorGUI.DrawRect(
                rect,
                new Color(color.r, color.g, color.b, 0.2f));

            EditorGUI.LabelField(
                rect,
                title,
                EditorStyles.boldLabel);
        }

        private static string PhaseName(
            Team.BattlePhase phase) => phase switch
            {
                Team.BattlePhase.Rolling => "굴리기·스탑",
                Team.BattlePhase.Revealing => "총합 공개 대기",
                Team.BattlePhase.ChoosingAction => "행동 선택",
                Team.BattlePhase.Resolving => "전투 결과 · 다음 턴 대기",
                Team.BattlePhase.Ended => "전투 종료",
                _ => "시작 전"
            };
    }
}