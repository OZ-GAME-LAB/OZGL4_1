using System;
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

        public override void OnInspectorGUI()
        {
            EnemyAIIntegrationTest test = (EnemyAIIntegrationTest)target;
            serializedObject.Update();
            EditorGUILayout.LabelField("적 AI · 실제 전투 통합 테스트", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox($"{test.turnNumber}턴 · {test.phaseText}\nHP : {test.hpText}\n카운터 : {test.counterText}\n적 총합 {test.currentSum} · 주사위 사용 {test.usedCount} / 남음 {test.remainingCount}", MessageType.Info);

            Header("1. 새 전투 설정", new Color(0.6f, 0.65f, 0.75f));
            _settings = EditorGUILayout.Foldout(_settings, "시작 설정 펼치기", true);
            if (_settings)
            {
                Int("_targetNumber", "목표 숫자");
                Int("_initialSum", "적 시작 총합");
                EditorGUILayout.LabelField("플레이어 시작 상태", EditorStyles.boldLabel);
                Int("_playerHp", "시작 HP"); Int("_playerMaxHp", "최대 HP");
                Int("_playerAttackPower", "공격력"); Int("_playerCounterCount", "카운터 횟수");
                EditorGUILayout.LabelField("적 시작 상태", EditorStyles.boldLabel);
                Int("_enemyHp", "시작 HP"); Int("_enemyMaxHp", "최대 HP");
                Int("_enemyAttackPower", "공격력"); Int("_remainingCounterCount", "카운터 횟수");
                _dice = EditorGUILayout.Foldout(_dice, "적 보유 주사위", true);
                if (_dice) DrawDice();
                _advanced = EditorGUILayout.Foldout(_advanced, "판단 기준·배율·고정 눈금", true);
                if (_advanced)
                {
                    Ratio("_healHpRatio", "힐·저체력 기준 (%)");
                    Ratio("_counterSumRatio", "카운터 상대 총합 (%)");
                    Float("_playerBlackjackMultiplier", "플레이어 블랙잭 배율");
                    Float("_enemyBlackjackMultiplier", "적 블랙잭 배율");
                    Toggle("_useFixedFaceIndex", "고정 눈금 사용");
                    Int("_fixedFaceIndex", "고정 눈금 인덱스");
                }
                EditorGUILayout.HelpBox("시작 HP·공격력·카운터·목표·주사위·배율 변경 후에는 새 전투를 초기화하세요. 다음 턴에는 실제 HP와 카운터가 유지됩니다.", MessageType.None);
            }
            Button("새 전투 초기화 · HP와 카운터 복구", true, test.InitializeTest);

            Header("2. 적 굴리기·스탑", new Color(0.3f, 0.65f, 1f));
            SerializedProperty profile = serializedObject.FindProperty("_riskProfile");
            profile.enumValueIndex = EditorGUILayout.Popup("기본 성향", profile.enumValueIndex, new[] { "신중형", "균형형", "공격형" });
            Toggle("_aggressiveWhenLowHp", "저체력 시 공격형 전환");
            Button("판단만 확인", test.canRoll, test.EvaluateRoll);
            Button("굴리기 또는 스탑 한 단계 실행", test.canRoll, test.ExecuteRollStep);

            Header("3. 양쪽 스탑 · 행동 확정", new Color(1f, 0.65f, 0.25f));
            using (new EditorGUI.DisabledScope(!test.canReveal))
            {
                Toggle("_playerStopped", "플레이어 스탑 완료");
                Int("_playerSum", "플레이어 최종 총합");
                SerializedProperty action = serializedObject.FindProperty("_playerAction");
                action.enumValueIndex = EditorGUILayout.Popup("플레이어 선택 행동", action.enumValueIndex, new[] { "행동 없음 · 버스트", "공격", "힐", "카운터" });
            }
            Button("총합 공개 · 양쪽 행동 확정", test.canReveal, test.RevealAndChooseAction);

            Header("4. 선공·후공 실제 처리", new Color(0.8f, 0.55f, 1f));
            EditorGUILayout.LabelField("낮은 총합 선공 · 동점이면 플레이어 선공", EditorStyles.wordWrappedMiniLabel);
            Button("전투 처리 · HP 변경 및 카운터 차감", test.canResolve, test.ResolveCombat);

            Header("5. 다음 턴", new Color(0.35f, 0.8f, 0.5f));
            Button("다음 턴 · HP와 카운터 유지", test.canBeginNextTurn, test.BeginNextTurn);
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
                int size = EditorGUILayout.IntField("눈금 개수", faces.arraySize);
                if (size != faces.arraySize) faces.arraySize = Mathf.Max(1, size);
                for (int j = 0; j < faces.arraySize; j++)
                {
                    SerializedProperty face = faces.GetArrayElementAtIndex(j);
                    face.intValue = EditorGUILayout.IntField($"눈금 {j + 1}", face.intValue);
                }
            }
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
