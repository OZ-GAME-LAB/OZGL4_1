using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Data.EditorTools
{
    /// <summary>
    /// 밸런스 시뮬레이터 창. Tools → Data → Balance Simulator.
    /// 수치를 바꿔 가며 [실행]하면 확률 옆에 직전 결과와의 차이(%p)가 나온다. 마음에 드는 값은 구글 시트에 직접 옮길 것.
    /// </summary>
    public sealed class BalanceSimulatorWindow : EditorWindow
    {
        private static readonly (string title, float width)[] LoopColumns =
        {
            ("루프", 36), ("도달", 90), ("클리어", 90), ("깬 판의 평균 성장", 360),
        };

        private static readonly (string title, float width)[] BattleColumns =
        {
            ("루프", 36), ("전투", 76), ("몬스터", 150), ("적 HP/공", 66), ("목표", 34), ("전투 수", 50), ("시작 HP", 66),
            ("내 공격력", 58), ("주사위", 44), ("승률", 92), ("여기서 사망", 70), ("평균 턴", 50), ("HP 손실", 52),
            ("블랙잭", 46), ("버스트", 46), ("비고", 130),
        };

        private static readonly string[] SkillNames = { "단순 (적 행동을 신경 쓰지 않음)", "능숙 (적 카운터를 피하고 틈날 때 회복)" };

        private readonly BalanceSettings _settings = new BalanceSettings();
        private GameDatabase _db;
        private BalanceResult _result, _previous;
        private string _summary = "";
        private Vector2 _scroll;

        [MenuItem("Tools/Data/Balance Simulator", priority = 40)]
        private static void Open() => GetWindow<BalanceSimulatorWindow>("밸런스 시뮬레이터").minSize = new Vector2(1180, 560);

        private void OnEnable()
        {
            string guid = AssetDatabase.FindAssets("t:" + nameof(GameDatabase)).FirstOrDefault();
            if (guid != null) _db = AssetDatabase.LoadAssetAtPath<GameDatabase>(AssetDatabase.GUIDToAssetPath(guid));
            LoadSheetValues();
        }

        private bool HasData => _db != null && _db.config != null && _db.monsters != null;

        private void LoadSheetValues()
        {
            if (!HasData) return;
            _settings.LoopHpStep = _db.config.loopHpStep;
            _settings.LoopAtkStepNormal = _db.config.loopAtkStepNormal;
            _settings.LoopAtkStepMidBoss = _db.config.loopAtkStepMidBoss;
            _settings.LoopAtkStepBoss = _db.config.loopAtkStepBoss;
            _settings.Monsters = _db.monsters.Rows.Where(m => m.enabled)
                .Select(m => new MonsterStat { Id = m.id, Name = m.name, Hp = m.hp, Atk = m.atk }).ToList();
        }

        private void OnGUI()
        {
            if (!HasData)
            {
                EditorGUILayout.HelpBox("데이터가 없습니다. Tools → Data → Import All을 먼저 실행한 뒤 창을 다시 여세요.", MessageType.Warning);
                return;
            }

            EditorGUILayout.HelpBox("맵 → 전투 → 보상 → 상점을 이어서 자동으로 플레이합니다. 확률은 그 자체보다 수정 전후를 비교해서 보세요.\n" +
                                    "여기서 바꾼 수치는 시뮬레이션에만 쓰이고 시트와 에셋은 바뀌지 않습니다.", MessageType.Info);
            DrawSettings();
            DrawButtons();
            if (_result != null) DrawResult();
        }

        // ───────────────────────── 설정 ─────────────────────────

        private void DrawSettings()
        {
            _settings.Skill = (PlayerSkill)EditorGUILayout.Popup("플레이어", (int)_settings.Skill, SkillNames);
            _settings.CarryHp = EditorGUILayout.Toggle(new GUIContent("HP 이어지기",
                "켜면 루프 안에서 HP가 이어지고 루프가 끝날 때 가득 회복합니다.\n끄면 매 전투 HP를 가득 채우고 져도 계속 진행합니다 (전투 하나씩의 난이도를 볼 때)."), _settings.CarryHp);
            _settings.MaxLoop = EditorGUILayout.IntSlider("몇 루프까지", _settings.MaxLoop, 1, 10);
            _settings.Runs = EditorGUILayout.IntSlider("판 수", _settings.Runs, 100, 5000);
            _settings.Seed = EditorGUILayout.IntField("시드 (같으면 같은 결과)", _settings.Seed);

            EditorGUILayout.Space(4);
            bool usesLoopTable = _db.loopScaling != null && _db.loopScaling.Rows.Count > 0;
            if (usesLoopTable)
                EditorGUILayout.HelpBox("LoopScaling 탭을 사용합니다. 루프별 수치는 시트에서 수정하고 다시 임포트하세요.", MessageType.Info);
            using (new EditorGUI.DisabledScope(usesLoopTable))
            {
                _settings.LoopHpStep = Mathf.Max(0f, EditorGUILayout.FloatField("루프마다 적 HP 배율 +", _settings.LoopHpStep));
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PrefixLabel("루프마다 적 공격력 +");
                    _settings.LoopAtkStepNormal = StepField("일반", _settings.LoopAtkStepNormal);
                    _settings.LoopAtkStepMidBoss = StepField("중간 보스", _settings.LoopAtkStepMidBoss);
                    _settings.LoopAtkStepBoss = StepField("최종 보스", _settings.LoopAtkStepBoss);
                }
            }
            foreach (MonsterStat m in _settings.Monsters)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PrefixLabel(m.Name);
                    GUILayout.Label("HP", GUILayout.Width(22));
                    m.Hp = Mathf.Max(1, EditorGUILayout.IntField(m.Hp, GUILayout.Width(60)));
                    GUILayout.Label("공격력", GUILayout.Width(40));
                    m.Atk = Mathf.Max(0, EditorGUILayout.IntField(m.Atk, GUILayout.Width(60)));
                }
            }
        }

        private static int StepField(string label, int value)
        {
            GUILayout.Label(label, GUILayout.Width(56));
            return Mathf.Max(0, EditorGUILayout.IntField(value, GUILayout.Width(60)));
        }

        private void DrawButtons()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                // 플레이 중에는 전투 이벤트가 실제 화면으로도 나가므로 막는다
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                    if (GUILayout.Button("실행", GUILayout.Height(26))) Simulate();
                if (GUILayout.Button("시트 값으로 되돌리기", GUILayout.Height(26), GUILayout.Width(150)))
                {
                    GUI.FocusControl(null);   // 입력 중인 칸에 예전 값이 남지 않게
                    LoadSheetValues();
                }
                using (new EditorGUI.DisabledScope(_result == null))
                    if (GUILayout.Button("표 복사 (시트 붙여넣기용)", GUILayout.Height(26), GUILayout.Width(170)))
                        EditorGUIUtility.systemCopyBuffer = ToText();
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                EditorGUILayout.HelpBox("플레이를 멈춘 뒤 실행할 수 있습니다.", MessageType.None);
        }

        private void Simulate()
        {
            var watch = Stopwatch.StartNew();
            BalanceResult result;
            try
            {
                result = BalanceSimulator.Run(_db, _settings,
                    p => EditorUtility.DisplayCancelableProgressBar("밸런스 시뮬레이터", $"{p:P0}", p));
            }
            finally { EditorUtility.ClearProgressBar(); }

            if (result != null)   // 취소하면 이전 결과 유지
            {
                _previous = _result;
                _result = result;
                _summary = $"{SkillNames[(int)_settings.Skill]}, HP {(_settings.CarryHp ? "루프 안에서 이어짐" : "매 전투 가득")}, " +
                           $"{result.Runs}판, 평균 점수(클리어 노드) {result.Score:0.0} ({watch.Elapsed.TotalSeconds:0.0}초)";
            }
            GUIUtility.ExitGUI();   // 진행률 창 때문에 깨진 레이아웃을 이번 프레임에서 그리지 않는다
        }

        // ───────────────────────── 결과 ─────────────────────────

        private void DrawResult()
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField(_summary, EditorStyles.boldLabel);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            DrawRow(LoopColumns, LoopColumns.Select(c => c.title).ToArray(), EditorStyles.boldLabel);
            foreach (LoopSummary loop in _result.Loops) DrawRow(LoopColumns, LoopCells(loop, true), EditorStyles.label);

            EditorGUILayout.Space(10);
            DrawRow(BattleColumns, BattleColumns.Select(c => c.title).ToArray(), EditorStyles.boldLabel);
            int current = 1;
            foreach (BalanceRow row in _result.Rows)
            {
                if (row.Loop != current) { current = row.Loop; EditorGUILayout.Space(6); }
                DrawRow(BattleColumns, BattleCells(row, true), EditorStyles.label);
            }
            EditorGUILayout.EndScrollView();
        }

        private static void DrawRow((string title, float width)[] columns, string[] cells, GUIStyle style)
        {
            using (new EditorGUILayout.HorizontalScope())
                for (int i = 0; i < cells.Length; i++)
                    GUILayout.Label(cells[i], style, GUILayout.Width(columns[i].width));
        }

        private string[] LoopCells(LoopSummary loop, bool withDelta)
        {
            LoopSummary before = withDelta ? _previous?.Loops.FirstOrDefault(l => l.Loop == loop.Loop) : null;
            float runs = _result.Runs, runsBefore = _previous?.Runs ?? 1;
            return new[]
            {
                loop.Loop.ToString(),
                WithDelta(loop.Reached / runs, before?.Reached / runsBefore),
                WithDelta(loop.Cleared / runs, before?.Cleared / runsBefore),
                loop.Cleared == 0 ? "-" : $"공격력 {Num(loop.Atk)}, 최대 HP {loop.MaxHp:0}, 주사위 {Num(loop.Dice)}개 (칸 {Num(loop.Slots)}), 카운터 {Num(loop.Counter)}회",
            };
        }

        private string[] BattleCells(BalanceRow r, bool withDelta)
        {
            BalanceRow before = withDelta ? _previous?.Rows.FirstOrDefault(p => p.Key == r.Key) : null;

            var notes = new List<string>();
            if (r.DebuffIgnored) notes.Add("디버프 미반영");
            if (r.Timeouts > 0) notes.Add($"시간 초과 {r.Timeouts}");
            if (r.Count < 100) notes.Add("표본 적음");

            return new[]
            {
                r.Loop.ToString(), r.Stage, r.Monster, $"{r.EnemyHp} / {r.EnemyAtk}", r.Target.ToString(), r.Count.ToString(),
                $"{r.StartHp:0} / {r.MaxHp:0}", Num(r.Atk), Num(r.Dice), WithDelta(r.WinRate, before?.WinRate),
                Percent(r.Deaths / (float)_result.Runs), Num(r.Turns), Percent(r.HpLost), Percent(r.Blackjack), Percent(r.Burst),
                string.Join(", ", notes),
            };
        }

        private static string WithDelta(float ratio, float? before)
        {
            string text = Percent(ratio);
            if (before == null) return text;
            float delta = (ratio - before.Value) * 100f;
            return Mathf.Abs(delta) < 0.05f ? text : $"{text} ({delta.ToString("+0.0;-0.0", CultureInfo.InvariantCulture)})";
        }

        private static string Percent(float ratio) => (ratio * 100f).ToString("0.#", CultureInfo.InvariantCulture) + "%";
        private static string Num(float value) => value.ToString("0.0", CultureInfo.InvariantCulture);

        private string ToText()
        {
            var sb = new StringBuilder();
            sb.AppendLine(_summary);
            sb.AppendLine(string.Join("\t", LoopColumns.Select(c => c.title)));
            foreach (LoopSummary loop in _result.Loops) sb.AppendLine(string.Join("\t", LoopCells(loop, false)));
            sb.AppendLine();
            sb.AppendLine(string.Join("\t", BattleColumns.Select(c => c.title)));
            foreach (BalanceRow row in _result.Rows) sb.AppendLine(string.Join("\t", BattleCells(row, false)));
            return sb.ToString();
        }
    }
}
