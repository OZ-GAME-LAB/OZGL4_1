using System;
using System.Collections.Generic;
using Core;
using Cysharp.Threading.Tasks;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Flow;
using DiceHero.GameSystem.Hotkey;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.GameSystem.Intro
{
    /// <summary>
    /// 엔딩 연출 담당. 게임 씬에 하나 두고, 인트로 때 만든 재생기(IntroPlayer)를 그대로 재사용한다.
    ///
    ///   루프 3 최종 보스 처치 ▶ 보상 선택 ▶ RunFlow가 EndingReachedEvent 발행
    ///   ▶ (잠깐 대기) ▶ IntroPlayer로 Story 시트의 Ending 줄 재생 (스킵 가능)
    ///   ▶ 선택 패널: [엔드리스 계속] → ChooseEndless(true) / [마무리] → ChooseEndless(false) 후 타이틀로
    ///
    /// IntroPlayer는 타이틀의 TitleScreen이 직접 불러서 인트로를 재생하는 구조라 "자동으로 시작"하지 않는다.
    /// 엔딩은 이 스크립트가 이벤트를 받아 불러 준다.
    /// 이어 하기로 엔딩 선택 화면에서 다시 들어온 경우(RunFlow가 EndingReachedEvent를 다시 발행)에도 엔딩을 다시 보여 준다.
    /// 선택 패널을 연결하지 않으면 엔딩 후 바로 마무리(타이틀로)한다.
    /// </summary>
    public sealed class EndingDirector : MonoBehaviour
    {
        [Header("재생기 / 연출 세트")]
        [Tooltip("비워 두면 같은 오브젝트 → 씬에서 IntroPlayer를 찾는다 (엔딩용 UI에 연결된 것)")]
        [SerializeField] private IntroPlayer _player;
        [Tooltip("엔딩용 StoryVisualSet (Ending.asset). 비워 두면 배경 없이 기본 속도로 재생")]
        [SerializeField] private StoryVisualSet _visuals;
        [Tooltip("비워 두면 씬에서 찾는다")]
        [SerializeField] private GameFlowCoordinator _coordinator;

        [Header("옵션")]
        [Tooltip("보상 창이 닫히는 연출을 기다리는 시간 (초, 배속 무관)")]
        [SerializeField, Min(0f)] private float _startDelay = 0.8f;
        [Tooltip("엔딩 중에는 단축키(Space / Enter 등)로 뒤의 게임 UI가 눌리지 않게 막는다")]
        [SerializeField] private bool _suspendHotkeys = true;

        [Header("엔딩 후 선택 (선택 사항 - 셋 다 연결해야 사용)")]
        [Tooltip("평소엔 꺼 둔 선택 패널 루트")]
        [SerializeField] private GameObject _choiceRoot;
        [Tooltip("엔드리스 계속 (마왕 성에 쳐들어간다)")]
        [SerializeField] private Button _continueButton;
        [Tooltip("여기서 마무리하고 타이틀로")]
        [SerializeField] private Button _finishButton;

        private bool _busy;
        private bool _hotkeysHeld;
        private UniTaskCompletionSource<bool> _choice;
        private readonly List<GameObject> _openedParents = new List<GameObject>(4);   // 선택 패널을 보이려고 내가 켠 꺼진 부모들

        private void Awake()
        {
            if (_player == null) _player = GetComponent<IntroPlayer>();
            if (_choiceRoot != null) _choiceRoot.SetActive(false);
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<EndingReachedEvent>(OnEnding);
            if (_continueButton != null) _continueButton.onClick.AddListener(OnContinueClicked);
            if (_finishButton != null) _finishButton.onClick.AddListener(OnFinishClicked);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<EndingReachedEvent>(OnEnding);
            if (_continueButton != null) _continueButton.onClick.RemoveListener(OnContinueClicked);
            if (_finishButton != null) _finishButton.onClick.RemoveListener(OnFinishClicked);
            SetHotkeysSuspended(false);
        }

        private void OnEnding(in EndingReachedEvent e)
        {
            if (_busy) return;
            RunEndingAsync().Forget();
        }

        private async UniTaskVoid RunEndingAsync()
        {
            _busy = true;
            var ct = this.GetCancellationTokenOnDestroy();
            bool endless = false;
            bool decided = false;

            SetHotkeysSuspended(true);
            try
            {
                await UniTask.Delay(TimeSpan.FromSeconds(_startDelay), DelayType.UnscaledDeltaTime, cancellationToken: ct);

                if (_player == null) _player = FindFirstObjectByType<IntroPlayer>(FindObjectsInactive.Include);
                if (_player != null) await _player.PlayAsync(StoryType.Ending, _visuals, ct);
                else Utils.LogWarning("[Ending] IntroPlayer를 찾지 못해 엔딩 연출을 건너뜁니다.");

                endless = await AskEndlessAsync(ct);
                decided = true;
            }
            catch (OperationCanceledException)
            {
                // 씬이 바뀌며 파괴됨 → 아무것도 하지 않는다
            }
            finally
            {
                SetHotkeysSuspended(false);
                _busy = false;
            }

            if (!decided) return;

            GameFlowCoordinator coordinator = _coordinator != null ? _coordinator : FindFirstObjectByType<GameFlowCoordinator>();
            if (coordinator == null)
            {
                Utils.LogError("[Ending] GameFlowCoordinator를 찾지 못했습니다. 엔딩 후 진행이 멈춥니다.");
                return;
            }

            if (!coordinator.ChooseEndless(endless))
            {
                Utils.LogWarning("[Ending] 엔딩 선택을 적용하지 못했습니다 (이미 엔딩 단계가 아님).");
                return;
            }

            if (!endless) coordinator.ReturnToTitle();   // 마무리: 최고 점수 기록은 ChooseEndless(false)가 이미 했다
        }

        // ───────────────────────── 선택 ─────────────────────────

        private async UniTask<bool> AskEndlessAsync(System.Threading.CancellationToken ct)
        {
            if (_choiceRoot == null || _continueButton == null || _finishButton == null)
            {
                Utils.LogWarning("[Ending] 엔딩 후 선택 패널이 연결되지 않아 바로 마무리(타이틀로)합니다. EndingDirector에 패널과 버튼 2개를 연결하면 엔드리스를 고를 수 있습니다.");
                return false;
            }

            _choice = new UniTaskCompletionSource<bool>();
            ShowChoice();
            try
            {
                return await _choice.Task.AttachExternalCancellation(ct);
            }
            finally
            {
                _choice = null;
                HideChoice();
            }
        }

        // 부모가 꺼져 있으면 자식만 켜도 화면에 나오지 않는다 → 꺼진 부모도 같이 켜고, 닫을 때 되돌린다
        private void ShowChoice()
        {
            _choiceRoot.SetActive(true);
            for (Transform p = _choiceRoot.transform.parent; p != null; p = p.parent)
            {
                GameObject go = p.gameObject;
                if (go.activeSelf) continue;
                go.SetActive(true);
                _openedParents.Add(go);
            }

            if (_openedParents.Count > 0)
                Utils.LogWarning("[Ending] 선택 패널의 부모 오브젝트가 꺼져 있어 같이 켰습니다. Choice Root에는 가장 바깥 패널을 연결하면 이 경고가 사라집니다.");
        }

        private void HideChoice()
        {
            if (_choiceRoot != null) _choiceRoot.SetActive(false);
            for (int i = 0; i < _openedParents.Count; i++)
                if (_openedParents[i] != null) _openedParents[i].SetActive(false);
            _openedParents.Clear();
        }

        private void OnContinueClicked() => _choice?.TrySetResult(true);
        private void OnFinishClicked() => _choice?.TrySetResult(false);

        // ───────────────────────── 단축키 ─────────────────────────

        // 내가 켠 경우에만 되돌린다 (테스트 도구가 켜 둔 상태를 덮어쓰지 않기 위해)
        private void SetHotkeysSuspended(bool suspend)
        {
            if (!_suspendHotkeys) return;
            if (suspend)
            {
                if (HotkeyManager.Suspended) return;
                HotkeyManager.Suspended = true;
                _hotkeysHeld = true;
            }
            else if (_hotkeysHeld)
            {
                HotkeyManager.Suspended = false;
                _hotkeysHeld = false;
            }
        }
    }
}
