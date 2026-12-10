using System.Runtime.CompilerServices;

namespace DiceHero.Core.Events
{
    /// <summary>UI·연출 이벤트 전용 마커.</summary>
    public interface IUIEvent : IEvent { }

    /// <summary>UI·연출 이벤트 버스. IUIEvent를 구현한 struct만 발행/구독할 수 있다.</summary>
    public static class UIEventBus
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Subscribe<T>(EventCallback<T> callback) where T : struct, IUIEvent
            => EventChannel<T>.Subscribe(callback);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Unsubscribe<T>(EventCallback<T> callback) where T : struct, IUIEvent
            => EventChannel<T>.Unsubscribe(callback);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void Publish<T>(in T evt) where T : struct, IUIEvent
            => EventChannel<T>.Publish(in evt);

        /// <summary>디버그/테스트용 현재 구독자 수.</summary>
        public static int SubscriberCount<T>() where T : struct, IUIEvent
            => EventChannel<T>.Count;
    }
}
