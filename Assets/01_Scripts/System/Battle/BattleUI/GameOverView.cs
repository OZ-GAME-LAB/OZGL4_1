using Cysharp.Text;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 게임 오버 화면 (UI 가이드 "게임 오버 화면"). RunEndedEvent(패배)를 받으면 열린다.
    /// 걸린 시간·최고 누적 콤보는 런 데이터에 없어서 이 화면이 직접 잰다 (런 시작 ~ 종료, 턴마다 콤보 확인).
    /// 얻은 주사위 목록은 아직 없음 (다음 작업).
    /// 이 스크립트는 항상 켜져 있는 GameOver_Popup에 붙이고, 보이는 부분은 _root로 켜고 끈다.
    /// 작성자: RMS
    /// </summary>
    public sealed class GameOverView : MonoBehaviour
    {
        [SerializeField] private GameObject _root;

        [Header("텍스트 (비워 두면 건너뜀)")]
        [SerializeField] private TMP_Text _finalScoreLabel;
        [SerializeField] private TMP_Text _bestScoreLabel;
        [SerializeField] private GameObject _newBadge;        // 최고 점수 갱신 시 NEW!
        [SerializeField] private TMP_Text _timeLabel;
        [SerializeField] private TMP_Text _maxComboLabel;

        [Header("버튼")]
        [SerializeField] private Button _titleButton;
        [Tooltip("임시: [타이틀로]를 누르면 이 씬을 연다. 시스템 담당의 정식 메서드가 생기면 교체.")]
        [SerializeField] private string _titleSceneName = "00_TitleScene";

        private float _runStartTime;
        private int _maxCombo;

        private void Awake()
        {
            _titleButton.onClick.AddListener(OnTitleClicked);
            _root.SetActive(false);
            _runStartTime = Time.unscaledTime;
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<RunStartedEvent>(OnRunStarted);
            SystemEventBus.Subscribe<TurnResolvedEvent>(OnTurnResolved);
            SystemEventBus.Subscribe<RunEndedEvent>(OnRunEnded);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<RunStartedEvent>(OnRunStarted);
            SystemEventBus.Unsubscribe<TurnResolvedEvent>(OnTurnResolved);
            SystemEventBus.Unsubscribe<RunEndedEvent>(OnRunEnded);
        }

        private void OnRunStarted(in RunStartedEvent e)
        {
            _runStartTime = Time.unscaledTime;
            _maxCombo = 0;
        }

        private void OnTurnResolved(in TurnResolvedEvent e)
        {
            if (Data.Run.HasRun && Data.Run.Current.Combo > _maxCombo) _maxCombo = Data.Run.Current.Combo;
        }

        private void OnRunEnded(in RunEndedEvent e)
        {
            if (e.Completed) return;   // 엔딩까지 마무리한 경우는 엔딩 화면 담당

            if (_finalScoreLabel != null) _finalScoreLabel.SetTextFormat("최종 점수 {0}", e.Score);
            if (_bestScoreLabel != null) _bestScoreLabel.SetTextFormat("최고 점수 {0}", e.HighScore);
            if (_newBadge != null) _newBadge.SetActive(e.IsNewHighScore);

            if (_timeLabel != null)
            {
                int total = Mathf.FloorToInt(Time.unscaledTime - _runStartTime);
                _timeLabel.SetTextFormat("걸린 시간 {0:00}:{1:00}", total / 60, total % 60);
            }
            if (_maxComboLabel != null) _maxComboLabel.SetTextFormat("최고 콤보 {0} COM", _maxCombo);

            _root.SetActive(true);
        }

        private void OnTitleClicked()
        {
            _titleButton.interactable = false;   // 연타 방지
            Data.Run.End();
            SceneManager.LoadScene(_titleSceneName);
        }
    }
}