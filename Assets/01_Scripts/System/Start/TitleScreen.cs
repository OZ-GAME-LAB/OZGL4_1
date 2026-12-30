using Core;
using Cysharp.Text;
using Cysharp.Threading.Tasks;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Run;
using DiceHero.GameSystem.Settings;
using DiceHero.UI.Events;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using DiceHero.GameSystem.Intro;

namespace DiceHero.UI.Title
{
    /// <summary>
    /// 타이틀 화면 (기획서 3-1): 새로 하기 / 이어 하기 / 설정 / 나가기.
    /// - 이어 하기는 저장된 런이 있을 때만 켜진다. 불러오기에 실패하면 타이틀에 머물며 안내만 띄운다.
    /// - 새로 하기는 저장된 런이 있으면 확인 팝업을 먼저 띄운다 (새 런을 시작하면 이전 저장이 지워지므로).
    /// - 게임 씬으로는 RunLaunch에 "새로/이어"만 적어 두고 씬을 넘긴다. 실제 RunFlow 호출은 게임 씬 쪽이 한다.
    /// 화면 배치·그림은 UI 담당이 프리팹으로 만들고, 여기서는 연결만 한다.
    /// </summary>
    public sealed class TitleScreen : MonoBehaviour
    {
        private const int GameDataWaitFrames = 300;   // 약 5초 (60fps 기준) 기다려도 준비가 안 되면 안내
        [Header("연출 (비워 두면 연출 없이 바로 시작)")]
        [SerializeField] private TitleIntroAnimator _intro;

        [Header("메뉴 버튼")]
        [SerializeField] private Button _newGameButton;
        [SerializeField] private Button _continueButton;
        [SerializeField] private Button _settingsButton;
        [SerializeField] private Button _quitButton;
        [Tooltip("도감 버튼 (비워 두면 없음). 여는 것은 버튼의 On Click이 하고, 여기서는 다른 메뉴와 같이 잠그고 풀기만 한다.")]
        [SerializeField] private Button _codexButton;

        [Header("새로 하기 확인 팝업 (비워 두면 바로 시작)")]
        [SerializeField] private GameObject _confirmPanel;
        [SerializeField] private Button _confirmYesButton;
        [SerializeField] private Button _confirmNoButton;

        [Header("선택 항목")]
        [SerializeField] private TMP_Text _noticeLabel;       // 오류/안내 문구
        [SerializeField] private TMP_Text _versionLabel;      // "v0.1.0"
        [SerializeField] private GameObject _settingsPanel;   // 있으면 설정 버튼에서 같이 켠다

        [Header("씬")]
        [SerializeField] private string _gameSceneName = "01_GameScene";   // Build Settings에 등록 필요

        [Header("캐릭터 선택 (비워 두면 선택 없이 기본 시작 값으로 시작)")]
        [SerializeField] private CharacterSelectPanel _characterSelect;

        [Header("인트로 (비워 두면 건너뜀)")]
        [SerializeField] private IntroPlayer _introPlayer;
        [SerializeField] private StoryVisualSet _introVisuals;
        [SerializeField] private bool _introOnlyFirstTime;   // 켜면 처음 한 번만 재생

        private bool _introPlaying;
        private bool _busy;

        private void Awake()
        {
            if (_newGameButton == null || _continueButton == null || _settingsButton == null || _quitButton == null)
            {
                Utils.LogError("[Title] 메뉴 버튼 4개를 모두 연결해 주세요.");
                enabled = false;
                return;
            }

            if (_confirmPanel != null) _confirmPanel.SetActive(false);
            if (_noticeLabel != null) _noticeLabel.gameObject.SetActive(false);
            if (_versionLabel != null) _versionLabel.SetTextFormat("v{0}", Application.version);
        }

        private void OnEnable()
        {
            if (_newGameButton == null) return;   // Awake에서 연결 누락으로 꺼진 경우
            _newGameButton.onClick.AddListener(OnNewGameClicked);
            _continueButton.onClick.AddListener(OnContinueClicked);
            _settingsButton.onClick.AddListener(OnSettingsClicked);
            _quitButton.onClick.AddListener(OnQuitClicked);
            if (_confirmYesButton != null) _confirmYesButton.onClick.AddListener(OnConfirmYes);
            if (_confirmNoButton != null) _confirmNoButton.onClick.AddListener(OnConfirmNo);
        }

        private void OnDisable()
        {
            if (_newGameButton == null) return;
            _newGameButton.onClick.RemoveListener(OnNewGameClicked);
            _continueButton.onClick.RemoveListener(OnContinueClicked);
            _settingsButton.onClick.RemoveListener(OnSettingsClicked);
            _quitButton.onClick.RemoveListener(OnQuitClicked);
            if (_confirmYesButton != null) _confirmYesButton.onClick.RemoveListener(OnConfirmYes);
            if (_confirmNoButton != null) _confirmNoButton.onClick.RemoveListener(OnConfirmNo);
        }

        private async UniTaskVoid Start()
        {
            SetMenuInteractable(false);   // 데이터가 준비되기 전에는 누를 수 없게

            var token = this.GetCancellationTokenOnDestroy();

            // 연출을 먼저 시작해 두고, 그동안 데이터 준비를 같이 기다린다
            _introPlaying = _intro != null;
            UniTask intro = _intro != null ? _intro.PlayAsync(token) : UniTask.CompletedTask;

            for (int i = 0; i < GameDataWaitFrames && !GameData.IsReady; i++)
                await UniTask.Yield(PlayerLoopTiming.Update, token);

            await intro;                  // 버튼이 다 나타난 뒤에야 누를 수 있게
            _introPlaying = false;
            if (token.IsCancellationRequested) return;

            if (!GameData.IsReady)
            {
                Utils.LogError("[Title] GameData가 준비되지 않았습니다 (GameDataLoader/Database 연결 확인).");
                ShowNotice("데이터를 불러오지 못했습니다.");
                _quitButton.interactable = true;   // 나가기만 허용
                return;
            }

            Refresh();   // 이때 첫 버튼이 선택되고 단축키 들어올리기도 이때부터 시작
        }

        /// <summary>저장 여부에 맞게 버튼 상태를 다시 맞춘다.</summary>
        public void Refresh()
        {
            if (_busy || _introPlaying) return;

            bool ready = GameData.IsReady;
            _newGameButton.interactable = ready;
            _continueButton.interactable = ready && SaveManager.HasRunSave;
            _settingsButton.interactable = true;
            if (_codexButton != null) _codexButton.interactable = ready;
            _quitButton.interactable = true;

            // 키보드/패드 조작용 첫 선택 (이어 하기가 가능하면 그쪽을 먼저)
            Button first = _continueButton.interactable ? _continueButton : _newGameButton;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(first.gameObject);
        }

        // ================= 버튼 =================

        private void OnNewGameClicked()
        {
            if (_busy) return;

            if (_confirmPanel != null && SaveManager.HasRunSave)
            {
                SetConfirmVisible(true);   // "저장된 기록이 지워집니다" 확인
                return;
            }
            StartNewGame();
        }

        private void OnConfirmYes()
        {
            SetConfirmVisible(false);
            StartNewGame();
        }

        private void OnConfirmNo() => SetConfirmVisible(false);

        private void OnContinueClicked()
        {
            if (_busy) return;

            // 불러오기 성공 시 Data.Run.Current가 저장된 런으로 바뀐다. 검사에 실패하면 false.
            if (!SaveManager.TryLoadRun(out var pending))
            {
                Utils.LogWarning("[Title] 저장된 런을 불러오지 못했습니다.");
                ShowNotice("저장 데이터를 불러올 수 없습니다. 새로 하기를 선택해 주세요.");
                Refresh();
                return;
            }

            RunLaunch.RequestContinue(pending);
            LoadGameScene().Forget();
        }

        private void OnSettingsClicked()
        {
            if (_busy) return;
            if (_settingsPanel != null) _settingsPanel.SetActive(true);
            UIEventBus.Publish(new SettingsOpenRequestedEvent());
        }

        private void OnQuitClicked()
        {
            if (_busy) return;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            GameSettings.QuitGame();
#endif
        }

        // ================= 내부 =================

        private void StartNewGame() => StartNewGameAsync().Forget();

        private async UniTaskVoid StartNewGameAsync()
        {
            // 캐릭터 선택: 선택하기를 누르면 (반짝 연출 뒤에) 결과가 오고, 돌아가기면 null → 타이틀로 복귀.
            // 이전 런 저장은 RunFlow.Begin에서야 지워지므로, 여기서 돌아가도 기록은 그대로다.
            CharacterStartStats? character = null;
            if (_characterSelect != null && _characterSelect.HasCharacters)
            {
                _busy = true;
                SetMenuInteractable(false);
                character = await _characterSelect.OpenAsync(this.GetCancellationTokenOnDestroy());
                if (this == null) return;
                if (character == null)
                {
                    _busy = false;
                    Refresh();
                    return;
                }
            }

            if (_introPlayer != null && !GameSettings.IntroAutoSkip && !(_introOnlyFirstTime && IntroPlayer.HasSeen))
            {
                _busy = true;
                SetMenuInteractable(false);
                // 게임 씬이 열릴 때까지 검은 화면으로 덮어 둔다 (안 그러면 불러오는 동안 캐릭터 선택창이 다시 보인다)
                await _introPlayer.PlayAsync(StoryType.Intro, _introVisuals, this.GetCancellationTokenOnDestroy(), keepCovered: true);
                IntroPlayer.MarkSeen();
            }
            RunLaunch.RequestNewGame(character);
            LoadGameScene().Forget();
        }

        private async UniTaskVoid LoadGameScene()
        {
            if (!Application.CanStreamedLevelBeLoaded(_gameSceneName))
            {
                RunLaunch.Clear();
                Utils.LogError(ZString.Format("[Title] 씬 '{0}'을 불러올 수 없습니다 (Build Settings 등록 확인).", _gameSceneName));
                ShowNotice("게임 화면을 불러올 수 없습니다.");
                _busy = false;
                if (_introPlayer != null) _introPlayer.Hide();
                if (_characterSelect != null) _characterSelect.Close();
                Refresh();
                return;
            }

            _busy = true;
            SetMenuInteractable(false);
            await SceneManager.LoadSceneAsync(_gameSceneName);   // 로드가 끝나면 이 오브젝트는 사라지므로 이후엔 아무것도 만지지 않는다
        }

        private void SetMenuInteractable(bool on)
        {
            _newGameButton.interactable = on;
            _continueButton.interactable = on;
            _settingsButton.interactable = on;
            if (_codexButton != null) _codexButton.interactable = on;
            _quitButton.interactable = on;
        }

        private void SetConfirmVisible(bool visible)
        {
            _confirmPanel.SetActive(visible);
            _newGameButton.interactable = !visible;
            _continueButton.interactable = !visible && SaveManager.HasRunSave;
            _settingsButton.interactable = !visible;
            if (_codexButton != null) _codexButton.interactable = !visible;
            _quitButton.interactable = !visible;

            if (EventSystem.current == null) return;
            GameObject next = visible
                ? (_confirmNoButton != null ? _confirmNoButton.gameObject : null)   // 실수로 지우지 않도록 기본 선택은 "아니오"
                : _newGameButton.gameObject;
            if (next != null) EventSystem.current.SetSelectedGameObject(next);
        }

        private void ShowNotice(string message)
        {
            if (_noticeLabel == null) return;
            _noticeLabel.text = message;   // 고정 문구라 문자열 조합이 없다
            _noticeLabel.gameObject.SetActive(true);
        }
    }
}
