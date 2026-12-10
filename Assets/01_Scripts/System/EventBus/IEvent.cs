namespace DiceHero.Core.Events
{
    /// <summary>모든 이벤트의 최상위 마커. 이벤트는 반드시 struct(권장: readonly struct)로 만든다.</summary>
    public interface IEvent { }

    /// <summary>
    /// 이벤트 콜백. in 전달로 구조체 복사를 피한다.
    /// (System.EventHandler&lt;T&gt;와 이름 충돌을 피하려고 EventCallback으로 명명)
    /// </summary>
    public delegate void EventCallback<T>(in T evt) where T : struct, IEvent;
}
