using System.Collections.Generic;
using Core;
using Cysharp.Text;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.UI.Common;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 게임 오버 화면 (UI 가이드 "게임 오버 화면"). RunEndedEvent(패배)를 받으면 열린다.
    /// 표시 값은 전부 SaveManager.LastResult(데이터 쪽이 게임 오버 때 남기는 기록)에서 읽는다.
    ///   걸린 시간 / 이전 최고 점수 / 최종 점수 / NEW! / 최고 누적 콤보 / 얻은 주사위(아이콘만, 종류별 하나, 버린 것 포함)
    /// 시간·콤보는 런에 저장되므로 이어 하기를 해도 이어진다.
    /// 이 스크립트는 항상 켜져 있는 GameOver_Popup에 붙이고, 보이는 부분은 _root로 켜고 끈다.
    /// 작성자: RMS (기록 연결: EKT)
    /// </summary>
    public sealed class GameOverView : MonoBehaviour
    {
        [SerializeField] private GameObject _root;

        [Header("텍스트 (비워 두면 건너뜀)")]
        [SerializeField] private TMP_Text _finalScoreLabel;
        [SerializeField] private TMP_Text _bestScoreLabel;   // 이전 최고 점수 (이번 판 전 기록)
        [SerializeField] private GameObject _newBadge;        // 최종 점수가 이전 최고 점수를 넘으면 NEW!
        [SerializeField] private TMP_Text _timeLabel;
        [SerializeField] private TMP_Text _maxComboLabel;

        [Header("얻은 주사위 (아이콘만, 셋 중 하나라도 비우면 목록 생략)")]
        [SerializeField] private DiceIconLibrary _diceIcons;  // 04_Art/UI/SO/DiceIconLibrary
        [SerializeField] private Transform _diceListRoot;     // 아이콘이 들어갈 부모 (Grid Layout Group 권장)
        [SerializeField] private Image _diceIconTemplate;     // 꺼 둔 아이콘 1개 (복사해서 씀)

        [Header("버튼")]
        [SerializeField] private Button _titleButton;
        [Tooltip("임시: [타이틀로]를 누르면 이 씬을 연다. 시스템 담당의 정식 메서드가 생기면 교체.")]
        [SerializeField] private string _titleSceneName = "00_TitleScene";

        private readonly List<Image> _spawnedIcons = new List<Image>();

        private void Awake()
        {
            _titleButton.onClick.AddListener(OnTitleClicked);
            _root.SetActive(false);
            if (_diceIconTemplate != null) _diceIconTemplate.gameObject.SetActive(false);

            // 배치 확인용으로 넣어 둔 아이콘은 실행할 때 모두 숨긴다 (얻은 주사위만 보이게)
            if (_diceListRoot != null)
                foreach (Transform child in _diceListRoot) child.gameObject.SetActive(false);
        }

        private void OnEnable() => SystemEventBus.Subscribe<RunEndedEvent>(OnRunEnded);
        private void OnDisable() => SystemEventBus.Unsubscribe<RunEndedEvent>(OnRunEnded);

        private void OnRunEnded(in RunEndedEvent e)
        {
            if (e.Completed) return;   // 엔딩까지 마무리한 경우는 엔딩 화면 담당

            RunResult r = SaveManager.LastResult;   // RunEndedEvent보다 먼저 채워진다
            if (r == null)
            {
                Utils.LogWarning("[GameOverView] 게임 오버 기록(SaveManager.LastResult)이 없습니다.");
                return;
            }

            if (_finalScoreLabel != null) _finalScoreLabel.SetTextFormat("최종 점수 {0}", r.Score);
            if (_bestScoreLabel != null) _bestScoreLabel.SetTextFormat("최고 점수 {0}", r.PreviousBest);
            if (_newBadge != null) _newBadge.SetActive(r.IsNewRecord);
            if (_timeLabel != null) _timeLabel.SetTextFormat("걸린 시간 {0}", r.PlayTimeText);
            if (_maxComboLabel != null) _maxComboLabel.SetTextFormat("최고 콤보 {0} COM", r.MaxCombo);
            ShowObtainedDice(r.ObtainedDiceIds);

            DiceEffectPresenter.WhenDeathShown(() => { if (this != null) _root.SetActive(true); });   // 희생 주사위로 쓰러졌으면 그 연출이 끝난 뒤에
        }

        // 처음 얻은 순서대로 아이콘을 깐다 (같은 주사위를 여러 번 얻어도 종류별로 하나만)
        private void ShowObtainedDice(IReadOnlyList<string> diceIds)
        {
            ClearIcons();
            if (_diceIcons == null || _diceListRoot == null || _diceIconTemplate == null) return;

            var shown = new HashSet<string>();
            for (int i = 0; i < diceIds.Count; i++)
            {
                if (!shown.Add(diceIds[i])) continue;   // 이미 보여 준 종류

                Image icon = Instantiate(_diceIconTemplate, _diceListRoot);
                icon.sprite = _diceIcons.Get(diceIds[i]);
                icon.enabled = icon.sprite != null;   // 아이콘이 없는 ID는 빈칸 대신 숨김 (자리 유지)
                AddTooltip(icon, diceIds[i]);
                icon.gameObject.SetActive(true);
                _spawnedIcons.Add(icon);
            }
        }

        // 마우스를 올리면 주사위 설명 (이름·눈 구성). 마우스를 받으려면 Raycast Target이 켜져 있어야 한다.
        private static void AddTooltip(Image icon, string diceId)
        {
            icon.raycastTarget = true;
            if (!icon.TryGetComponent(out TooltipTarget tip)) tip = icon.gameObject.AddComponent<TooltipTarget>();
            tip.TextProvider = () => DiceInfoText.Build(diceId);
        }

        private void ClearIcons()
        {
            for (int i = 0; i < _spawnedIcons.Count; i++)
                if (_spawnedIcons[i] != null) Destroy(_spawnedIcons[i].gameObject);
            _spawnedIcons.Clear();
        }

        private void OnTitleClicked()
        {
            _titleButton.interactable = false;   // 연타 방지
            Data.Run.End();
            SceneManager.LoadScene(_titleSceneName);
        }
    }
}
