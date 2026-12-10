using System;
using Core;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Cysharp.Text;
using UnityEngine;
#endif

namespace DiceHero.Core.Events
{
    /// <summary>
    /// 이벤트 타입 T 하나당 static 채널 1개. 딕셔너리 조회·박싱 없음.
    /// 핸들러 배열은 Copy-On-Write: 구독/해제(드묾)에서만 배열을 새로 만들고,
    /// Publish(빈번)는 스냅샷 배열을 순회하므로 할당이 0이며 디스패치 중 구독 변경에도 안전하다.
    /// 메인 스레드 전용.
    /// </summary>
    internal static class EventChannel<T> where T : struct, IEvent
    {
        private static EventCallback<T>[] s_handlers = Array.Empty<EventCallback<T>>();

        static EventChannel() => EventBusRegistry.Register(Clear);

        internal static int Count => s_handlers.Length;

        internal static void Subscribe(EventCallback<T> callback)
        {
            if (callback == null) return;

            var current = s_handlers;
            if (Array.IndexOf(current, callback) >= 0) return; // 중복 구독 방지

            var next = new EventCallback<T>[current.Length + 1];
            Array.Copy(current, next, current.Length);
            next[current.Length] = callback;
            s_handlers = next;
        }

        internal static void Unsubscribe(EventCallback<T> callback)
        {
            if (callback == null) return;

            var current = s_handlers;
            int index = Array.IndexOf(current, callback);
            if (index < 0) return;

            if (current.Length == 1)
            {
                s_handlers = Array.Empty<EventCallback<T>>();
                return;
            }

            var next = new EventCallback<T>[current.Length - 1];
            if (index > 0) Array.Copy(current, 0, next, 0, index);
            if (index < current.Length - 1) Array.Copy(current, index + 1, next, index, current.Length - index - 1);
            s_handlers = next;
        }

        internal static void Publish(in T evt)
        {
            var snapshot = s_handlers;
            for (int i = 0; i < snapshot.Length; i++)
            {
                try
                {
                    snapshot[i](in evt);
                }
                catch (Exception e)
                {
                    // 한 핸들러의 예외가 나머지 구독자의 실행을 막지 않도록 격리
                    Debug.LogException(e);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    Utils.LogError(ZString.Format("[EventBus] {0} 핸들러 예외 (구독자 {1}/{2})", typeof(T).Name, i + 1, snapshot.Length));
#endif
                }
            }
        }

        private static void Clear() => s_handlers = Array.Empty<EventCallback<T>>();
    }
}
