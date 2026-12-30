using System.Collections.Generic;
using System.Linq;
using AI.MonsterEffect;
using Core;
using Cysharp.Text;
using Data;
using DG.Tweening;
using DiceHero.GameSystem.Audio;
using DiceHero.GameSystem.Hotkey;
using DiceHero.GameSystem.Items;
using DiceHero.UI.Common;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DiceHero.UI.Codex
{
    /// <summary>
    /// 도감 팝업. 모든 주사위·유물·몬스터를 등급 순서로 보여 주고, 아직 못 얻은(못 만난) 것은 검은 실루엣과 "???"로 가린다.
    /// 왼쪽은 상점처럼 한 줄씩 있는 스크롤 목록, 오른쪽은 고른 것의 정보창.
    ///
    /// 열기 : Open() — 버튼의 On Click에 연결한다. 창은 꺼 둔 채로 씬에 둔다.
    /// 닫기 : X 버튼, Esc.
    /// 줄은 Codex_Cell 프리팹으로 필요한 만큼 만들어 Scroll의 Content에 넣는다 (간격은 Content의 Vertical Layout Group).
    /// 번호 = 목록 순서 (일반 → 희귀 → 영웅 → 전설, 같은 등급은 시트의 줄 순서). 번호를 바꾸려면 시트에서 줄을 옮긴다.
    /// 몬스터는 일반 → 중간 보스 → 최종 보스 순서. 몬스터 탭 칸을 비우면 탭 없이 동작한다.
    /// 얻은 기록은 CodexRecorder가 남긴다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CodexPopupView : MonoBehaviour
    {
        private const int DiceTab = 0;
        private const int ItemTab = 1;
        private const int MonsterTab = 2;
        private const float FocusMargin = 5f;   // 선택 테두리가 줄 바깥으로 나가는 폭. Content의 Padding도 이만큼 둔다

        private struct Entry
        {
            public string id;
            public string name;
            public string rank;    // 등급 이름 (몬스터는 일반 / 중간 보스 / 최종 보스)
            public Color color;    // 등급 색
            public Sprite icon;
            public bool owned;
        }

        [Header("창")]
        [Tooltip("열릴 때 커지는 연출을 줄 오브젝트. 비우면 연출 없음.")]
        [SerializeField] private RectTransform _window;
        [SerializeField] private float _popSeconds = 0.15f;
        [SerializeField] private Button _closeButton;

        [Header("탭")]
        [SerializeField] private Button _diceTab;
        [SerializeField] private Button _itemTab;
        [SerializeField] private Button _monsterTab;
        [SerializeField] private TMP_Text _diceTabLabel;
        [SerializeField] private TMP_Text _itemTabLabel;
        [SerializeField] private TMP_Text _monsterTabLabel;
        [Tooltip("탭 안쪽 색판. 탭 버튼의 Image는 고른 탭의 금색 테두리로 쓴다.")]
        [SerializeField] private Image _diceTabFill;
        [SerializeField] private Image _itemTabFill;
        [SerializeField] private Image _monsterTabFill;
        [Tooltip("탭 아래의 금색 선. 고른 탭만 이 선보다 앞에 그려서 아래와 이어져 보이게 한다.")]
        [SerializeField] private RectTransform _tabLine;
        [Tooltip("모은 수 (16 / 36)")]
        [SerializeField] private TMP_Text _countLabel;

        [Header("목록")]
        [SerializeField] private ScrollRect _scroll;
        [SerializeField] private CodexCellView _cellPrefab;

        [Header("오른쪽 설명")]
        [SerializeField] private Image _detailIcon;
        [Tooltip("도감 번호 (No.01). 비우면 번호 없음.")]
        [SerializeField] private TMP_Text _numberLabel;
        [SerializeField] private TMP_Text _nameLabel;
        [SerializeField] private TMP_Text _gradeLabel;
        [SerializeField] private TMP_Text _descLabel;
        [Tooltip("주사위 눈 구성과 설명 문장 사이의 줄 높이. 14가 보통 줄이고, 클수록 더 벌어진다 (말풍선은 20).")]
        [SerializeField, Range(14, 32)] private int _descLineHeight = 24;

        [Header("아이콘 목록 (04_Art/UI/SO)")]
        [SerializeField] private DiceIconLibrary _diceIcons;
        [SerializeField] private ItemIconLibrary _itemIcons;
        [Tooltip("Tools > UI > 도감 몬스터 그림 만들기 로 만든다.")]
        [SerializeField] private MonsterIconLibrary _monsterIcons;

        [Header("색")]
        [SerializeField] private Color _commonColor = Color.white;
        [SerializeField] private Color _rareColor = new Color32(0x4F, 0xA3, 0xFF, 0xFF);
        [SerializeField] private Color _epicColor = new Color32(0xFF, 0x6F, 0xC8, 0xFF);
        [SerializeField] private Color _legendColor = new Color32(0xFF, 0xD2, 0x3F, 0xFF);
        [Tooltip("못 얻은 것의 그림 색.")]
        [SerializeField] private Color _silhouetteColor = Color.black;
        [SerializeField] private Color _rowColor = new Color32(0x46, 0x3A, 0x54, 0xFF);
        [SerializeField] private Color _rowSelectedColor = new Color32(0x65, 0x54, 0x7A, 0xFF);
        [SerializeField] private Color _lockedTextColor = new Color32(0xA8, 0x9C, 0xB4, 0xFF);
        [Tooltip("고른 탭의 글자 색.")]
        [SerializeField] private Color _tabSelectedColor = new Color32(0xFF, 0xE0, 0x66, 0xFF);
        [Tooltip("고르지 않은 탭의 색판. 고른 탭은 고른 줄과 같은 색을 쓴다.")]
        [SerializeField] private Color _tabFillColor = new Color32(0x2E, 0x24, 0x38, 0xFF);
        [SerializeField] private Color _tabBorderColor = new Color32(0xE6, 0xAD, 0x40, 0xFF);

        [Header("문구")]
        [SerializeField] private string _lockedName = "???";
        [SerializeField] private string _lockedDesc = "아직 얻지 못했다";
        [SerializeField] private string _lockedMonsterDesc = "아직 만나지 못했다";

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly List<CodexCellView> _cells = new List<CodexCellView>();
        private int _tab;
        private int _selected;
        private bool _bound;

        // ───────────────────────── 열기 / 닫기 ─────────────────────────

        /// <summary>도감을 연다. 버튼의 On Click에 연결한다.</summary>
        public void Open()
        {
            if (gameObject.activeSelf || !GameData.IsReady) return;
            if (!Bind()) return;

            gameObject.SetActive(true);
            ShowTab(DiceTab);
            PlayOpen();
        }

        public void Close() => gameObject.SetActive(false);

        private void OnEnable() => HotkeyManager.PushCancel(Close);   // Esc = 도감 닫기 (설정창이 뜨지 않게)

        private void OnDisable()
        {
            HotkeyManager.PopCancel(Close);
            if (_window == null) return;
            _window.DOKill();
            _window.localScale = Vector3.one;
        }

        private void PlayOpen()
        {
            if (_window == null || _popSeconds <= 0f) return;
            _window.DOKill();
            _window.localScale = Vector3.one * 0.9f;
            _window.DOScale(1f, _popSeconds).SetEase(Ease.OutBack).SetUpdate(true).SetLink(gameObject);
        }

        private bool Bind()
        {
            if (_bound) return true;
            if (_closeButton == null || _diceTab == null || _itemTab == null || _cellPrefab == null ||
                _scroll == null || _scroll.content == null || _scroll.viewport == null ||
                _detailIcon == null || _nameLabel == null || _gradeLabel == null || _descLabel == null ||
                _diceIcons == null || _itemIcons == null)
            {
                Utils.LogError("[Codex] 도감 팝업의 인스펙터에 비어 있는 칸이 있습니다.");
                return false;
            }

            _closeButton.onClick.AddListener(Close);
            _diceTab.onClick.AddListener(() => ShowTab(DiceTab));
            _itemTab.onClick.AddListener(() => ShowTab(ItemTab));
            if (_monsterTab != null) _monsterTab.onClick.AddListener(() => ShowTab(MonsterTab));
            return _bound = true;
        }

        // ───────────────────────── 목록 ─────────────────────────

        private void ShowTab(int tab)
        {
            _tab = tab;
            CollectEntries();
            EnsureCells(_entries.Count);

            int owned = 0;
            for (int i = 0; i < _cells.Count; i++)
            {
                bool used = i < _entries.Count;
                _cells[i].gameObject.SetActive(used);
                if (!used) continue;

                Entry e = _entries[i];
                if (e.owned) owned++;
                _cells[i].Set(e.icon, e.owned ? Color.white : _silhouetteColor,
                              e.owned ? e.name : _lockedName, e.owned ? e.color : _lockedTextColor, e.color);
                _cells[i].SetBackground(_rowColor);
            }

            if (_countLabel != null) _countLabel.SetTextFormat("{0} / {1}", owned, _entries.Count);
            if (_tabLine != null) _tabLine.SetAsLastSibling();   // 고른 탭이 PaintTab에서 이보다 앞으로 온다
            PaintTab(_diceTab, _diceTabFill, _diceTabLabel, tab == DiceTab);
            PaintTab(_itemTab, _itemTabFill, _itemTabLabel, tab == ItemTab);
            if (_monsterTab != null) PaintTab(_monsterTab, _monsterTabFill, _monsterTabLabel, tab == MonsterTab);

            RefreshNavigation();
            SetScroll(0f);
            _selected = 0;
            ShowDetail(0);
        }

        private void PaintTab(Button tab, Image fill, TMP_Text label, bool selected)
        {
            if (tab.image != null) tab.image.color = selected ? _tabBorderColor : Color.clear;
            if (fill != null) fill.color = selected ? _rowSelectedColor : _tabFillColor;
            if (label != null) label.color = selected ? _tabSelectedColor : _lockedTextColor;
            if (selected) tab.transform.SetAsLastSibling();
        }

        private void OnCellSelected(int index)
        {
            ShowDetail(index);
            ScrollToShow((RectTransform)_cells[index].transform);
        }

        // 고른 줄이 가려져 있으면 다 보일 만큼만 움직인다
        private void ScrollToShow(RectTransform row)
        {
            RectTransform content = _scroll.content;
            float view = _scroll.viewport.rect.height;
            float top = content.rect.yMax - content.InverseTransformPoint(row.TransformPoint(new Vector3(0f, row.rect.yMax))).y;
            float bottom = top + row.rect.height;
            float current = content.anchoredPosition.y;

            if (top - FocusMargin < current) SetScroll(top - FocusMargin);
            else if (bottom + FocusMargin > current + view) SetScroll(bottom + FocusMargin - view);
        }

        private void SetScroll(float y)
        {
            RectTransform content = _scroll.content;
            _scroll.StopMovement();
            content.anchoredPosition = new Vector2(content.anchoredPosition.x, Mathf.Max(0f, y));
        }

        // 등급 순서로 모은다. 같은 등급끼리는 시트 순서 그대로 (OrderBy는 순서를 유지한다)
        private void CollectEntries()
        {
            _entries.Clear();
            if (_tab == DiceTab)
            {
                foreach (DiceData d in GameData.Dice.Rows.Where(d => d.enabled).OrderBy(d => d.grade.Rank()))
                    _entries.Add(new Entry { id = d.id, name = d.name, rank = NameOf(d.grade), color = ColorOf(d.grade), icon = _diceIcons.Get(d.id), owned = CodexRecords.HasDice(d.id) });
            }
            else if (_tab == ItemTab)
            {
                foreach (ItemDefinition d in ItemCatalog.All.OrderBy(d => d.Grade.Rank()))
                    _entries.Add(new Entry { id = d.Id, name = d.Name, rank = NameOf(d.Grade), color = ColorOf(d.Grade), icon = _itemIcons.Get(d), owned = CodexRecords.HasItem(d.Id) });
            }
            else
            {
                foreach (MonsterData d in GameData.Monsters.Rows.Where(d => d.enabled).OrderBy(d => d.tier))
                    _entries.Add(new Entry { id = d.id, name = ShortName(d), rank = NameOf(d.tier), color = ColorOf(d.tier), icon = _monsterIcons != null ? _monsterIcons.Get(d.id) : null, owned = CodexRecords.HasMonster(d.id) });
            }
        }

        private void EnsureCells(int count)
        {
            while (_cells.Count < count)
            {
                CodexCellView cell = Instantiate(_cellPrefab, _scroll.content);
                cell.Init(_cells.Count, OnCellSelected);
                ButtonSfxBinder.Attach(cell.gameObject);   // 실행 중에 만든 버튼은 소리를 직접 붙여야 한다
                _cells.Add(cell);
            }
        }

        // ───────────────────────── 오른쪽 설명 ─────────────────────────

        private void ShowDetail(int index)
        {
            if ((uint)index >= (uint)_entries.Count) return;
            _cells[_selected].SetBackground(_rowColor);
            _selected = index;
            _cells[index].SetBackground(_rowSelectedColor);
            Entry e = _entries[index];

            _detailIcon.sprite = e.icon;
            _detailIcon.enabled = e.icon != null;
            _detailIcon.color = e.owned ? Color.white : _silhouetteColor;
            if (_numberLabel != null) _numberLabel.SetTextFormat("No.{0:00}", index + 1);
            _nameLabel.text = e.owned ? e.name : _lockedName;
            _nameLabel.color = e.owned ? e.color : _lockedTextColor;
            _gradeLabel.color = _lockedTextColor;   // "등급 :"(몬스터는 "구분 :")은 회색, 등급 이름만 등급 색
            _gradeLabel.text = ZString.Concat(_tab == MonsterTab ? "구분 : " : "등급 : ", Colored(e.rank, e.color));
            _descLabel.text = e.owned ? DescOf(e.id) : _tab == MonsterTab ? _lockedMonsterDesc : _lockedDesc;

            // 탭과 X에서 아래로 가면 보던 줄로
            SetDown(_diceTab, _cells[index].Button);
            SetDown(_itemTab, _cells[index].Button);
            if (_monsterTab != null) SetDown(_monsterTab, _cells[index].Button);
            SetDown(_closeButton, _cells[index].Button);
        }

        // 말풍선과 같은 문구에서 첫 줄(이름)만 뺀다. 주사위의 눈 구성과 설명 사이는 말풍선보다 더 띄운다
        private string DescOf(string id)
        {
            if (_tab == ItemTab) return SkipLine(ItemInfoText.Full(ItemCatalog.Get(id)));

            string gap = ZString.Concat("<line-height=", _descLineHeight, ">\n</line-height>");
            return _tab == MonsterTab ? MonsterDesc(GameData.GetMonster(id), gap) : SkipLine(DiceInfoText.Build(id)).Replace(TooltipText.Gap, gap);
        }

        // 1루프 능력치 + 특성 이름(최종 보스는 별명) + 설명. 설명은 전투 화면의 말풍선과 같은 곳에서 가져온다
        private static string MonsterDesc(MonsterData d, string gap)
        {
            string stats = TooltipText.Highlight(ZString.Format("체력 {0}  공격력 {1}  치유력 {2}", EnemyStats.Hp(d, 1), EnemyStats.Atk(d, 1), EnemyStats.HealPower(d, 1)));

            BossDebuffData debuff = GameData.GetBossDebuff(d.id);
            string desc = debuff != null ? debuff.desc : d.desc;
            int comma = d.name.IndexOf(',');
            IMonsterEffect effect = MonsterEffectRegistry.Get(d.id);
            string title = comma >= 0 ? d.name.Substring(0, comma) : effect != null ? ZString.Concat("[", effect.EffectName, "]") : "";

            string body = TooltipText.Build(title, desc).Replace(TooltipText.Gap, "\n");
            return body.Length > 0 ? ZString.Concat(stats, gap, body) : stats;
        }

        // "침묵의 심판관, 아바돈" → "아바돈" (전체 이름은 칸보다 길다)
        private static string ShortName(MonsterData d) => d.name.Substring(d.name.IndexOf(',') + 1).Trim();

        private static string Colored(string text, Color color)
            => ZString.Concat("<color=#", ColorUtility.ToHtmlStringRGB(color), ">", text, "</color>");

        private static string SkipLine(string text)
        {
            int end = text.IndexOf('\n');
            return end < 0 ? "" : text.Substring(end + 1);
        }

        private Color ColorOf(Grade grade)
        {
            switch (grade)
            {
                case Grade.Rare: return _rareColor;
                case Grade.Epic: return _epicColor;
                case Grade.Legend: return _legendColor;
                default: return _commonColor;
            }
        }

        private Color ColorOf(MonsterTier tier)
            => tier == MonsterTier.Boss ? _legendColor : tier == MonsterTier.MidBoss ? _epicColor : _commonColor;

        private static string NameOf(MonsterTier tier)
            => tier == MonsterTier.Boss ? "최종 보스" : tier == MonsterTier.MidBoss ? "중간 보스" : "일반";

        private static string NameOf(Grade grade)
        {
            switch (grade)
            {
                case Grade.Rare: return "희귀";
                case Grade.Epic: return "영웅";
                case Grade.Legend: return "전설";
                default: return "일반";
            }
        }

        // ───────────────────────── 단축키 이동 ─────────────────────────

        // 자동 이동은 뒤에 있는 타이틀 버튼을 고를 수 있어 순서를 직접 정한다. 탭 ↔ 목록
        private void RefreshNavigation()
        {
            int count = _entries.Count;
            Button tab = _tab == DiceTab ? _diceTab : _tab == ItemTab ? _itemTab : _monsterTab;
            for (int i = 0; i < count; i++)
                Link(_cells[i].Button, null, null, i > 0 ? _cells[i - 1].Button : tab, i + 1 < count ? _cells[i + 1].Button : null);

            Link(_diceTab, null, _itemTab, null, null);
            Link(_itemTab, _diceTab, _monsterTab != null ? _monsterTab : _closeButton, null, null);
            if (_monsterTab != null) Link(_monsterTab, _itemTab, _closeButton, null, null);
            Link(_closeButton, _monsterTab != null ? _monsterTab : _itemTab, null, null, null);
        }

        private static void Link(Selectable target, Selectable left, Selectable right, Selectable up, Selectable down)
        {
            target.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnLeft = left,
                selectOnRight = right,
                selectOnUp = up,
                selectOnDown = down
            };
        }

        private static void SetDown(Selectable target, Selectable down)
        {
            Navigation nav = target.navigation;
            nav.selectOnDown = down;
            target.navigation = nav;
        }
    }
}
