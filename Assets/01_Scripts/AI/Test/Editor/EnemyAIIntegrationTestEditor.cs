using System;
using System.Collections.Generic;
using Data;
using UnityEditor;
using UnityEngine;

namespace AI
{
    [CustomEditor(typeof(EnemyAIIntegrationTest))]
    public class EnemyAIIntegrationTestEditor : Editor
    {
        private bool _settings = true;
        private bool _dice;
        private bool _advanced;
        private bool _loadedData = true;
        private bool _actionSettings = true;

        public override void OnInspectorGUI()
        {
            EnemyAIIntegrationTest test = (EnemyAIIntegrationTest)target;
            serializedObject.Update();
            EditorGUILayout.LabelField("GameData 연결 · AI 독립 전투 테스트", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox($"{test.turnNumber}턴 · {test.phaseText}\nHP : {test.hpText}\n카운터 : {test.counterText}\n적 원본 합계 {test.rawTotal} / 판정 총합 {test.currentSum}\n주사위 사용 {test.usedCount} / 남음 {test.remainingCount} · 콤보 {test.comboCount}회\n적 행동 이력 : {test.actionHistoryText}", MessageType.Info);
            if (test.isInitialized)
            {
                _loadedData = EditorGUILayout.Foldout(_loadedData, "현재 전투에 적용된 데이터", true);
                if (_loadedData) EditorGUILayout.HelpBox(test.dataSummary, MessageType.None);
            }

            Header("1. 새 전투 설정", new Color(0.6f, 0.65f, 0.75f));
            _settings = EditorGUILayout.Foldout(_settings, "시작 설정 펼치기", true);
            if (_settings)
            {
                Toggle("_useGameData", "GameData에서 적 불러오기");
                bool useData = serializedObject.FindProperty("_useGameData").boolValue;
                if (useData) DrawGameDataSettings();
                else Int("_targetNumber", "목표 숫자");
                Int("_initialSum", "적 시작 원본 합계");
                Int("_initialComboCount", "시작 연속 블랙잭 횟수");
                EditorGUILayout.LabelField("플레이어 시작 상태", EditorStyles.boldLabel);
                Int("_playerHp", "시작 HP"); Int("_playerMaxHp", "최대 HP");
                Int("_playerAttackPower", "공격력"); Int("_playerCounterCount", "카운터 횟수");
                Toggle("_playerCounterBanned", "플레이어 카운터 금지");
                EditorGUILayout.LabelField(useData ? "적 전투 자원 · 시트에 없는 테스트 설정" : "적 시작 상태", EditorStyles.boldLabel);
                if (!useData)
                {
                    Int("_enemyHp", "시작 HP"); Int("_enemyMaxHp", "최대 HP");
                    Int("_enemyAttackPower", "공격력");
                }
                Int("_remainingCounterCount", "적 카운터 횟수");
                Toggle("_enemyCounterBanned", "적 카운터 금지");
                if (!useData)
                {
                    _dice = EditorGUILayout.Foldout(_dice, "수동 주사위 설정", true);
                    if (_dice) DrawDice();
                }
                _advanced = EditorGUILayout.Foldout(_advanced, "판단 기준·배율·고정 눈금", true);
                if (_advanced)
                {
                    if (!useData) Ratio("_healHpRatio", "굴리기 저체력 기준 (%)");
                    else EditorGUILayout.LabelField("굴리기 저체력 기준은 GameData.Config에서 가져옵니다. 행동 힐 선택의 제한 조건은 아닙니다.", EditorStyles.wordWrappedMiniLabel);
                    Toggle("_useFixedFaceIndex", "고정 눈금 사용");
                    Int("_fixedFaceIndex", "고정 눈금 인덱스");
                    Toggle("_useFixedActionSeed", "행동 난수 시드 고정");
                    Int("_actionSeed", "행동 난수 시드");
                    EditorGUILayout.LabelField("시드 설정을 바꾸면 새 전투를 초기화하세요.", EditorStyles.wordWrappedMiniLabel);
                }
                EditorGUILayout.HelpBox("시작 설정과 데이터 소스를 바꾸면 새 전투를 초기화하세요. 주사위 추첨은 전투 시작 때 한 번만 하며 다음 턴에는 유지됩니다. 고정 인덱스는 무작위 주사위에만 적용됩니다.", MessageType.None);
            }
            Button("새 전투 초기화 · HP와 카운터 복구", true, test.InitializeTest);

            Header("2. 적 굴리기·스탑", new Color(0.3f, 0.65f, 1f));
            SerializedProperty profile = serializedObject.FindProperty("_riskProfile");
            profile.enumValueIndex = EditorGUILayout.Popup("기본 성향", profile.enumValueIndex, new[] { "신중형", "균형형", "공격형" });
            Toggle("_aggressiveWhenLowHp", "저체력 시 공격형 전환");
            Button("판단만 확인", test.canRoll, test.EvaluateRoll);
            Button("굴리기 또는 스탑 한 단계 실행", test.canRoll, test.ExecuteRollStep);

            Header("3. 양쪽 스탑 · 행동 확정", new Color(1f, 0.65f, 0.25f));
            _actionSettings = EditorGUILayout.Foldout(_actionSettings, "상황별 행동 AI 설정", true);
            if (_actionSettings)
            {
                Ratio("_actionVariety", "행동 다양성 (%)");
                Float("_actionRepeatPenalty", "같은 행동 반복 감점");
                Float("_counterUseCost", "카운터 보존 비용");
                Ratio("_counterChanceCap", "평시 카운터 확률 상한 (%)");
                EditorGUILayout.HelpBox("다양성 0%는 최고 점수 행동만 선택합니다(확률 상한 미적용). 다양성을 사용하면 평시 카운터 상한을 적용합니다. 상대 공격이 현재 적 HP의 65% 이상이면 생존을 위해 상한을 해제합니다. 힐은 30% 제한 없이 실제 회복량으로 평가합니다.", MessageType.None);
            }
            using (new EditorGUI.DisabledScope(!test.canReveal))
            {
                Toggle("_playerStopped", "플레이어 스탑 완료");
                Int("_playerSum", "플레이어 원본 합계");
                SerializedProperty action = serializedObject.FindProperty("_playerAction");
                action.enumValueIndex = EditorGUILayout.Popup("플레이어 선택 행동", action.enumValueIndex, new[] { "행동 없음 · 버스트", "공격", "힐", "카운터" });
            }
            EditorGUILayout.LabelField("플레이어 선택 행동은 실제 전투 처리용입니다. AI 평가에는 전달되지 않습니다.", EditorStyles.wordWrappedMiniLabel);
            Button("행동 확률만 확인 · 난수와 이력 유지", test.canReveal, test.EvaluateAction);
            Button("총합 공개 · 양쪽 행동 확정", test.canReveal, test.RevealAndChooseAction);
            EditorGUILayout.LabelField("행동 미선택과 불가능한 카운터는 전투 처리에서 공격으로 보정됩니다.", EditorStyles.wordWrappedMiniLabel);

            Header("4. 선공·후공 실제 처리", new Color(0.8f, 0.55f, 1f));
            EditorGUILayout.LabelField("낮은 총합 선공 · 동점이면 플레이어 선공", EditorStyles.wordWrappedMiniLabel);
            Button("전투 처리 · HP 변경 및 카운터 차감", test.canResolve, test.ResolveCombat);

            Header("5. 다음 턴", new Color(0.35f, 0.8f, 0.5f));
            Button("다음 턴 · HP·카운터·콤보 유지", test.canBeginNextTurn, test.BeginNextTurn);
            EditorGUILayout.LabelField("마지막 결과", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(test.report, MessageType.None);
            serializedObject.ApplyModifiedProperties();
        }

        private void DrawDice()
        {
            SerializedProperty list = serializedObject.FindProperty("_diceList");
            int count = EditorGUILayout.IntField("보유 개수", list.arraySize);
            if (count != list.arraySize) list.arraySize = Mathf.Clamp(count, 1, 5);
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty dice = list.GetArrayElementAtIndex(i);
                SerializedProperty name = dice.FindPropertyRelative("name");
                SerializedProperty faces = dice.FindPropertyRelative("faces");
                dice.isExpanded = EditorGUILayout.Foldout(dice.isExpanded, $"{i + 1}. {name.stringValue}", true);
                if (!dice.isExpanded) continue;
                name.stringValue = EditorGUILayout.TextField("이름", name.stringValue);
                SerializedProperty choose = dice.FindPropertyRelative("canChooseValue");
                choose.boolValue = EditorGUILayout.Toggle("값 선택형", choose.boolValue);
                SerializedProperty limit = dice.FindPropertyRelative("perBattleLimit");
                limit.intValue = EditorGUILayout.IntField("전투당 제한 · 0 무제한", limit.intValue);
                int size = EditorGUILayout.IntField("눈금 개수", faces.arraySize);
                if (size != faces.arraySize) faces.arraySize = Mathf.Max(1, size);
                for (int j = 0; j < faces.arraySize; j++)
                {
                    SerializedProperty face = faces.GetArrayElementAtIndex(j);
                    face.intValue = EditorGUILayout.IntField($"눈금 {j + 1}", face.intValue);
                }
            }
        }

        private void DrawGameDataSettings()
        {
            SerializedProperty database = serializedObject.FindProperty("_database");
            database.objectReferenceValue = EditorGUILayout.ObjectField("게임 데이터", database.objectReferenceValue, typeof(GameDatabase), false);
            GameDatabase db = database.objectReferenceValue as GameDatabase;
            SerializedProperty monsterId = serializedObject.FindProperty("_monsterId");
            if (db != null && db.monsters != null)
            {
                List<string> ids = new List<string>();
                List<string> labels = new List<string> { "몬스터 선택" };
                int selected = 0;
                foreach (MonsterData monster in db.monsters.Rows)
                {
                    if (monster == null || !monster.enabled) continue;
                    ids.Add(monster.id);
                    labels.Add($"{monster.name} [{monster.id}]");
                    if (monster.id == monsterId.stringValue) selected = ids.Count;
                }
                int next = EditorGUILayout.Popup("몬스터 목록", selected, labels.ToArray());
                if (next > 0 && next != selected) monsterId.stringValue = ids[next - 1];
            }
            monsterId.stringValue = EditorGUILayout.TextField("몬스터 ID", monsterId.stringValue);
            Int("_loop", "현재 루프 · 1부터");
            SerializedProperty phase = serializedObject.FindProperty("_loopPhase");
            phase.enumValueIndex = EditorGUILayout.Popup("진행 단계", phase.enumValueIndex, new[] { "시작", "중간 보스 이후", "최종 보스 이후" });
            Toggle("_applyLoopScaling", "루프 강화 배율 적용");
            Toggle("_useTestDiceIds", "테스트용 주사위 ID 지정");
            if (serializedObject.FindProperty("_useTestDiceIds").boolValue)
            {
                SerializedProperty list = serializedObject.FindProperty("_testDiceIds");
                int count = EditorGUILayout.IntField("주사위 ID 개수", list.arraySize);
                if (count != list.arraySize) list.arraySize = Mathf.Clamp(count, 1, 5);
                for (int i = 0; i < list.arraySize; i++)
                {
                    SerializedProperty id = list.GetArrayElementAtIndex(i);
                    id.stringValue = EditorGUILayout.TextField($"주사위 {i + 1} ID", id.stringValue);
                }
                EditorGUILayout.HelpBox("몬스터 HP·공격력은 데이터에서 읽고, 주사위 구성만 지정한 ID로 테스트합니다. 데이터 에셋은 변경하지 않습니다.", MessageType.None);
            }
            else EditorGUILayout.HelpBox("몬스터 DiceIds가 있으면 고정 목록, 비어 있으면 EnemyDiceRate로 추첨합니다.", MessageType.None);
        }

        private void Int(string name, string label)
        {
            SerializedProperty p = serializedObject.FindProperty(name);
            p.intValue = EditorGUILayout.IntField(label, p.intValue);
        }

        private void Float(string name, string label)
        {
            SerializedProperty p = serializedObject.FindProperty(name);
            p.floatValue = EditorGUILayout.FloatField(label, p.floatValue);
        }

        private void Ratio(string name, string label)
        {
            SerializedProperty p = serializedObject.FindProperty(name);
            EditorGUI.BeginChangeCheck();
            float value = EditorGUILayout.Slider(label, p.floatValue * 100f, 0f, 100f);
            if (EditorGUI.EndChangeCheck()) p.floatValue = value / 100f;
        }

        private void Toggle(string name, string label)
        {
            SerializedProperty p = serializedObject.FindProperty(name);
            p.boolValue = EditorGUILayout.Toggle(label, p.boolValue);
        }

        private void Button(string label, bool enabled, Action action)
        {
            using (new EditorGUI.DisabledScope(!enabled))
            {
                if (!GUILayout.Button(label, GUILayout.Height(30))) return;
                serializedObject.ApplyModifiedProperties();
                action();
                serializedObject.Update();
                GUI.FocusControl(null);
                Repaint();
            }
        }

        private void Header(string title, Color color)
        {
            EditorGUILayout.Space(9);
            Rect rect = EditorGUILayout.GetControlRect(false, 27);
            EditorGUI.DrawRect(rect, new Color(color.r, color.g, color.b, 0.18f));
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, 4, rect.height), color);
            EditorGUI.LabelField(new Rect(rect.x + 9, rect.y + 4, rect.width - 12, rect.height), title, EditorStyles.boldLabel);
        }
    }
}
