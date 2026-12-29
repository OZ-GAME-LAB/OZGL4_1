using System;
using System.Collections.Generic;
using Core;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Flow;
using DiceHero.GameSystem.Settings;
using DiceHero.UI.Events;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DiceHero.UI.Settings
{
    /// <summary>
    /// 설정창. 위쪽 탭(소리 / 화면 / 게임)을 누르면 아래 스크롤이 그 구역으로 부드럽게 이동하고,
    /// 스크롤을 직접 내리면 지금 보이는 구역의 탭이 켜진다.
    ///
    /// 열기 : SettingsOpenRequestedEvent (Esc, 타이틀의 [설정], 게임 화면의 설정 버튼 → RequestOpen)
    ///        꺼져 있는 창은 이벤트를 받을 수 없으므로 정적 구독이 씬에서 이 창을 찾아 켠다. 씬에 하나만 두면 된다.
    /// 닫기 : GameSettings.RequestClose() (닫기 버튼, Esc) → 저장 후 SettingsCloseRequestedEvent → 창을 끈다.
    /// 열려 있는 동안 게임을 멈춘다 (GameSpeed.SetPaused). 이 창의 연출은 멈춤과 상관없이 돈다.
    ///
    /// 단축키 이동 순서는 RefreshNavigation이 정한다 (탭에서 아래 = 그 구역의 첫 칸, 칸끼리는 보이는 순서대로).
    ///
    /// 화면 구성은 Settings_Popup 프리팹에서 직접 고친다. 비워 둔 칸은 그 기능만 빠진다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SettingsPopupView : MonoBehaviour
    {
        [Serializable]
        public sealed class Section
        {
            public Button tab;
            [Tooltip("탭 안쪽 색판. 탭 버튼의 Image는 고른 탭의 금색 테두리로 쓴다.")]
            public Image tabFill;
            [Tooltip("이 구역의 제목. 탭을 누르면 이 줄이 스크롤 맨 위로 온다.")]
            public RectTransform header;
        }

        [Header("창")]
        [SerializeField] private RectTransform _window;
        [SerializeField] private Button _closeButton;
        [SerializeField] private float _popSeconds = 0.15f;

        [Header("탭 + 스크롤")]
        [SerializeField] private ScrollRect _scroll;
        [SerializeField] private Section[] _sections = Array.Empty<Section>();
        [Tooltip("고른 탭의 테두리 색. 탭 아래의 선(Tab_Line)과 같은 색으로 둔다.")]
        [SerializeField] private Color _tabBorderColor = new Color32(0xE6, 0xAD, 0x40, 0xFF);
        [SerializeField] private Color _tabFillOnColor = new Color32(0x65, 0x54, 0x7A, 0xFF);
        [SerializeField] private Color _tabFillOffColor = new Color32(0x2E, 0x24, 0x38, 0xFF);
        [Tooltip("선택된 탭의 글자 색.")]
        [SerializeField] private Color _tabTextOnColor = new Color(1f, 0.82f, 0.4f, 1f);
        [Tooltip("선택되지 않은 탭의 글자 색.")]
        [SerializeField] private Color _tabTextDimColor = new Color32(0xA8, 0x9C, 0xB4, 0xFF);
        [Tooltip("두 번째 구역부터(화면, 게임) 제목 위에 더할 빈 공간. 실행할 때 적용된다.")]
        [SerializeField] private float _sectionGap = 10f;
        [Tooltip("탭을 눌렀을 때 스크롤이 이동하는 시간 (초).")]
        [SerializeField] private float _scrollSeconds = 0.25f;
        [Tooltip("구역 제목 위에 남길 여백.")]
        [SerializeField] private float _headerTopPadding = 4f;

        [Header("소리")]
        [SerializeField] private Slider _masterSlider;
        [SerializeField] private Slider _bgmSlider;
        [SerializeField] private Slider _sfxSlider;
        [SerializeField] private TMP_Text _masterValue;
        [SerializeField] private TMP_Text _bgmValue;
        [SerializeField] private TMP_Text _sfxValue;

        [Header("화면")]
        [SerializeField] private SettingsStepper _resolution;

        [Header("게임")]
        [SerializeField] private SettingsStepper _gameSpeed;
        [SerializeField] private SettingsStepper _introSkip;
        [SerializeField] private SettingsStepper _tutorialSkip;
        [SerializeField] private Button _creditsButton;
        [SerializeField] private Button _toTitleButton;
        [SerializeField] private Button _quitButton;
        [Tooltip("크레딧 화면. 비어 있으면 [크레딧]을 누를 수 없다.")]
        [SerializeField] private GameObject _creditsPanel;

        [Header("확인창 (타이틀로 / 게임 종료)")]
        [SerializeField] private GameObject _confirmPopup;
        [SerializeField] private TMP_Text _confirmMessage;
        [SerializeField] private Button _confirmYes;
        [SerializeField] private Button _confirmNo;

        [Header("문구")]
        [SerializeField] private string _onLabel = "켜짐";
        [SerializeField] private string _offLabel = "꺼짐";
        [SerializeField] private string _toTitleMessage = "타이틀로 돌아갈까요?\n지금 전투는 마지막 저장 지점부터\n이어 할 수 있습니다.";
        [SerializeField] private string _quitMessage = "게임을 종료할까요?";

        private const float TabBorder = 2f;   // 고른 탭의 테두리와 탭 아래 선의 두께

        private static readonly string[] SpeedLabels = { "1배", "1.5배", "2배", "4배" };

        private string[] _toggleLabels;
        private string[] _resolutionLabels;
        private Action _confirmAction;
        private bool _bound;
        private bool _refreshing;
        private TMP_Text[] _tabTexts = Array.Empty<TMP_Text>();

        private float _scrollFrom;
        private float _scrollTo;
        private float _scrollT = 1f;   // 1이면 이동 중이 아님
        private GameObject _lastSelected;
        private readonly List<Selectable> _rows = new List<Selectable>(16);   // 단축키로 갈 수 있는 칸 (위에서 아래 순서)
        private readonly List<Selectable> _rowBuffer = new List<Selectable>(8);

        // ───────────────────────── 열기 (정적) ─────────────────────────

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            // 에디터에서 플레이할 때마다 이벤트 버스가 비워지므로 매번 다시 구독한다 (중복 구독은 버스가 막는다)
            UIEventBus.Subscribe<SettingsOpenRequestedEvent>(OnOpenRequested);
        }

        private static void OnOpenRequested(in SettingsOpenRequestedEvent e)
        {
            var view = FindFirstObjectByType<SettingsPopupView>(FindObjectsInactive.Include);
            if (view == null)
            {
                Utils.LogWarning("[Settings] 씬에 설정창(SettingsPopupView)이 없습니다.");
                return;
            }
            view.gameObject.SetActive(true);
        }

        /// <summary>설정 버튼의 OnClick에 연결한다. Esc와 같은 이벤트로 열어야 단축키 상태가 맞는다.</summary>
        public void RequestOpen() => UIEventBus.Publish(new SettingsOpenRequestedEvent());

        // ───────────────────────── 수명 ─────────────────────────

        private void Awake() => Bind();

        private void OnEnable()
        {
            SystemEventBus.Subscribe<SettingsCloseRequestedEvent>(OnCloseRequested);
            SystemEventBus.Subscribe<DisplayChangedEvent>(OnDisplayChanged);

            GameSpeed.SetPaused(true);
            if (_confirmPopup != null) _confirmPopup.SetActive(false);
            _lastSelected = null;

            RefreshAll();
            JumpToSection(0);
            PlayOpen();
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<SettingsCloseRequestedEvent>(OnCloseRequested);
            SystemEventBus.Unsubscribe<DisplayChangedEvent>(OnDisplayChanged);
            GameSpeed.SetPaused(false);
            if (_window != null) _window.DOKill();
        }

        private void OnCloseRequested(in SettingsCloseRequestedEvent e) => gameObject.SetActive(false);

        private void OnDisplayChanged(in DisplayChangedEvent e) => RefreshDisplay();

        private void PlayOpen()
        {
            if (_window == null || _popSeconds <= 0f) return;
            _window.DOKill();
            _window.localScale = Vector3.one * 0.9f;
            _window.DOScale(1f, _popSeconds).SetEase(Ease.OutBack).SetUpdate(true).SetLink(gameObject);   // 게임이 멈춰 있어도 돈다
        }

        // ───────────────────────── 연결 ─────────────────────────

        private void Bind()
        {
            if (_bound) return;
            _bound = true;

            _toggleLabels = new[] { _offLabel, _onLabel };
            _resolutionLabels = new string[GameSettings.ResolutionCount];
            for (int i = 0; i < _resolutionLabels.Length; i++)
            {
                Vector2Int r = GameSettings.GetResolution(i);
                _resolutionLabels[i] = r.x + " x " + r.y;   // 픽셀 글꼴에 × 글자가 없어 영문 x를 쓴다
            }

            if (_closeButton != null) _closeButton.onClick.AddListener(GameSettings.RequestClose);

            _tabTexts = new TMP_Text[_sections.Length];
            for (int i = 0; i < _sections.Length; i++)
                if (_sections[i].tab != null) _tabTexts[i] = _sections[i].tab.GetComponentInChildren<TMP_Text>(true);
            ApplySectionGaps();

            for (int i = 0; i < _sections.Length; i++)
            {
                int index = i;
                if (_sections[i].tab != null) _sections[i].tab.onClick.AddListener(() => ScrollToSection(index));
            }

            BindSlider(_masterSlider, AudioChannel.Master);
            BindSlider(_bgmSlider, AudioChannel.Bgm);
            BindSlider(_sfxSlider, AudioChannel.Vfx);

            if (_resolution != null) _resolution.Changed += i => GameSettings.SetResolution(i);
            if (_gameSpeed != null) _gameSpeed.Changed += i => GameSettings.SetGameSpeedIndex(i);
            if (_introSkip != null) _introSkip.Changed += i => GameSettings.SetIntroAutoSkip(i == 1);
            if (_tutorialSkip != null) _tutorialSkip.Changed += i => GameSettings.SetTutorialAutoSkip(i == 1);

            if (_creditsButton != null) _creditsButton.onClick.AddListener(OnCredits);
            if (_toTitleButton != null) _toTitleButton.onClick.AddListener(() => Confirm(_toTitleMessage, GoToTitle));
            if (_quitButton != null) _quitButton.onClick.AddListener(() => Confirm(_quitMessage, GameSettings.QuitGame));

            if (_confirmYes != null) _confirmYes.onClick.AddListener(OnConfirmYes);
            if (_confirmNo != null) _confirmNo.onClick.AddListener(CloseConfirm);
        }

        private void BindSlider(Slider slider, AudioChannel channel)
        {
            if (slider == null) return;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;
            slider.onValueChanged.AddListener(v =>
            {
                if (_refreshing) return;
                GameSettings.SetVolume(channel, v);
                SetPercent(channel, v);
            });
        }

        // ───────────────────────── 값 채우기 ─────────────────────────

        private void RefreshAll()
        {
            _refreshing = true;
            SetSlider(_masterSlider, AudioChannel.Master);
            SetSlider(_bgmSlider, AudioChannel.Bgm);
            SetSlider(_sfxSlider, AudioChannel.Vfx);

            if (_gameSpeed != null) _gameSpeed.Setup(SpeedLabels, GameSettings.GameSpeedIndex);
            if (_introSkip != null) _introSkip.Setup(_toggleLabels, GameSettings.IntroAutoSkip ? 1 : 0);
            if (_tutorialSkip != null) _tutorialSkip.Setup(_toggleLabels, GameSettings.TutorialAutoSkip ? 1 : 0);
            _refreshing = false;

            RefreshDisplay();

            // 타이틀에서는 [타이틀로]를 숨긴다 (게임 흐름이 있는 씬에서만 보임)
            if (_toTitleButton != null)
                _toTitleButton.transform.parent.gameObject.SetActive(FindFirstObjectByType<GameFlowCoordinator>() != null);
            if (_creditsButton != null) _creditsButton.interactable = _creditsPanel != null;
            if (_creditsPanel != null) _creditsPanel.SetActive(false);
            RefreshNavigation();
        }

        private void RefreshDisplay()
        {
            if (_resolution != null)
            {
                _resolution.Setup(_resolutionLabels, GameSettings.ResolutionIndex, GameSettings.IsResolutionAvailable);
            }
            RefreshNavigation();   // 해상도가 잠기면 건너뛰어야 한다
        }

        // ───────────────────────── 단축키 이동 순서 ─────────────────────────

        // 자동(Automatic)은 위치만 보고 골라서 슬라이더를 건너뛰거나 창 뒤의 버튼을 고른다. 그래서 순서를 직접 잇는다.
        // 숨겨진 칸(타이틀의 [타이틀로])과 잠긴 칸은 건너뛴다. 좌우를 비워 두면 슬라이더와 설정 줄은 좌우로 값을 바꾼다.
        private void RefreshNavigation()
        {
            if (_scroll == null || _scroll.content == null) return;

            _rows.Clear();
            foreach (Transform row in _scroll.content)
            {
                row.GetComponentsInChildren(false, _rowBuffer);
                for (int i = 0; i < _rowBuffer.Count; i++)
                    if (CanNavigate(_rowBuffer[i])) _rows.Add(_rowBuffer[i]);
            }
            _rowBuffer.Clear();

            for (int i = 0; i < _rows.Count; i++)
                Link(_rows[i], i > 0 ? _rows[i - 1] : TabAt(0), i + 1 < _rows.Count ? _rows[i + 1] : null, null, null);

            for (int i = 0; i < _sections.Length; i++)
                Link(TabAt(i), _closeButton, FirstRowOf(i), TabAt(i - 1), TabAt(i + 1));

            Link(_closeButton, null, TabAt(_sections.Length - 1), TabAt(_sections.Length - 1), null);
        }

        // 화살표(Prev / Next)처럼 Navigation이 None인 것은 단축키 대상이 아니다
        private static bool CanNavigate(Selectable s) =>
            s != null && s.gameObject.activeInHierarchy && s.interactable && s.navigation.mode != Navigation.Mode.None;

        private Selectable TabAt(int index) => (uint)index < (uint)_sections.Length ? _sections[index].tab : null;

        // 구역 제목보다 아래에 있는 첫 칸
        private Selectable FirstRowOf(int section)
        {
            RectTransform header = _sections[section].header;
            if (header == null) return _rows.Count > 0 ? _rows[0] : null;

            for (int i = 0; i < _rows.Count; i++)
                if (RowIndex(_rows[i].transform) > RowIndex(header)) return _rows[i];
            return null;
        }

        // 이 오브젝트가 들어 있는 줄이 콘텐츠에서 몇 번째인지
        private int RowIndex(Transform t)
        {
            while (t.parent != null && t.parent != _scroll.content) t = t.parent;
            return t.GetSiblingIndex();
        }

        private static void Link(Selectable s, Selectable up, Selectable down, Selectable left, Selectable right)
        {
            if (s == null) return;
            s.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = up,
                selectOnDown = down,
                selectOnLeft = left,
                selectOnRight = right
            };
        }

        private void SetSlider(Slider slider, AudioChannel channel)
        {
            float v = GameSettings.GetVolume(channel);
            if (slider != null) slider.SetValueWithoutNotify(v);
            SetPercent(channel, v);
        }

        private void SetPercent(AudioChannel channel, float v)
        {
            TMP_Text text = channel == AudioChannel.Master ? _masterValue : channel == AudioChannel.Bgm ? _bgmValue : _sfxValue;
            if (text != null) text.text = Mathf.RoundToInt(v * 100f) + "%";
        }

        // ───────────────────────── 버튼 ─────────────────────────

        private void OnCredits()
        {
            if (_creditsPanel != null) _creditsPanel.SetActive(true);
        }

        private void GoToTitle()
        {
            GameSettings.Save();
            GameSpeed.SetPaused(false);   // 씬이 바뀌기 전에 풀어 둔다
            var flow = FindFirstObjectByType<GameFlowCoordinator>();
            if (flow != null) flow.ReturnToTitle();
        }

        private void Confirm(string message, Action onYes)
        {
            if (_confirmPopup == null) { onYes?.Invoke(); return; }
            _confirmAction = onYes;
            if (_confirmMessage != null) _confirmMessage.text = message.Replace("\\n", "\n");
            _confirmPopup.SetActive(true);
        }

        private void OnConfirmYes()
        {
            Action action = _confirmAction;
            CloseConfirm();
            action?.Invoke();
        }

        private void CloseConfirm()
        {
            _confirmAction = null;
            if (_confirmPopup != null) _confirmPopup.SetActive(false);
        }

        // ───────────────────────── 탭 / 스크롤 ─────────────────────────

        private void Update()
        {
            if (_scroll == null || _scroll.content == null) return;
            RectTransform content = _scroll.content;

            if (_scrollT < 1f)
            {
                _scrollT = _scrollSeconds > 0f ? Mathf.Min(1f, _scrollT + Time.unscaledDeltaTime / _scrollSeconds) : 1f;
                float t = 1f - (1f - _scrollT) * (1f - _scrollT);   // 끝에서 느려진다
                Vector2 p = content.anchoredPosition;
                p.y = Mathf.Lerp(_scrollFrom, _scrollTo, t);
                content.anchoredPosition = p;
                _scroll.StopMovement();
            }

            FollowKeyboardSelection();
            UpdateTabs();
        }

        /// <summary>탭을 눌렀을 때: 그 구역 제목이 맨 위에 오도록 부드럽게 이동.</summary>
        public void ScrollToSection(int index)
        {
            if (!TryGetSectionOffset(index, out float y)) return;
            ScrollTo(y);
        }

        private void JumpToSection(int index)
        {
            if (_scroll == null || _scroll.content == null) return;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            if (!TryGetSectionOffset(index, out float y)) y = 0f;
            Vector2 p = _scroll.content.anchoredPosition;
            p.y = ClampScroll(y);
            _scroll.content.anchoredPosition = p;
            _scrollT = 1f;
            UpdateTabs();
        }

        private void ScrollTo(float y)
        {
            _scrollFrom = _scroll.content.anchoredPosition.y;
            _scrollTo = ClampScroll(y);
            _scrollT = Mathf.Approximately(_scrollFrom, _scrollTo) ? 1f : 0f;
        }

        private bool TryGetSectionOffset(int index, out float y)
        {
            y = 0f;
            if (_scroll == null || (uint)index >= (uint)_sections.Length || _sections[index].header == null) return false;
            // 간격(빈 공간)은 건너뛰고 제목 글자가 맨 위에 오게 한다
            y = TopInContent(_sections[index].header) + GapOf(index) - _headerTopPadding;
            return true;
        }

        private float GapOf(int index) => index > 0 ? Mathf.Max(0f, _sectionGap) : 0f;

        // 두 번째 구역부터 제목 줄을 간격만큼 키우고, 제목 글자는 아래쪽에 그대로 둔다 (위가 빈 공간이 됨)
        private void ApplySectionGaps()
        {
            for (int i = 1; i < _sections.Length; i++)
            {
                RectTransform header = _sections[i].header;
                float gap = GapOf(i);
                if (header == null || gap <= 0f) continue;

                if (!header.TryGetComponent(out LayoutElement le))
                {
                    le = header.gameObject.AddComponent<LayoutElement>();
                    le.minHeight = le.preferredHeight = header.rect.height;
                }
                le.minHeight += gap;
                le.preferredHeight += gap;

                foreach (Transform child in header)
                {
                    var rt = (RectTransform)child;
                    if (rt.anchorMin.y <= 0f && rt.anchorMax.y >= 1f)   // 위아래로 늘어나는 것(제목 글자)만 위를 비운다
                        rt.offsetMax = new Vector2(rt.offsetMax.x, rt.offsetMax.y - gap);
                }
            }
        }

        // 콘텐츠 맨 위에서 이 오브젝트 윗변까지의 거리 (아래로 갈수록 커진다)
        private float TopInContent(RectTransform target)
        {
            RectTransform content = _scroll.content;
            Vector3 top = target.TransformPoint(new Vector3(0f, target.rect.yMax, 0f));
            return -(content.InverseTransformPoint(top).y - content.rect.yMax);
        }

        private float BottomInContent(RectTransform target)
        {
            RectTransform content = _scroll.content;
            Vector3 bottom = target.TransformPoint(new Vector3(0f, target.rect.yMin, 0f));
            return -(content.InverseTransformPoint(bottom).y - content.rect.yMax);
        }

        private float MaxScroll
        {
            get
            {
                RectTransform viewport = _scroll.viewport != null ? _scroll.viewport : (RectTransform)_scroll.transform;
                return Mathf.Max(0f, _scroll.content.rect.height - viewport.rect.height);
            }
        }

        private float ClampScroll(float y) => Mathf.Clamp(y, 0f, MaxScroll);

        // 지금 맨 위에 보이는 구역의 탭을 켠다 (끝까지 내리면 마지막 탭)
        private void UpdateTabs()
        {
            if (_sections.Length == 0 || _scroll == null) return;
            float current = _scrollT < 1f ? _scrollTo : _scroll.content.anchoredPosition.y;

            int active = 0;
            if (current >= MaxScroll - 1f && MaxScroll > 0f) active = _sections.Length - 1;
            else
            {
                for (int i = 0; i < _sections.Length; i++)
                    if (TryGetSectionOffset(i, out float y) && y <= current + 8f) active = i;
            }

            for (int i = 0; i < _sections.Length; i++) PaintTab(i, i == active);
        }

        // 도감 탭과 같은 폴더 모양. 고른 탭만 색판이 아래 선까지 덮어 내용과 이어져 보인다
        private void PaintTab(int index, bool on)
        {
            Button tab = _sections[index].tab;
            if (tab == null || tab.targetGraphic == null) return;
            tab.targetGraphic.color = on ? _tabBorderColor : Color.clear;

            Image fill = _sections[index].tabFill;
            if (fill != null)
            {
                fill.color = on ? _tabFillOnColor : _tabFillOffColor;
                fill.rectTransform.offsetMin = new Vector2(TabBorder, on ? 0f : TabBorder);
            }

            if (index < _tabTexts.Length && _tabTexts[index] != null) _tabTexts[index].color = on ? _tabTextOnColor : _tabTextDimColor;
        }

        // 키보드로 고른 줄이 스크롤 밖이면 보이는 곳까지 옮긴다
        private void FollowKeyboardSelection()
        {
            var es = EventSystem.current;
            GameObject sel = es != null ? es.currentSelectedGameObject : null;
            if (sel == _lastSelected) return;
            _lastSelected = sel;
            if (sel == null || !sel.transform.IsChildOf(_scroll.content)) return;

            // 줄 단위(콘텐츠 바로 아래 자식)로 본다
            Transform row = sel.transform;
            while (row.parent != null && row.parent != _scroll.content) row = row.parent;
            var rect = (RectTransform)row;

            RectTransform viewport = _scroll.viewport != null ? _scroll.viewport : (RectTransform)_scroll.transform;
            float current = _scroll.content.anchoredPosition.y;
            float top = TopInContent(rect);
            float bottom = BottomInContent(rect);

            if (top < current) ScrollTo(top - _headerTopPadding);
            else if (bottom > current + viewport.rect.height) ScrollTo(bottom - viewport.rect.height + _headerTopPadding);
        }
    }
}
