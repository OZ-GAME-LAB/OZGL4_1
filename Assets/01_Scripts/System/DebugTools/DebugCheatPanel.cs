#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using Data;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Flow;
using DiceHero.GameSystem.Hotkey;
using DiceHero.GameSystem.Items;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.GameSystem.DebugTools
{
    /// <summary>
    /// 테스트 도구 화면 (F1으로 열고 닫기). 씬에 넣을 필요 없이 에디터 / 개발 빌드에서 자동으로 만들어진다.
    /// IMGUI라 프리팹 / 캔버스가 필요 없고, 기능은 전부 DebugCheats가 하므로 나중에 uGUI로 바꿔도 같은 메서드를 부르면 된다.
    /// 기능 추가: DebugCheats에 메서드를 만들고 DebugCheatPanel.Register("이름", c => c.새기능()) 한 줄이면 '추가 기능'에 버튼이 생긴다.
    /// 정식 빌드(Development Build 끔)에는 코드 자체가 포함되지 않는다.
    /// </summary>
    public sealed class DebugCheatPanel : MonoBehaviour
    {
        private const float DesignHeight = 600f;   // 이 높이를 기준으로 화면 크기에 맞춰 키운다
        private const float Width = 340f;

        private static readonly List<KeyValuePair<string, Func<DebugCheats, CheatResult>>> Custom =
            new List<KeyValuePair<string, Func<DebugCheats, CheatResult>>>();

        private static DebugCheatPanel _instance;

        private DebugCheats _cheats;
        private GameFlowCoordinator _coordinator;
        private float _nextCoordFind;           // 타이틀 씬처럼 코디네이터가 없을 때 매 이벤트마다 찾지 않도록
        private CharacterCatalog _catalog;      // 캐릭터 해금 기능용 (타이틀 씬에서도 사용)
        private float _nextCatalogFind;

        // 수치 조절 입력값
        private string _counterMaxText = "3";
        private string _rerollMaxText = "5";
        private string _rollsText = "3";
        private string _forcedRollText = "6";

        private bool _open;
        private GameObject _blockRoot;       // 패널 뒤의 uGUI 버튼이 클릭되지 않게 막는 투명 차단막 (패널 크기만큼만)
        private RectTransform _blockRect;
        private Rect _window = new Rect(10f, 10f, Width, 560f);
        private Vector2 _scroll;
        private string _message = "";
        private bool _messageOk = true;

        // 입력값
        private string _targetText = "21";
        private bool _targetKeep;
        private bool _traitKeep;
        private string _comboText = "2";
        private string _goldText = "100";
        private string _atkText = "1";
        private string _healPowerText = "1";
        private string _hpText = "10";
        private string _monsterId = "";
        private int _replaceSlot;            // 1부터. 0이면 교체하지 않음

        // 주사위 목록
        private string _diceFilter = "";
        private string _appliedFilter = null;
        private readonly List<DiceData> _diceView = new List<DiceData>(64);
        private string[] _diceLabels = Array.Empty<string>();
        private Vector2 _diceScroll;

        // 몬스터 목록
        private List<MonsterData> _bosses, _midBosses;

        // 구역 순서(드래그로 바꾸고 PlayerPrefs에 저장)와 펼침 상태
        private const string OrderKey = "DebugPanel.SectionOrder";
        private static readonly string[] DefaultOrder = { "char", "tune", "reward", "item", "progress", "battle", "stats", "dice", "summon", "custom" };
        private readonly List<string> _order = new List<string>(DefaultOrder.Length);
        private readonly HashSet<string> _sectionOpen = new HashSet<string> { "char", "tune", "reward", "progress", "battle", "stats", "custom" };
        private readonly Dictionary<string, Rect> _handleRects = new Dictionary<string, Rect>();
        private string _dragId;

        // 진한 검정 창 배경 (기본 IMGUI 창은 반투명)
        private Texture2D _bgTex;
        private GUIStyle _windowStyle;

        /// <summary>추가 기능 버튼 등록 (게임 시작 전에 한 번). 예: Register("체력 전회복", c => c.FullHeal())</summary>
        public static void Register(string label, Func<DebugCheats, CheatResult> action)
        {
            if (string.IsNullOrEmpty(label) || action == null) return;
            Custom.Add(new KeyValuePair<string, Func<DebugCheats, CheatResult>>(label, action));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _instance = null; Custom.Clear(); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (_instance != null) return;
            var go = new GameObject("[DebugCheatPanel]");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<DebugCheatPanel>();
        }

        private void Awake() => LoadOrder();

        private void OnDestroy()
        {
            if (_bgTex != null) Destroy(_bgTex);
            _cheats?.Dispose();
            if (_open) HotkeyManager.Suspended = false;
        }

        private void OnGUI()
        {
            Event e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.F1)
            {
                SetOpen(!_open);
                e.Use();
            }
            if (!_open) return;

            // 화면에 그리는 항목 수가 이벤트마다 달라지지 않도록 상태 갱신은 Layout 때만 한다
            if (e.type == EventType.Layout)
            {
                EnsureCheats();
                EnsureCatalog();
            }

            float scale = Mathf.Max(1f, Screen.height / DesignHeight);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            _window.height = Mathf.Min(560f, Screen.height / scale - 20f);
            _window = GUI.Window(0x0D1CE, _window, DrawWindow, "테스트 도구 (F1)", GetWindowStyle());

            if (e.type == EventType.Repaint) UpdateBlocker(scale);
        }

        // IMGUI는 uGUI(EventSystem)와 따로 놀아서, 패널 위를 클릭해도 뒤에 있는 버튼이 눌린다.
        // 패널 영역만큼 투명 uGUI 차단막을 올려 그 부분의 클릭/호버만 막는다 (패널 바깥은 그대로 동작).
        private void EnsureBlocker()
        {
            if (_blockRect != null) return;

            _blockRoot = new GameObject("[DebugBlocker]", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            _blockRoot.transform.SetParent(transform, false);
            var canvas = _blockRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;   // 게임 UI보다 항상 위

            var child = new GameObject("Rect", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            _blockRect = (RectTransform)child.transform;
            _blockRect.SetParent(_blockRoot.transform, false);
            _blockRect.anchorMin = Vector2.zero;
            _blockRect.anchorMax = Vector2.zero;
            _blockRect.pivot = Vector2.zero;

            var img = child.GetComponent<Image>();
            img.color = Color.clear;
            img.raycastTarget = true;
        }

        // IMGUI 창 좌표(왼쪽 위 기준, GUI.matrix 배율 적용 전)를 화면 픽셀(왼쪽 아래 기준)로 바꿔 차단막에 맞춘다
        private void UpdateBlocker(float scale)
        {
            EnsureBlocker();
            if (!_blockRoot.activeSelf) _blockRoot.SetActive(true);

            float w = _window.width * scale;
            float h = _window.height * scale;
            _blockRect.anchoredPosition = new Vector2(_window.x * scale, Screen.height - _window.y * scale - h);
            _blockRect.sizeDelta = new Vector2(w, h);
        }

        private void SetOpen(bool open)
        {
            _open = open;
            if (_blockRoot != null) _blockRoot.SetActive(open);
            HotkeyManager.Suspended = open;   // 입력칸에 WASD / Enter를 쳐도 게임 UI가 움직이지 않도록
        }

        // 게임 씬에 들어오면(또는 씬이 바뀌면) 코디네이터를 다시 찾아 연결한다
        private void EnsureCheats()
        {
            if (_coordinator != null) return;
            _cheats?.Dispose();
            _cheats = null;

            if (Time.unscaledTime < _nextCoordFind) return;
            _nextCoordFind = Time.unscaledTime + 0.5f;

            _coordinator = FindFirstObjectByType<GameFlowCoordinator>();
            if (_coordinator != null) _cheats = new DebugCheats(_coordinator);
        }

        // 캐릭터 목록은 캐릭터 선택 패널이 있는 씬(타이틀)이 열려 있을 때 메모리에서 찾는다
        private void EnsureCatalog()
        {
            if (_catalog != null || Time.unscaledTime < _nextCatalogFind) return;
            _nextCatalogFind = Time.unscaledTime + 1f;
            _catalog = DebugCharacterCheats.FindCatalog();
        }

        // ───────────────────────── 화면 ─────────────────────────

        private void DrawWindow(int id)
        {
            bool ready = _cheats != null && _cheats.IsReady;
            _scroll = GUILayout.BeginScrollView(_scroll);

            if (!ready) GUILayout.Label("진행 / 전투 / 수치 / 주사위 / 소환 / 추가 기능은 게임 씬에서 런이 시작되면 쓸 수 있어요.");
            GUILayout.Label("왼쪽 ≡ 를 끌어서 구역 순서를 바꿀 수 있어요 (저장됨).");

            for (int i = 0; i < _order.Count; i++) DrawSection(_order[i], ready);

            GUILayout.EndScrollView();

            GUI.enabled = true;
            DrawResetSaveButton();
            if (GUILayout.Button("구역 순서 초기화")) { LoadDefaultOrder(); Show(CheatResult.Success("구역 순서를 처음으로 되돌렸어요.")); }
            GUI.color = _messageOk ? new Color(0.6f, 1f, 0.6f) : new Color(1f, 0.6f, 0.6f);
            GUILayout.Label(_message);
            GUI.color = Color.white;
            GUI.DragWindow(new Rect(0f, 0f, Width, 20f));
        }

        // ───────────────────────── 구역 / 드래그 순서 ─────────────────────────

        private static bool SectionInfo(string id, out string title, out bool needsRun)
        {
            needsRun = false;
            switch (id)
            {
                case "char":     title = "캐릭터 해금"; return true;
                case "tune":     title = "수치 조절 (카운터 / 리롤 / 굴림)"; return true;
                case "reward":   title = "보상 선택 (종류 / 등급)"; return true;
                case "item":     title = "아이템 (패시브 5칸)"; return true;
                case "progress": title = "진행 건너뛰기"; needsRun = true; return true;
                case "battle":   title = "전투"; needsRun = true; return true;
                case "stats":    title = "수치"; needsRun = true; return true;
                case "dice":     title = "주사위 추가"; needsRun = true; return true;
                case "summon":   title = "보스 / 중간 보스 소환"; needsRun = true; return true;
                case "custom":   title = "추가 기능"; needsRun = true; return true;
                default:         title = id; return false;
            }
        }

        private void DrawSection(string id, bool ready)
        {
            if (!SectionInfo(id, out string title, out bool needsRun)) return;
            if (id == "custom" && Custom.Count == 0) return;

            GUILayout.BeginHorizontal();
            DrawHandle(id);
            bool open = _sectionOpen.Contains(id);
            bool now = GUILayout.Toggle(open, (open ? "▼ " : "▶ ") + title, GUI.skin.button);
            if (now != open) { if (now) _sectionOpen.Add(id); else _sectionOpen.Remove(id); }
            GUILayout.EndHorizontal();

            if (!now) return;

            bool prev = GUI.enabled;
            GUI.enabled = prev && (!needsRun || ready);
            switch (id)
            {
                case "char":     DrawCharacterSection(); break;
                case "tune":     DrawTuningSection(); break;
                case "reward":   DrawRewardSection(); break;
                case "item":     DrawItemSection(); break;
                case "progress": DrawProgressSection(); break;
                case "battle":   DrawBattleSection(); break;
                case "stats":    DrawStatsSection(); break;
                case "dice":     DrawDiceSection(); break;
                case "summon":   DrawSummonSection(); break;
                case "custom":   DrawCustomSection(); break;
            }
            GUI.enabled = prev;
        }

        // ≡ 손잡이: 누른 채 다른 구역 위로 끌었다 놓으면 그 자리로 옮긴다
        private void DrawHandle(string id)
        {
            Event e = Event.current;
            int cid = GUIUtility.GetControlID(FocusType.Passive);
            Rect r = GUILayoutUtility.GetRect(24f, 22f, GUILayout.Width(24f));

            switch (e.GetTypeForControl(cid))
            {
                case EventType.Repaint:
                    _handleRects[id] = r;
                    GUI.Box(r, _dragId == id ? "◆" : "≡");
                    if (_dragId != null && _dragId != id && FindDropTarget(e.mousePosition.y) == id)
                    {
                        Color prev = GUI.color;
                        GUI.color = new Color(1f, 0.85f, 0.2f);
                        GUI.DrawTexture(new Rect(0f, r.y - 3f, Width - 24f, 3f), Texture2D.whiteTexture);
                        GUI.color = prev;
                    }
                    break;

                case EventType.MouseDown:
                    if (e.button == 0 && r.Contains(e.mousePosition))
                    {
                        GUIUtility.hotControl = cid;
                        _dragId = id;
                        e.Use();
                    }
                    break;

                case EventType.MouseDrag:
                    if (GUIUtility.hotControl == cid) e.Use();
                    break;

                case EventType.MouseUp:
                    if (GUIUtility.hotControl == cid)
                    {
                        GUIUtility.hotControl = 0;
                        MoveSection(_dragId, FindDropTarget(e.mousePosition.y));
                        _dragId = null;
                        e.Use();
                    }
                    break;
            }
        }

        // 마우스 높이 위쪽에서 가장 가까운 구역 머리글 (맨 위보다 위면 첫 구역)
        private string FindDropTarget(float y)
        {
            string target = null;
            for (int i = 0; i < _order.Count; i++)
            {
                if (!_handleRects.TryGetValue(_order[i], out Rect r)) continue;
                if (target == null || r.y <= y) target = _order[i];
                if (r.y > y) break;
            }
            return target;
        }

        private void MoveSection(string id, string target)
        {
            if (id == null || target == null || id == target) return;
            int from = _order.IndexOf(id), to = _order.IndexOf(target);
            if (from < 0 || to < 0) return;
            _order.RemoveAt(from);
            _order.Insert(to, id);
            SaveOrder();
        }

        private void LoadOrder()
        {
            _order.Clear();
            string saved = PlayerPrefs.GetString(OrderKey, "");
            if (saved.Length > 0)
            {
                foreach (string s in saved.Split(','))
                    if (Array.IndexOf(DefaultOrder, s) >= 0 && !_order.Contains(s)) _order.Add(s);
            }
            // 새로 생긴 구역은 뒤에 붙인다
            for (int i = 0; i < DefaultOrder.Length; i++)
                if (!_order.Contains(DefaultOrder[i])) _order.Add(DefaultOrder[i]);
        }

        private void LoadDefaultOrder()
        {
            _order.Clear();
            _order.AddRange(DefaultOrder);
            SaveOrder();
        }

        private void SaveOrder()
        {
            PlayerPrefs.SetString(OrderKey, string.Join(",", _order));
            PlayerPrefs.Save();
        }

        private GUIStyle GetWindowStyle()
        {
            if (_bgTex == null)
            {
                _bgTex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                _bgTex.SetPixel(0, 0, new Color(0.04f, 0.04f, 0.04f, 1f));   // 불투명 진한 검정
                _bgTex.Apply();
                _windowStyle = null;
            }
            if (_windowStyle == null)
            {
                _windowStyle = new GUIStyle(GUI.skin.window);
                _windowStyle.normal.background = _bgTex;
                _windowStyle.onNormal.background = _bgTex;
                _windowStyle.normal.textColor = Color.white;
                _windowStyle.onNormal.textColor = Color.white;
            }
            return _windowStyle;
        }

        // ───────────────────────── 구역 내용 ─────────────────────────

        private void DrawProgressSection()
        {
            Row(("상점까지", () => _cheats.SkipToNext(NodeType.Shop)),
                ("중간 보스까지", () => _cheats.SkipToNext(NodeType.MidBoss)));
            Row(("최종 보스까지", () => _cheats.SkipToNext(NodeType.Boss)),
                ("다음 루프까지", () => _cheats.SkipToNextLoop()));
            Row(("엔딩까지", () => _cheats.SkipToEnding()),
                ("▶ 다음 노드 바로 입장", () => _cheats.EnterNextNode()));
        }

        private void DrawBattleSection()
        {
            Row(("적 즉시 처치", () => _cheats.KillEnemy()));

            GUILayout.BeginHorizontal();
            GUILayout.Label("블랙잭 숫자", GUILayout.Width(80f));
            _targetText = GUILayout.TextField(_targetText, GUILayout.Width(50f));
            _targetKeep = GUILayout.Toggle(_targetKeep, "이후 전투도 고정");
            if (GUILayout.Button("적용", GUILayout.Width(50f)) && TryInt(_targetText, out int t))
                Show(_cheats.SetTargetNumber(t, _targetKeep));
            GUILayout.EndHorizontal();

            IntRow("콤보 횟수", ref _comboText, "설정", n => _cheats.SetCombo(n));

            GUILayout.BeginHorizontal();
            GUILayout.Label("적 특성", GUILayout.Width(80f));
            _traitKeep = GUILayout.Toggle(_traitKeep, "이후 전투도 고정");
            GUILayout.EndHorizontal();
            Row(("카운터 외 피해 1", () => _cheats.SetEnemyTrait(EnemyTrait.CounterWeakness, _traitKeep)),
                ("공격·회복 반전", () => _cheats.SetEnemyTrait(EnemyTrait.InvertHealAttack, _traitKeep)),
                ("특성 해제", () => _cheats.SetEnemyTrait(EnemyTrait.None, false)));
        }

        private void DrawStatsSection()
        {
            IntRow("골드 +", ref _goldText, "추가", n => _cheats.AddGold(n));
            IntRow("공격력 +", ref _atkText, "추가", n => _cheats.AddAttack(n));
            IntRow("회복력 +", ref _healPowerText, "추가", n => _cheats.AddHealPower(n));
            IntRow("체력 +", ref _hpText, "추가", n => _cheats.AddHealth(n));
            Row(("체력 전회복", () => _cheats.FullHeal()), ("주사위 슬롯 +1", () => _cheats.AddSlot()));
        }

        private void DrawDiceSection()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("검색", GUILayout.Width(36f));
            _diceFilter = GUILayout.TextField(_diceFilter);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("가득 차면 교체할 칸(0=안 함)", GUILayout.Width(190f));
            string slotText = GUILayout.TextField(_replaceSlot.ToString(), GUILayout.Width(30f));
            if (int.TryParse(slotText, out int slot)) _replaceSlot = Mathf.Clamp(slot, 0, 5);
            GUILayout.EndHorizontal();

            RefreshDiceView();
            _diceScroll = GUILayout.BeginScrollView(_diceScroll, GUILayout.Height(150f));
            for (int i = 0; i < _diceView.Count; i++)
                if (GUILayout.Button(_diceLabels[i], GUILayout.Height(20f)))
                    Show(_cheats.AddDice(_diceView[i].id, _replaceSlot - 1));
            GUILayout.EndScrollView();
        }

        private void DrawSummonSection()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("몬스터 ID", GUILayout.Width(64f));
            _monsterId = GUILayout.TextField(_monsterId);
            if (GUILayout.Button("소환", GUILayout.Width(50f))) Show(_cheats.Summon(_monsterId.Trim()));
            GUILayout.EndHorizontal();

            _bosses ??= GameData.IsReady ? GameData.GetMonsters(MonsterTier.Boss) : new List<MonsterData>();
            _midBosses ??= GameData.IsReady ? GameData.GetMonsters(MonsterTier.MidBoss) : new List<MonsterData>();

            GUILayout.Label("최종 보스");
            MonsterButtons(_bosses);
            GUILayout.Label("중간 보스");
            MonsterButtons(_midBosses);
        }

        private void DrawCustomSection()
        {
            for (int i = 0; i < Custom.Count; i++)
                if (GUILayout.Button(Custom[i].Key)) Show(Custom[i].Value(_cheats));
        }

        private void DrawRewardSection()
        {
            GUILayout.Label(DebugTuningCheats.RewardSummary());
            GUILayout.Label("종류 (다음 보상 후보부터, 보상 창에서는 리롤로 바로 확인)");
            Row(("주사위", () => DebugTuningCheats.ForceRewardType(RewardType.Dice)),
                ("슬롯 +", () => DebugTuningCheats.ForceRewardType(RewardType.SlotUp)),
                ("유물 칸 +", () => DebugTuningCheats.ForceRewardType(RewardType.ItemSlotUp)),
                ("공격력 +", () => DebugTuningCheats.ForceRewardType(RewardType.AtkUp)),
                ("최대 체력 +", () => DebugTuningCheats.ForceRewardType(RewardType.MaxHpUp)));
            Row(("골드", () => DebugTuningCheats.ForceRewardType(RewardType.Gold)),
                ("카운터 +", () => DebugTuningCheats.ForceRewardType(RewardType.CounterUp)),
                ("회복", () => DebugTuningCheats.ForceRewardType(RewardType.Heal)),
                ("회복력 +", () => DebugTuningCheats.ForceRewardType(RewardType.HealUp)),
                ("리롤 +", () => DebugTuningCheats.ForceRewardType(RewardType.RerollUp)));
            Row(("유물만", () => DebugTuningCheats.ForceRewardType(RewardType.Item)),
                ("종류 해제", () => DebugTuningCheats.ForceRewardType(null)));

            GUILayout.Label("등급 (일반 / 희귀 / 영웅 / 전설)");
            Row(("일반", () => DebugTuningCheats.ForceRewardGrade(Grade.Common)),
                ("희귀", () => DebugTuningCheats.ForceRewardGrade(Grade.Rare)),
                ("영웅", () => DebugTuningCheats.ForceRewardGrade(Grade.Epic)),
                ("전설", () => DebugTuningCheats.ForceRewardGrade(Grade.Legend)));
            Row(("등급 해제", () => DebugTuningCheats.ForceRewardGrade(null)));
        }

        private void DrawTuningSection()
        {
            GUILayout.Label(DebugTuningCheats.Summary());
            IntRow("카운터 제한", ref _counterMaxText, "적용", n => DebugTuningCheats.SetMaxCounter(n));
            IntRow("리롤 최대", ref _rerollMaxText, "적용", n => DebugTuningCheats.SetRewardRerollMax(n));
            IntRow("턴당 굴림", ref _rollsText, "적용", n => DebugTuningCheats.SetRollsPerTurn(n));
            Row(("보상 리롤 횟수 채우기", () => DebugTuningCheats.RefillReroll()));

            GUILayout.Label("던진 주사위 값 고정 (플레이어만, 다음 굴림부터)");
            IntRow("고정할 눈", ref _forcedRollText, "고정", n => DebugTuningCheats.SetForcedRoll(n));
            Row(("값 고정 해제", () => DebugTuningCheats.ClearForcedRoll()));
        }

        private void DrawItemSection()
        {
            GUILayout.Label(DebugItemCheats.Summary());
            Row(("모두 비우기", () => DebugItemCheats.Clear()),
                ("쿨타임 초기화", () => DebugItemCheats.ResetCooldowns()),
                ("칸 +1 열기", () => DebugItemCheats.OpenSlot()));

            var all = ItemCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                ItemDefinition d = all[i];
                if (GUILayout.Button("[" + ItemInventory.GradeLabel(d.Grade) + "] " + d.Name + "  -  " + d.Desc, GUILayout.Height(20f))) Show(DebugItemCheats.Give(d.Id));
            }
        }

        private void DrawCharacterSection()
        {
            if (_catalog == null)
            {
                GUILayout.Label("  캐릭터 목록을 찾지 못했어요 (캐릭터 선택 패널이 있는 타이틀 씬에서 쓸 수 있어요).");
                return;
            }

            bool prev = GUI.enabled;
            for (int i = 0; i < _catalog.Count; i++)
            {
                CharacterDefinition d = _catalog[i];
                if (d == null) continue;

                bool unlocked = CharacterUnlocks.IsUnlocked(d);
                GUILayout.BeginHorizontal();
                GUILayout.Label(d.DisplayName);
                GUILayout.Label(unlocked ? "해금됨" : "잠김", GUILayout.Width(50f));
                GUI.enabled = prev && !unlocked;
                if (GUILayout.Button("해금", GUILayout.Width(50f))) Show(DebugCharacterCheats.Unlock(d));
                GUI.enabled = prev;
                GUILayout.EndHorizontal();
            }

            CharacterCatalog catalog = _catalog;
            Row(("전부 해금", () => DebugCharacterCheats.UnlockAll(catalog)),
                ("해금 초기화", () => DebugCharacterCheats.ResetUnlocks()));
            Row(("해금 + 조건 기록 초기화", () => DebugCharacterCheats.ResetUnlocksAndRecords()));
        }

        private void MonsterButtons(List<MonsterData> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                MonsterData m = list[i];
                if (GUILayout.Button(m.id + "  " + m.name)) { _monsterId = m.id; Show(_cheats.Summon(m.id)); }
            }
            if (list.Count == 0) GUILayout.Label("  (없음)");
        }

        // 필터가 바뀌었을 때만 목록 / 라벨을 다시 만든다 (매 프레임 문자열을 만들지 않는다)
        private void RefreshDiceView()
        {
            if (_appliedFilter == _diceFilter) return;
            _appliedFilter = _diceFilter;

            _diceView.Clear();
            if (GameData.IsReady)
            {
                string key = _diceFilter.Trim();
                foreach (DiceData d in GameData.Dice.Rows)
                {
                    if (d == null || !d.enabled) continue;
                    if (key.Length > 0 &&
                        d.id.IndexOf(key, StringComparison.OrdinalIgnoreCase) < 0 &&
                        (d.name == null || d.name.IndexOf(key, StringComparison.OrdinalIgnoreCase) < 0)) continue;
                    _diceView.Add(d);
                }
            }

            _diceLabels = new string[_diceView.Count];
            for (int i = 0; i < _diceView.Count; i++)
            {
                DiceData d = _diceView[i];
                _diceLabels[i] = d.name + "  [" + d.id + "]  " + d.grade + "  (" + string.Join(",", d.faces ?? Array.Empty<int>()) + ")";
            }
        }

        // ───────────────────────── 작은 도우미 ─────────────────────────

        private static bool Fold(ref bool state, string title)
        {
            state = GUILayout.Toggle(state, (state ? "▼ " : "▶ ") + title, GUI.skin.button);
            return state;
        }

        private void Row(params (string label, Func<CheatResult> action)[] buttons)
        {
            GUILayout.BeginHorizontal();
            foreach (var b in buttons)
                if (GUILayout.Button(b.label)) Show(b.action());
            GUILayout.EndHorizontal();
        }

        private void IntRow(string label, ref string text, string button, Func<int, CheatResult> action)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(80f));
            text = GUILayout.TextField(text, GUILayout.Width(70f));
            if (GUILayout.Button(button) && TryInt(text, out int n)) Show(action(n));
            GUILayout.EndHorizontal();
        }

        private static bool TryInt(string text, out int value) => int.TryParse(text, out value);

        private bool _resetArmed;

        // 두 번 눌러야 실행 (실수 방지). 런 저장 / 최고 점수·해금 / 설정 / 인트로 본 기록을 전부 지운다.
        private void DrawResetSaveButton()
        {
            GUI.color = _resetArmed ? new Color(1f, 0.4f, 0.4f) : Color.white;
            if (GUILayout.Button(_resetArmed ? "정말 초기화? (한 번 더 누르면 실행)" : "세이브 데이터 초기화"))
            {
                if (!_resetArmed) _resetArmed = true;
                else
                {
                    _resetArmed = false;
                    SaveManager.DeleteAll();
                    DiceHero.GameSystem.Settings.GameSettings.ResetAll();
                    DiceHero.GameSystem.Intro.IntroPlayer.ClearSeen();
                    Show(CheatResult.Success("세이브·설정·인트로 기록을 모두 지웠어요. 플레이를 중지하고 다시 시작해 주세요."));
                }
            }
            GUI.color = Color.white;
        }

        private void Show(CheatResult r)
        {
            _message = r.Message;
            _messageOk = r.Ok;
        }
    }
}
#endif
