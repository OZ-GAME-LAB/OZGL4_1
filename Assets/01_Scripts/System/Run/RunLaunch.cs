using System;
using System.Collections.Generic;
using Data;
using UnityEngine;

namespace DiceHero.GameSystem.Run
{
    public enum RunLaunchMode : byte
    {
        None = 0,       // 인계 없음 (에디터에서 게임 씬만 바로 실행한 경우 등)
        NewGame = 1,
        Continue = 2
    }

    /// <summary>
    /// 타이틀 씬 → 게임 씬 인계용 정적 전달소. 타이틀이 "무엇을 할지"만 적어 두고,
    /// 게임 씬의 시작 코드가 Consume으로 한 번 읽어 가서 RunFlow.Begin / TryResume을 호출한다.
    /// 씬이 바뀌어도 값이 남아야 해서 static이며, 읽으면 바로 비워지므로 다음 판에 섞이지 않는다.
    /// </summary>
    public static class RunLaunch
    {
        private static RunLaunchMode s_mode;
        private static ulong s_seed;
        private static IReadOnlyList<RewardOffer> s_pendingRewards;

        public static RunLaunchMode Mode => s_mode;

        public static void RequestNewGame()
        {
            s_mode = RunLaunchMode.NewGame;
            s_seed = (ulong)DateTime.Now.Ticks;
            s_pendingRewards = null;
        }

        /// <param name="pendingRewards">SaveManager.TryLoadRun이 돌려준 보상 후보 (없으면 빈 목록 또는 null).</param>
        public static void RequestContinue(IReadOnlyList<RewardOffer> pendingRewards)
        {
            s_mode = RunLaunchMode.Continue;
            s_seed = 0;
            s_pendingRewards = pendingRewards;
        }

        public static void Clear()
        {
            s_mode = RunLaunchMode.None;
            s_seed = 0;
            s_pendingRewards = null;
        }

        /// <summary>인계 내용을 읽고 비운다. 게임 씬 시작 코드에서 딱 한 번 호출.</summary>
        public static RunLaunchMode Consume(out ulong seed, out IReadOnlyList<RewardOffer> pendingRewards)
        {
            RunLaunchMode mode = s_mode;
            seed = s_seed;
            pendingRewards = s_pendingRewards;
            Clear();
            return mode;
        }

        // 도메인 리로드를 끈 에디터에서도 이전 플레이의 값이 남지 않게 한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Clear();
    }
}
