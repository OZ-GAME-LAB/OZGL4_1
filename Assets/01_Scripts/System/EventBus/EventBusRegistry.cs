using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiceHero.Core.Events
{
    /// <summary>
    /// 생성된 모든 EventChannel의 Clear를 모아 둔다.
    /// Enter Play Mode Options(Domain Reload 비활성) 환경에서 static 구독이 남는 문제를 막는다.
    /// </summary>
    public static class EventBusRegistry
    {
        private static readonly List<Action> s_clearActions = new List<Action>(64);

        internal static void Register(Action clear) => s_clearActions.Add(clear);

        /// <summary>모든 채널의 구독을 제거한다. (플레이 시작 시 자동 호출 / 테스트·로드 직전 수동 호출용)</summary>
        public static void ClearAll()
        {
            for (int i = 0; i < s_clearActions.Count; i++)
                s_clearActions[i]();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlayStart() => ClearAll();
    }
}
