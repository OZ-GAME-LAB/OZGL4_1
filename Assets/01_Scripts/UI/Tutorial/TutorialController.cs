using System;
using System.Collections.Generic;
using System.Threading;
using Core;
using Cysharp.Threading.Tasks;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Tutorial;
using DiceHero.UI.Battle;
using DiceHero.UI.Events;
using UnityEngine;

namespace DiceHero.UI.Tutorial
{
    /// <summary>
    /// 튜토리얼 진행자 (기획서: 첫 전투 = 튜토리얼, 5단계). 전투 이벤트를 보면서 순서대로 대사 / 강조 / 입력 허용을 바꾼다.
    /// 전투 설정(눈 값, 적 AI)은 TutorialSetup, 입력 차단은 TutorialGate가 맡고, 이 클래스는 "지금 무엇을 시킬지"만 정한다.
    ///
    ///   GameFlowCoordinator가 Begin() 후 튜토리얼 전투를 시작 → Finished / Skipped 이벤트로 결과를 알린다.
    ///   대사는 Story 탭 ID(TUT_01 ~ TUT_15)가 있으면 그 문구, 없으면 아래 기본 문구 (기획서 초안)를 쓴다.
    /// </summary>
    public sealed class TutorialController : MonoBehaviour
    {
        [SerializeField] private TutorialView _view;

        public event Action Finished;
        public event Action Skipped;

        public bool IsRunning { get; private set; }

        [Flags]
        private enum Sig
        {
            None = 0,
            SlotSelected = 1,
            RollPressed = 2,
            RollDone = 4,
            StopPressed = 8,
            ActionPressed = 16,
            BattleEnded = 32,
            RewardOpened = 64,
            RewardClaimed = 128,
        }

        // 기본 대사 (Story 탭 ID → 문구). Story 탭에 같은 ID가 있으면 그쪽이 우선.
        private static readonly Dictionary<string, string> DefaultLines = new Dictionary<string, string>
        {
            { "TUT_01", "가운데 숫자가 목표야.\n주사위 합을 여기에 맞추면 돼 ㅇㅇ" },
            { "TUT_02", "일단 주사위부터 골라봐.\n그냥 누르면 됨" },
            { "TUT_03", "이제 ROLL! 던져!" },
            { "TUT_04", "지금 6이지? 또 6이 나오면 12야.\n목표를 넘으니까 STOP으로 멈춰" },
            { "TUT_05", "총합이 낮은 쪽이 먼저 움직여.\n똑같으면 네가 먼저임" },
            { "TUT_06", "공격은 총합 + 공격력만큼 때려.\n이번엔 공격 ㄱㄱ" },
            { "TUT_07", "이번엔 두 개 다 던져봐.\n다 쓰면 알아서 멈춤" },
            { "TUT_08", "목표랑 딱 맞으면 블랙잭! 효과가 2배야.\n연속으로 성공하면 최대 3배까지 올라" },
            { "TUT_09", "이번에도 공격 ㄱㄱ" },
            { "TUT_10", "오, 감 잡았네? ㅋㅋ\n한 번 더 두 개 다 던져봐" },
            { "TUT_11", "목표를 넘으면 버스트!\n이번 턴은 아무것도 못 하고 콤보도 끝임" },
            { "TUT_12", "회복은 총합 + 회복력만큼 체력을 채워.\n위험할 때 써" },
            { "TUT_13", "이번엔 적이 때릴 것 같은데? 카운터 ㄱㄱ\n막고 되돌려줘. 전투마다 1번뿐임" },
            { "TUT_14", "이겼네? 셋 중에 하나 골라.\n좋은 주사위를 모을수록 세져" },
            { "TUT_15", "끝! 이제 알아서 해봐.\n마왕 잡고 오면 됨 ㅋㅋ" },
        };

        private const float AnimationTimeoutSeconds = 4f;
        private const float RewardOpenTimeoutSeconds = 4f;

        private CancellationTokenSource _cts;
        private Sig _sig;
        private BattlePhase _phase;
        private string _holdLine;
        private TutorialTarget[] _holdTargets;

        // ───────────────────────── 시작 / 끝 ─────────────────────────

        /// <summary>튜토리얼 전투를 시작하기 직전에 부른다. 전투 연출(등장)이 끝나면 대사가 시작된다.</summary>
        public void Begin()
        {
            if (_view == null)
            {
                Utils.LogError("[Tutorial] TutorialView가 연결되지 않았습니다.");
                return;
            }

            if (IsRunning) Stop();
            IsRunning = true;
            _cts = new CancellationTokenSource();
            _sig = Sig.None;
            _phase = BattlePhase.Idle;
            _holdLine = null;
            _holdTargets = null;

            TutorialGate.Begin();
            TutorialGate.HoldHandler = OnHold;
            SubscribeAll();

            _view.SkipPressed += OnSkipPressed;
            _view.SetStage(1, TutorialSetup.TotalStages);
            _view.SetSkipVisible(true);
            _view.Open();
            _view.Wait();

            CancellationToken ct = _cts.Token;
            StageIntroView.WhenFinished(() =>
            {
                if (IsRunning && !ct.IsCancellationRequested) RunAsync(ct).Forget();
            });
        }

        /// <summary>정리만 한다 (이벤트 없음). 건너뛰기 / 끝 / 씬 종료에서 부른다.</summary>
        public void Stop()
        {
            if (!IsRunning) return;
            IsRunning = false;

            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;

            UnsubscribeAll();
            if (_view != null)
            {
                _view.SkipPressed -= OnSkipPressed;
                _view.Close();
            }
            TutorialGate.End();
        }

        private void OnDestroy() => Stop();

        private void OnSkipPressed()
        {
            if (!IsRunning) return;
            _cts?.Cancel();                       // 대사 진행을 멈추고
            TutorialGate.Allow(TutorialAllow.None);
            _view.Wait();                         // 입력은 계속 막은 채 코디네이터가 정리한다
            Skipped?.Invoke();
        }

        private void Finish()
        {
            Stop();
            Finished?.Invoke();
        }

        // ───────────────────────── 진행 ─────────────────────────

        private async UniTaskVoid RunAsync(CancellationToken ct)
        {
            try
            {
                await Stage1(ct);
                await Stage2(ct);
                await Stage3(ct);
                await Stage4(ct);
                await Stage5(ct);
                Finish();
            }
            catch (OperationCanceledException) { }
        }

        // 1/5 : 목표 숫자 → 주사위 고르기 → ROLL → STOP → 누가 먼저 → 공격
        private async UniTask Stage1(CancellationToken ct)
        {
            _view.SetStage(1, TutorialSetup.TotalStages);
            await WaitPhase(BattlePhase.Rolling, ct);

            await Narrate("TUT_01", ct, TutorialTarget.TargetNumber);

            Clear(Sig.SlotSelected);
            _view.Present(Line("TUT_02"), false, TutorialTarget.DiceSlots);
            await WaitSig(Sig.SlotSelected, ct);

            Clear(Sig.RollPressed | Sig.RollDone | Sig.StopPressed);
            TutorialGate.Allow(TutorialAllow.Roll);
            _view.Present(Line("TUT_03"), false, TutorialTarget.Roll);
            await WaitSig(Sig.RollPressed, ct);
            TutorialGate.Allow(TutorialAllow.None);
            _view.Wait();
            await WaitSig(Sig.RollDone, ct, AnimationTimeoutSeconds);

            // 한 번 굴린 뒤 STOP (이후 총합 공개에서 "누가 먼저" 설명)
            _holdLine = "TUT_05";
            _holdTargets = new[] { TutorialTarget.Totals };
            TutorialGate.Allow(TutorialAllow.Stop);
            _view.Present(Line("TUT_04"), false, TutorialTarget.Stop);
            await WaitSig(Sig.StopPressed, ct);
            TutorialGate.Allow(TutorialAllow.None);
            _view.Wait();

            await ChooseAction("TUT_06", TutorialAllow.Attack, TutorialTarget.Attack, ct);
        }

        // 2/5 : 두 개 굴리기 → 블랙잭 설명 → 공격
        private async UniTask Stage2(CancellationToken ct)
        {
            _view.SetStage(2, TutorialSetup.TotalStages);
            await WaitPhase(BattlePhase.Rolling, ct);

            _holdLine = "TUT_08";
            _holdTargets = new[] { TutorialTarget.Totals };
            await RollBoth("TUT_07", ct);

            await ChooseAction("TUT_09", TutorialAllow.Attack, TutorialTarget.Attack, ct);
        }

        // 3/5 : 욕심내기 (6, 6) → 버스트 설명
        private async UniTask Stage3(CancellationToken ct)
        {
            _view.SetStage(3, TutorialSetup.TotalStages);
            await WaitPhase(BattlePhase.Rolling, ct);

            _holdLine = "TUT_11";
            _holdTargets = new[] { TutorialTarget.Totals };
            await RollBoth("TUT_10", ct);

            // 버스트라 행동이 없다. 판정이 끝나고 다음 턴이 시작될 때까지 기다린다.
            await UniTask.Yield(ct);
        }

        // 4/5 : 총합 9 → 회복 설명 → 카운터
        private async UniTask Stage4(CancellationToken ct)
        {
            _view.SetStage(4, TutorialSetup.TotalStages);
            await WaitPhase(BattlePhase.Rolling, ct);

            _holdLine = "TUT_12";
            _holdTargets = new[] { TutorialTarget.Heal };
            await RollBoth(null, ct);

            await ChooseAction("TUT_13", TutorialAllow.Counter, TutorialTarget.Counter, ct, waitNextTurn: false);
        }

        // 5/5 : 보상 고르기 → 마무리 대사
        private async UniTask Stage5(CancellationToken ct)
        {
            await WaitSig(Sig.BattleEnded, ct);

            _view.SetStage(5, TutorialSetup.TotalStages);
            _view.SetSkipVisible(false);   // 보상 화면에서는 건너뛰기를 막는다 (이미 열린 보상을 닫을 수 없음)
            _view.Wait();

            await WaitSig(Sig.RewardOpened, ct, RewardOpenTimeoutSeconds);
            Clear(Sig.RewardClaimed);
            _view.Present(Line("TUT_14"), false, TutorialTarget.Reward);
            await WaitSig(Sig.RewardClaimed, ct);

            _view.Wait();
            await UniTask.Delay(300, DelayType.UnscaledDeltaTime, PlayerLoopTiming.Update, ct);
            await Narrate("TUT_15", ct);
        }

        // ───────────────────────── 공통 동작 ─────────────────────────

        private async UniTask Narrate(string id, CancellationToken ct, params TutorialTarget[] targets)
        {
            _view.Present(Line(id), true, targets);
            await _view.WaitClickAsync(ct);
            _view.Wait();
        }

        // 주사위 두 개 굴리기. 다 쓰면 자동으로 멈춘다 (그래도 안 멈추면 STOP도 열어 준다).
        private async UniTask RollBoth(string firstLineId, CancellationToken ct)
        {
            int rolls = 0;
            while (_phase == BattlePhase.Rolling)
            {
                Clear(Sig.RollPressed | Sig.RollDone | Sig.StopPressed);
                bool canStop = rolls >= 2;
                TutorialGate.Allow(canStop ? TutorialAllow.Roll | TutorialAllow.Stop : TutorialAllow.Roll);

                if (canStop) _view.Present(null, false, TutorialTarget.Stop, TutorialTarget.Roll, TutorialTarget.DiceSlots);
                else _view.Present(rolls == 0 ? Line(firstLineId) : null, false, TutorialTarget.DiceSlots, TutorialTarget.Roll);

                await WaitSig(Sig.RollPressed | Sig.StopPressed, ct);
                TutorialGate.Allow(TutorialAllow.None);
                _view.Wait();

                if ((_sig & Sig.RollPressed) != 0)
                {
                    await WaitSig(Sig.RollDone, ct, AnimationTimeoutSeconds);
                    rolls++;
                }
                await UniTask.Yield(ct);
                await UniTask.Yield(ct);
            }
        }

        // 총합 공개(정지점 설명 포함)가 끝나 행동 선택 단계가 되면 지정한 행동만 열어 준다.
        private async UniTask ChooseAction(string lineId, TutorialAllow allow, TutorialTarget target, CancellationToken ct, bool waitNextTurn = true)
        {
            await WaitPhase(BattlePhase.ChoosingAction, ct);

            Clear(Sig.ActionPressed);
            TutorialGate.Allow(allow);
            _view.Present(Line(lineId), false, target);
            await WaitSig(Sig.ActionPressed, ct);
            TutorialGate.Allow(TutorialAllow.None);
            _view.Wait();

            if (waitNextTurn) await UniTask.Yield(ct);
        }

        // 연출 쪽이 총합 공개 끝에서 멈춰 달라고 부른다. 계획된 설명이 있으면 보여 주고 클릭을 기다린다.
        private async UniTask OnHold(TutorialHoldPoint point)
        {
            if (point != TutorialHoldPoint.AfterReveal || _holdLine == null || _cts == null) return;

            string id = _holdLine;
            TutorialTarget[] targets = _holdTargets;
            _holdLine = null;
            _holdTargets = null;

            CancellationToken ct = _cts.Token;
            if (ct.IsCancellationRequested) return;

            _view.Present(Line(id), true, targets);
            await _view.WaitClickAsync(ct).SuppressCancellationThrow();   // 건너뛰기로 취소돼도 연출은 계속 진행
            if (!ct.IsCancellationRequested) _view.Wait();
        }

        private static string Line(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;

            global::Data.StoryData story = global::Data.GameData.GetStory(id);
            if (story != null && !string.IsNullOrEmpty(story.text))
                return story.text.Replace("\\n", "\n");

            return DefaultLines.TryGetValue(id, out string text) ? text : null;
        }

        // ───────────────────────── 신호 ─────────────────────────

        private void Clear(Sig s) => _sig &= ~s;

        private async UniTask WaitSig(Sig any, CancellationToken ct, float timeoutSeconds = 0f)
        {
            float until = timeoutSeconds > 0f ? Time.unscaledTime + timeoutSeconds : float.MaxValue;
            while ((_sig & any) == 0)
            {
                if (Time.unscaledTime >= until) return;
                await UniTask.Yield(PlayerLoopTiming.Update, ct);
            }
        }

        private async UniTask WaitPhase(BattlePhase phase, CancellationToken ct)
        {
            while (_phase != phase) await UniTask.Yield(PlayerLoopTiming.Update, ct);
        }

        private void SubscribeAll()
        {
            UIEventBus.Subscribe<DiceSlotSelectedEvent>(OnSlotSelected);
            UIEventBus.Subscribe<RollPressedEvent>(OnRollPressed);
            UIEventBus.Subscribe<StopPressedEvent>(OnStopPressed);
            UIEventBus.Subscribe<ActionPressedEvent>(OnActionPressed);
            UIEventBus.Subscribe<RollAnimationFinishedEvent>(OnRollAnimationFinished);
            SystemEventBus.Subscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Subscribe<BattleEndedEvent>(OnBattleEnded);
            SystemEventBus.Subscribe<RewardOffersGeneratedEvent>(OnRewardOpened);
            SystemEventBus.Subscribe<RewardClaimedEvent>(OnRewardClaimed);
        }

        private void UnsubscribeAll()
        {
            UIEventBus.Unsubscribe<DiceSlotSelectedEvent>(OnSlotSelected);
            UIEventBus.Unsubscribe<RollPressedEvent>(OnRollPressed);
            UIEventBus.Unsubscribe<StopPressedEvent>(OnStopPressed);
            UIEventBus.Unsubscribe<ActionPressedEvent>(OnActionPressed);
            UIEventBus.Unsubscribe<RollAnimationFinishedEvent>(OnRollAnimationFinished);
            SystemEventBus.Unsubscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Unsubscribe<BattleEndedEvent>(OnBattleEnded);
            SystemEventBus.Unsubscribe<RewardOffersGeneratedEvent>(OnRewardOpened);
            SystemEventBus.Unsubscribe<RewardClaimedEvent>(OnRewardClaimed);
        }

        private void OnSlotSelected(in DiceSlotSelectedEvent e) => _sig |= Sig.SlotSelected;
        private void OnRollPressed(in RollPressedEvent e) { if (TutorialGate.CanRoll) _sig |= Sig.RollPressed; }
        private void OnStopPressed(in StopPressedEvent e) { if (TutorialGate.CanStop) _sig |= Sig.StopPressed; }
        private void OnActionPressed(in ActionPressedEvent e) { if (TutorialGate.CanAct(e.Action)) _sig |= Sig.ActionPressed; }
        private void OnRollAnimationFinished(in RollAnimationFinishedEvent e) => _sig |= Sig.RollDone;
        private void OnPhaseChanged(in BattlePhaseChangedEvent e) => _phase = e.Phase;
        private void OnBattleEnded(in BattleEndedEvent e) => _sig |= Sig.BattleEnded;
        private void OnRewardOpened(in RewardOffersGeneratedEvent e) => _sig |= Sig.RewardOpened;
        private void OnRewardClaimed(in RewardClaimedEvent e) => _sig |= Sig.RewardClaimed;
    }
}
