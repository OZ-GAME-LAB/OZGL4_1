using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using UnityEngine;

namespace DiceHero.GameSystem.Run
{
    /// <summary>
    /// 캐릭터 해금 조건에 쓰는 기록을 게임 이벤트에서 모아 meta.json에 남긴다 (씬에 배치할 필요 없음).
    /// - 클리어한 최고 루프 / 플레이어가 한 번에 준 최대 피해 / 엔딩 도달
    /// 실제 해금은 캐릭터 선택 창을 열 때 CharacterUnlocks.Refresh가 이 기록을 보고 한다.
    /// </summary>
    public static class UnlockRecorder
    {
        // EventBus는 SubsystemRegistration에서 비워지므로 그 뒤에 구독한다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            SystemEventBus.Subscribe<TurnResolvedEvent>(OnTurnResolved);
            SystemEventBus.Subscribe<NodeClearedEvent>(OnNodeCleared);
            SystemEventBus.Subscribe<EndingReachedEvent>(OnEndingReached);
        }

        // DamageDealt = 적 HP를 실제로 깎은 양 (카운터 반사 포함, 적의 남은 HP를 넘는 피해는 빠진다)
        private static void OnTurnResolved(in TurnResolvedEvent e) => SaveManager.RecordDamage(e.Result.Player.DamageDealt);

        private static void OnNodeCleared(in NodeClearedEvent e)
        {
            if (!e.LoopCleared || !Data.Run.HasRun) return;

            // 이 이벤트는 다음 루프로 넘어간 뒤에 온다. 엔딩 루프만 아직 끝난 루프에 머물러 있다.
            RunState run = Data.Run.Current;
            SaveManager.RecordLoopClear(run.IsLoopFinished ? run.Loop : run.Loop - 1);
        }

        private static void OnEndingReached(in EndingReachedEvent e) => SaveManager.RecordEnding();
    }
}
