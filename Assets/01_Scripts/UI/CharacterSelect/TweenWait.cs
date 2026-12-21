using Cysharp.Threading.Tasks;
using DG.Tweening;

namespace DiceHero.UI.Title
{
    /// <summary>DOTween 트윈이 끝나거나 정리(Kill/Complete/오브젝트 파괴)될 때까지 기다린다.</summary>
    public static class TweenWait
    {
        public static UniTask Completed(this Tween tween)
        {
            if (tween == null || !tween.IsActive()) return UniTask.CompletedTask;

            var source = new UniTaskCompletionSource();
            TweenCallback previous = tween.onKill;        // 이미 걸어 둔 OnKill이 있으면 그대로 이어 부른다
            tween.OnKill(() =>
            {
                previous?.Invoke();
                source.TrySetResult();                    // 정상 종료도 자동 Kill이라 여기로 온다
            });
            return source.Task;
        }
    }
}
