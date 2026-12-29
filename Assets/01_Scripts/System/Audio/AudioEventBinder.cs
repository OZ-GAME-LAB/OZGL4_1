using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Settings;
using DiceHero.GameSystem.Shop;
using DiceHero.UI.Events;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DiceHero.GameSystem.Audio
{
    /// <summary>
    /// 게임 이벤트 → 소리 연결 (전투 · 보상 · 상점 · 진행 · 설정창). 화면 스크립트를 고치지 않아도 된다.
    /// AudioPlayer가 자동으로 붙인다.
    /// </summary>
    public sealed class AudioEventBinder : MonoBehaviour
    {
        private bool _rolling;         // 주사위 굴림 연출 중
        private bool _skipLoopStart;   // 런 시작·이어 하기 직후의 LoopStartedEvent는 "다음 루프"가 아니다
        private int _turnVersion;      // 턴·씬이 바뀌면 기다리던 전투 소리를 버린다

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;

            SystemEventBus.Subscribe<ShopOpenedEvent>(OnShopOpened);
            SystemEventBus.Subscribe<ShopPurchasedEvent>(OnShopPurchased);
            SystemEventBus.Subscribe<ShopPurchaseFailedEvent>(OnShopFailed);
            SystemEventBus.Subscribe<ShopRerolledEvent>(OnShopRerolled);
            SystemEventBus.Subscribe<ShopReplaceRequiredEvent>(OnShopReplace);
            SystemEventBus.Subscribe<ShopClosedEvent>(OnShopClosed);

            UIEventBus.Subscribe<RewardPopupOpenedEvent>(OnRewardOpened);
            SystemEventBus.Subscribe<RewardReplaceRequiredEvent>(OnRewardReplace);
            SystemEventBus.Subscribe<RewardClaimedEvent>(OnRewardClaimed);
            SystemEventBus.Subscribe<GoldChangedEvent>(OnGoldChanged);

            SystemEventBus.Subscribe<DiceRolledEvent>(OnDiceRolled);
            UIEventBus.Subscribe<RollAnimationStartedEvent>(OnRollStarted);
            UIEventBus.Subscribe<RollAnimationFinishedEvent>(OnRollFinished);
            UIEventBus.Subscribe<StopPressedEvent>(OnStopPressed);
            UIEventBus.Subscribe<ActionPressedEvent>(OnActionPressed);
            SystemEventBus.Subscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Subscribe<TotalsRevealedEvent>(OnTotalsRevealed);
            UIEventBus.Subscribe<BattleStepEvent>(OnBattleStep);
            UIEventBus.Subscribe<DamageTextRequestedEvent>(OnDamageText);
            SystemEventBus.Subscribe<BattleEndedEvent>(OnBattleEnded);

            SystemEventBus.Subscribe<RunStartedEvent>(OnRunStarted);
            SystemEventBus.Subscribe<LoopStartedEvent>(OnLoopStarted);
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<NextNodeReadyEvent>(OnNextNodeReady);
            SystemEventBus.Subscribe<EndingReachedEvent>(OnEnding);
            SystemEventBus.Subscribe<RunEndedEvent>(OnRunEnded);

            UIEventBus.Subscribe<SettingsOpenRequestedEvent>(OnSettingsOpen);
            SystemEventBus.Subscribe<SettingsCloseRequestedEvent>(OnSettingsClose);
            SystemEventBus.Subscribe<VolumeChangedEvent>(OnVolumeChanged);
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;

            SystemEventBus.Unsubscribe<ShopOpenedEvent>(OnShopOpened);
            SystemEventBus.Unsubscribe<ShopPurchasedEvent>(OnShopPurchased);
            SystemEventBus.Unsubscribe<ShopPurchaseFailedEvent>(OnShopFailed);
            SystemEventBus.Unsubscribe<ShopRerolledEvent>(OnShopRerolled);
            SystemEventBus.Unsubscribe<ShopReplaceRequiredEvent>(OnShopReplace);
            SystemEventBus.Unsubscribe<ShopClosedEvent>(OnShopClosed);

            UIEventBus.Unsubscribe<RewardPopupOpenedEvent>(OnRewardOpened);
            SystemEventBus.Unsubscribe<RewardReplaceRequiredEvent>(OnRewardReplace);
            SystemEventBus.Unsubscribe<RewardClaimedEvent>(OnRewardClaimed);
            SystemEventBus.Unsubscribe<GoldChangedEvent>(OnGoldChanged);

            SystemEventBus.Unsubscribe<DiceRolledEvent>(OnDiceRolled);
            UIEventBus.Unsubscribe<RollAnimationStartedEvent>(OnRollStarted);
            UIEventBus.Unsubscribe<RollAnimationFinishedEvent>(OnRollFinished);
            UIEventBus.Unsubscribe<StopPressedEvent>(OnStopPressed);
            UIEventBus.Unsubscribe<ActionPressedEvent>(OnActionPressed);
            SystemEventBus.Unsubscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Unsubscribe<TotalsRevealedEvent>(OnTotalsRevealed);
            UIEventBus.Unsubscribe<BattleStepEvent>(OnBattleStep);
            UIEventBus.Unsubscribe<DamageTextRequestedEvent>(OnDamageText);
            SystemEventBus.Unsubscribe<BattleEndedEvent>(OnBattleEnded);

            SystemEventBus.Unsubscribe<RunStartedEvent>(OnRunStarted);
            SystemEventBus.Unsubscribe<LoopStartedEvent>(OnLoopStarted);
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<NextNodeReadyEvent>(OnNextNodeReady);
            SystemEventBus.Unsubscribe<EndingReachedEvent>(OnEnding);
            SystemEventBus.Unsubscribe<RunEndedEvent>(OnRunEnded);

            UIEventBus.Unsubscribe<SettingsOpenRequestedEvent>(OnSettingsOpen);
            SystemEventBus.Unsubscribe<SettingsCloseRequestedEvent>(OnSettingsClose);
            SystemEventBus.Unsubscribe<VolumeChangedEvent>(OnVolumeChanged);
        }

        private static void Play(SfxId id) => AudioPlayer.Play(id);

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Single) return;
            _rolling = false;
            _turnVersion++;
        }

        // ================= 상점 =================

        private void OnShopOpened(in ShopOpenedEvent e) => Play(SfxId.ShopEnter);
        private void OnShopPurchased(in ShopPurchasedEvent e) => Play(SfxId.ShopBuy);
        private void OnShopRerolled(in ShopRerolledEvent e) => Play(SfxId.ShopReroll);
        private void OnShopReplace(in ShopReplaceRequiredEvent e) => Play(SfxId.PopupOpen);
        private void OnShopClosed(in ShopClosedEvent e) => Play(SfxId.ShopLeave);

        private void OnShopFailed(in ShopPurchaseFailedEvent e)
        {
            if (e.Error != ShopError.WrongPhase) Play(SfxId.Deny);   // 연타로 생긴 거절은 조용히
        }

        // ================= 보상 =================

        // 보상 화면은 처치 DP 연출이 끝난 뒤에 열리므로, 후보가 정해질 때가 아니라 화면이 실제로 열릴 때 낸다
        private void OnRewardOpened(in RewardPopupOpenedEvent e) => Play(SfxId.RewardOpen);
        private void OnRewardReplace(in RewardReplaceRequiredEvent e) => Play(SfxId.PopupOpen);

        private void OnRewardClaimed(in RewardClaimedEvent e)
        {
            if (e.Offer == null) return;
            if (e.Offer.IsDice) { Play(SfxId.RewardDice); return; }
            RewardData reward = e.Offer.Reward;
            if (reward == null || reward.type == RewardType.Gold) return;   // DP는 OnGoldChanged에서
            Play(reward.type == RewardType.Heal ? SfxId.RewardHeal : SfxId.RewardStatUp);
        }

        private void OnGoldChanged(in GoldChangedEvent e)
        {
            if (e.Delta > 0) Play(SfxId.GoldGain);
        }

        // ================= 전투 =================

        private void OnDiceRolled(in DiceRolledEvent e)
        {
            if (e.IsPlayer) _rolling = true;   // 소리는 화면에서 구르기 시작할 때 (OnRollStarted)
        }

        // 행운·조율 주사위는 눈을 고르기 전에 먼저 구르므로, 굴림이 확정될 때가 아니라 구르는 모습에 맞춘다 (행운은 두 번 온다)
        private void OnRollStarted(in RollAnimationStartedEvent e)
        {
            Play(SfxId.DiceRoll);
            Play(SfxId.DiceLand);      // 눈이 나오는 순간에 맞춰 표의 Delay만큼 늦게 난다 (DiceRollPopup의 Roll Seconds)
        }

        private void OnRollFinished(in RollAnimationFinishedEvent e)
        {
            _rolling = false;
            Play(SfxId.TotalUpdate);
        }

        private void OnStopPressed(in StopPressedEvent e) => Play(SfxId.Stop);
        private void OnActionPressed(in ActionPressedEvent e) => Play(SfxId.ActionSelect);

        private void OnPhaseChanged(in BattlePhaseChangedEvent e)
        {
            switch (e.Phase)
            {
                case BattlePhase.Rolling:
                    _rolling = false;
                    _turnVersion++;
                    break;
                case BattlePhase.ChoosingAction:   // 공격·회복·카운터 카드가 올라온다
                    Play(SfxId.ActionCardsOpen);
                    break;
            }
        }

        private void OnDamageText(in DamageTextRequestedEvent e)
        {
            if (e.IsHeal) Play(SfxId.Heal);
            else Play(e.TargetIsPlayer ? SfxId.PlayerHit : SfxId.EnemyHit);
        }

        private void OnTotalsRevealed(in TotalsRevealedEvent e) => RevealAsync(e, _turnVersion).Forget();

        // BattlePresentationDirector.RevealAsync와 같은 순서·시간
        private async UniTaskVoid RevealAsync(TotalsRevealedEvent e, int version)
        {
            CancellationToken ct = this.GetCancellationTokenOnDestroy();
            while (_rolling)   // 마지막 굴림에서 자동 스탑되면 굴림 연출이 끝난 뒤에 공개된다
                if (await UniTask.Yield(PlayerLoopTiming.Update, ct).SuppressCancellationThrow()) return;
            if (version != _turnVersion) return;

            AudioTable table = AudioPlayer.Table;
            Play(SfxId.TotalReveal);
            if (!await Wait(table.revealSeconds, version, ct)) return;

            if (e.PlayerOutcome != RollOutcome.Under)
            {
                Play(e.PlayerOutcome == RollOutcome.Burst ? SfxId.Bust : SfxId.PlayerBlackjack);
                if (!await Wait(table.bannerSeconds, version, ct)) return;
            }
            if (e.EnemyOutcome != RollOutcome.Under)
                Play(e.EnemyOutcome == RollOutcome.Burst ? SfxId.Bust : SfxId.EnemyBlackjack);
        }

        /// <summary>
        /// 결과 연출 소리. 화면이 그 순간에 보내는 신호를 받으므로 시간을 따로 재지 않는다 (연출 시간을 바꿔도 맞는다).
        /// 피해·회복 소리는 숫자가 뜰 때 OnDamageText에서 난다.
        /// </summary>
        private void OnBattleStep(in BattleStepEvent e)
        {
            switch (e.Step)
            {
                case BattleStep.ActionReveal:   // "+ATK!". 버스트로 행동하지 못하면 공격력이 붙지 않으니 조용히
                    if (e.Action != BattleAction.None) Play(SfxId.ActionReveal);
                    break;
                case BattleStep.ComboApply: Play(SfxId.ComboApply); break;   // 선공·후공 각각
                case BattleStep.CounterBlock: Play(SfxId.CounterBlock); break;
                case BattleStep.CounterMiss: Play(SfxId.CounterMiss); break;
                case BattleStep.Death:   // 플레이어가 쓰러지면 게임 오버 소리가 따로 난다
                    if (!e.ActorIsPlayer) Play(SfxId.EnemyDie);
                    break;
            }
        }

        /// <summary>기다린 뒤에도 같은 턴이면 true.</summary>
        private async UniTask<bool> Wait(float seconds, int version, CancellationToken ct)
        {
            bool canceled = await UniTask.Delay(TimeSpan.FromSeconds(seconds), DelayType.UnscaledDeltaTime, cancellationToken: ct)
                                         .SuppressCancellationThrow();
            return !canceled && version == _turnVersion;
        }

        private void OnBattleEnded(in BattleEndedEvent e)
        {
            if (!e.PlayerWon) return;   // 패배는 RunEndedEvent(게임 오버)에서
            Play(SfxId.BattleWin);   // 적 처치 소리는 쓰러지는 순간(OnBattleStep)에
        }

        // ================= 진행 =================

        private void OnRunStarted(in RunStartedEvent e) => _skipLoopStart = true;

        private void OnLoopStarted(in LoopStartedEvent e)
        {
            if (_skipLoopStart) { _skipLoopStart = false; return; }
            Play(SfxId.LoopStart);
        }

        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            switch (e.Encounter.Type)
            {
                case NodeType.Shop:   // 입장 소리는 ShopOpenedEvent에서
                    AudioPlayer.PlayBgm(BgmId.Shop);
                    break;
                case NodeType.MidBoss:
                    Play(SfxId.BossEnter);
                    AudioPlayer.PlayBgm(BgmId.MidBoss);
                    break;
                case NodeType.Boss:
                    Play(SfxId.BossEnter);
                    AudioPlayer.PlayBgm(BgmId.Boss);
                    break;
                default:
                    Play(SfxId.BattleEnter);
                    AudioPlayer.PlayBgm(BgmId.Battle);
                    break;
            }
        }

        private void OnNextNodeReady(in NextNodeReadyEvent e)
        {
            // 이어 하기로 노드 사이에서 시작했거나 엔딩 뒤 엔드리스로 넘어왔을 때만. 평소에는 나오던 음악을 그대로 둔다
            if (AudioPlayer.CurrentBgm == BgmId.None || AudioPlayer.CurrentBgm == BgmId.Ending)
                AudioPlayer.PlayBgm(BgmId.Battle);
        }

        private void OnEnding(in EndingReachedEvent e) => AudioPlayer.PlayBgm(BgmId.Ending);

        private void OnRunEnded(in RunEndedEvent e)
        {
            if (e.Completed) return;   // 엔딩 음악을 이어 간다
            Play(SfxId.GameOver);
            AudioPlayer.PlayBgm(BgmId.GameOver);
        }

        // ================= 설정창 =================

        private void OnSettingsOpen(in SettingsOpenRequestedEvent e) => Play(SfxId.PopupOpen);
        private void OnSettingsClose(in SettingsCloseRequestedEvent e) => Play(SfxId.PopupClose);

        private void OnVolumeChanged(in VolumeChangedEvent e)
        {
            if (e.Channel != AudioChannel.Bgm) Play(SfxId.SliderTick);   // 바뀐 크기를 바로 들려준다. BGM은 음악 자체로 확인된다
        }
    }
}
