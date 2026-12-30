using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DiceHero.UI.EditorTools
{
    /// <summary>
    /// 글꼴 고르기 창 (Tools → UI → 글꼴 고르기). 지금 열어 둔 프리팹(없으면 씬)의 글자를 모두 보여 주고,
    /// 하나씩 또는 여러 개를 골라 [일반] [굵게] [기존] 글꼴로 바꾼다.
    ///  - 크기는 글꼴에 맞는 배수로 같이 바뀐다: 기존 14 / 28 / 42 ↔ 모나12 12 / 24 / 36
    ///  - 모나12로 바꾸면 TMP의 Bold(가짜 굵게)를 끈다. 굵은 글자는 굵은 글꼴을 따로 쓰기 때문이다
    ///  - Ctrl+Z로 되돌릴 수 있고, 프리팹을 저장해야 실제로 반영된다
    /// 추천은 참고용이다: 읽는 설명 = 일반, 이름·숫자·버튼 = 굵게, 큰 영어·숫자 = 기존 글꼴도 어울림.
    /// 작성자: RMS
    /// </summary>
    public sealed class FontPickerWindow : EditorWindow
    {
        private const string RegularName = "Mona12_Regular", BoldName = "Mona12_Bold", LegacyName = "PixelKkwakchan13";
        private const float MonaUnit = 12f, LegacyUnit = 14f;

        private enum Pick { Regular, Bold, Legacy }

        private TMP_FontAsset _regular, _bold, _legacy;
        private bool _legacyOnly;
        private Vector2 _scroll;
        private readonly List<TMP_Text> _texts = new List<TMP_Text>();

        [MenuItem("Tools/UI/글꼴 고르기")]
        private static void Open() => GetWindow<FontPickerWindow>("글꼴 고르기").minSize = new Vector2(560f, 320f);

        private void OnEnable()
        {
            _regular = FindFont(RegularName);
            _bold = FindFont(BoldName);
            _legacy = FindFont(LegacyName);
            Selection.selectionChanged += Repaint;
        }

        private void OnDisable() => Selection.selectionChanged -= Repaint;

        private void OnHierarchyChange() => Repaint();

        private static TMP_FontAsset FindFont(string name)
        {
            foreach (string guid in AssetDatabase.FindAssets(name + " t:TMP_FontAsset"))
            {
                var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (font != null && font.name == name) return font;
            }
            return null;
        }

        private void OnGUI()
        {
            _regular = (TMP_FontAsset)EditorGUILayout.ObjectField("모나12 일반", _regular, typeof(TMP_FontAsset), false);
            _bold = (TMP_FontAsset)EditorGUILayout.ObjectField("모나12 굵게", _bold, typeof(TMP_FontAsset), false);
            _legacy = (TMP_FontAsset)EditorGUILayout.ObjectField("기존 (픽셀꽉찬체13)", _legacy, typeof(TMP_FontAsset), false);
            if (_regular == null || _bold == null || _legacy == null)
            {
                EditorGUILayout.HelpBox("글꼴 세 개를 모두 연결해 주세요.", MessageType.Warning);
                return;
            }

            CollectTexts(out string where);
            int left = 0;
            foreach (TMP_Text text in _texts) if (text.font != _regular && text.font != _bold) left++;

            EditorGUILayout.Space();
            EditorGUILayout.LabelField(where, $"글자 {_texts.Count}개, 기존 글꼴 {left}개", EditorStyles.boldLabel);
            _legacyOnly = EditorGUILayout.ToggleLeft("기존 글꼴인 것만 보기", _legacyOnly);

            DrawSelectionButtons();
            EditorGUILayout.Space();

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (TMP_Text text in _texts)
            {
                if (_legacyOnly && (text.font == _regular || text.font == _bold)) continue;
                DrawRow(text);
            }
            EditorGUILayout.EndScrollView();
        }

        // Hierarchy에서 여러 개를 골라 한 번에 바꾸기
        private void DrawSelectionButtons()
        {
            var picked = new List<TMP_Text>();
            foreach (GameObject go in Selection.gameObjects)
                if (go.TryGetComponent(out TMP_Text text) && _texts.Contains(text)) picked.Add(text);

            using (new EditorGUI.DisabledScope(picked.Count == 0))
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField($"선택한 {picked.Count}개를", GUILayout.Width(100f));
                if (GUILayout.Button("일반")) Apply(picked, Pick.Regular);
                if (GUILayout.Button("굵게")) Apply(picked, Pick.Bold);
                if (GUILayout.Button("기존")) Apply(picked, Pick.Legacy);
            }
        }

        private void DrawRow(TMP_Text text)
        {
            bool selected = Selection.Contains(text.gameObject);
            using (new EditorGUILayout.HorizontalScope(selected ? EditorStyles.helpBox : GUIStyle.none))
            {
                string parent = text.transform.parent != null ? text.transform.parent.name + "/" : "";
                string sample = (text.text ?? "").Replace("\n", " ");
                if (sample.Length > 18) sample = sample.Substring(0, 18) + "…";

                // 누르면 그 글자를 선택해서 씬 뷰에서 바로 볼 수 있다 (Ctrl을 누르면 여러 개)
                if (GUILayout.Button(new GUIContent(parent + text.name, "누르면 이 글자를 선택합니다"), EditorStyles.label, GUILayout.MinWidth(150f)))
                    Select(text.gameObject);
                GUILayout.Label(sample, GUILayout.Width(130f));
                GUILayout.Label($"{text.fontSize:0.#}", GUILayout.Width(28f));
                GUILayout.Label(Recommend(text), EditorStyles.miniLabel, GUILayout.Width(62f));

                DrawPick(text, Pick.Regular, "일반", text.font == _regular);
                DrawPick(text, Pick.Bold, "굵게", text.font == _bold);
                DrawPick(text, Pick.Legacy, "기존", text.font == _legacy);
            }
        }

        private void DrawPick(TMP_Text text, Pick pick, string label, bool on)
        {
            bool now = GUILayout.Toggle(on, label, EditorStyles.miniButton, GUILayout.Width(44f));
            if (now && !on) Apply(new List<TMP_Text> { text }, pick);
        }

        private static void Select(GameObject go)
        {
            if (Event.current.control || Event.current.command)
            {
                var list = new List<Object>(Selection.objects);
                if (!list.Remove(go)) list.Add(go);
                Selection.objects = list.ToArray();
                return;
            }
            Selection.activeGameObject = go;
            EditorGUIUtility.PingObject(go);
        }

        // ================= 바꾸기 =================

        private void Apply(List<TMP_Text> texts, Pick pick)
        {
            TMP_FontAsset font = pick == Pick.Regular ? _regular : pick == Pick.Bold ? _bold : _legacy;
            float unit = pick == Pick.Legacy ? LegacyUnit : MonaUnit;

            Undo.SetCurrentGroupName("글꼴 바꾸기");
            foreach (TMP_Text text in texts)
            {
                bool wasMona = text.font == _regular || text.font == _bold;
                int step = Mathf.Max(1, Mathf.RoundToInt(text.fontSize / (wasMona ? MonaUnit : LegacyUnit)));

                Undo.RecordObject(text, "글꼴 바꾸기");
                text.font = font;
                text.fontSize = step * unit;
                if (pick != Pick.Legacy) text.fontStyle &= ~FontStyles.Bold;
                EditorUtility.SetDirty(text);
                PrefabUtility.RecordPrefabInstancePropertyModifications(text);
                EditorSceneManager.MarkSceneDirty(text.gameObject.scene);
            }
            SceneView.RepaintAll();
        }

        // ================= 목록 =================

        // 다른 프리팹에서 온 글자는 뺀다 (여기서 바꾸면 오버라이드가 생긴다. 그 프리팹을 직접 열어서 바꿀 것)
        private void CollectTexts(out string where)
        {
            _texts.Clear();
            PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null)
            {
                where = "프리팹: " + stage.prefabContentsRoot.name;
                AddFrom(stage.prefabContentsRoot);
                return;
            }

            Scene scene = SceneManager.GetActiveScene();
            where = "씬: " + scene.name;
            if (!scene.isLoaded) return;
            foreach (GameObject root in scene.GetRootGameObjects()) AddFrom(root);
        }

        private void AddFrom(GameObject root)
        {
            foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(true))
                if (!PrefabUtility.IsPartOfPrefabInstance(text)) _texts.Add(text);
        }

        private static string Recommend(TMP_Text text)
        {
            string n = text.name;
            if (n.Contains("Desc") || n.Contains("Message") || n.Contains("Confirm_Text") || n.Contains("Chat")
                || n.Contains("Debuff") || n.Contains("Hint") || (n == "Label" && InTooltip(text.transform))) return "추천: 일반";
            bool big = text.fontSize >= 24f;
            if ((big && !HasKorean(text.text)) || n.Contains("Combo_Text") || n.Contains("Loop_Text") || n.Contains("Turn_Text")) return "굵게/기존";
            return "추천: 굵게";
        }

        private static bool InTooltip(Transform t)
        {
            for (; t != null; t = t.parent) if (t.name.Contains("Tooltip")) return true;
            return false;
        }

        private static bool HasKorean(string s)
        {
            if (s == null) return false;
            foreach (char c in s) if (c >= '가' && c <= '힣') return true;
            return false;
        }
    }
}
