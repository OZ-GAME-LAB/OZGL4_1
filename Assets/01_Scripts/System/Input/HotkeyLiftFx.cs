using DG.Tweening;
using UnityEngine;

namespace DiceHero.GameSystem.Hotkey
{
    /// <summary>
    /// 단축키가 가리키는 UI를 DOTween으로 살짝 들어 올리고, 벗어나면 제자리로 돌린다 (한 번에 하나만).
    /// 시간은 unscaled라 게임 배속과 무관. HotkeyManager가 선택이 바뀔 때만 부른다.
    /// 들어 올린 위치는 "원래 anchoredPosition.y + 올림량"이므로 돌릴 때는 저장한 원래 값으로 정확히 복원한다.
    /// </summary>
    internal static class HotkeyLiftFx
    {
        private const float DefaultLift = 4f;     // 기준 해상도 단위 (정수 배 스케일이라 화면에서는 4 × 배율 px)
        private const float UpSeconds = 0.12f;
        private const float DownSeconds = 0.10f;

        private static RectTransform _target;     // 지금 올라가 있는 대상
        private static Vector2 _basePos;
        private static Tween _upTween;

        private static RectTransform _returning;  // 제자리로 돌아가는 중인 대상
        private static Vector2 _returnBase;
        private static Tween _downTween;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _target = null; _returning = null; _upTween = null; _downTween = null;
        }

        /// <summary>selected가 null이면 모두 제자리로.</summary>
        public static void Apply(GameObject selected)
        {
            RectTransform next = Resolve(selected, out float lift);
            if (next != null && next == _target) return;

            if (_target != null) StartReturn(_target, _basePos);
            _target = null;
            if (next == null) return;

            // 돌아가던 중인 대상을 다시 올릴 때는 저장해 둔 원래 위치를 기준으로 쓴다
            Vector2 basePos = next.anchoredPosition;
            if (next == _returning)
            {
                basePos = _returnBase;
                KillTween(ref _downTween);
                _returning = null;
            }

            _target = next;
            _basePos = basePos;
            KillTween(ref _upTween);
            _upTween = next.DOAnchorPosY(basePos.y + lift, UpSeconds)
                .SetEase(Ease.OutQuad).SetUpdate(true).SetLink(next.gameObject);
        }

        /// <summary>매 프레임: 대상이 꺼졌거나 사라졌으면 위치를 즉시 복원한다.</summary>
        public static void Tick()
        {
            if (_target == null)
            {
                _target = null;   // 파괴된 경우 참조 정리
            }
            else if (!_target.gameObject.activeInHierarchy)
            {
                KillTween(ref _upTween);
                _target.anchoredPosition = _basePos;
                _target = null;
            }

            if (_returning != null && !_returning.gameObject.activeInHierarchy)
            {
                KillTween(ref _downTween);
                _returning.anchoredPosition = _returnBase;
                _returning = null;
            }
        }

        private static void StartReturn(RectTransform t, Vector2 basePos)
        {
            KillTween(ref _upTween);

            // 이미 돌아가던 다른 대상은 바로 제자리로
            if (_returning != null && _returning != t)
            {
                KillTween(ref _downTween);
                _returning.anchoredPosition = _returnBase;
            }

            _returning = t;
            _returnBase = basePos;

            if (!t.gameObject.activeInHierarchy) { t.anchoredPosition = basePos; _returning = null; return; }

            KillTween(ref _downTween);
            _downTween = t.DOAnchorPosY(basePos.y, DownSeconds)
                .SetEase(Ease.OutQuad).SetUpdate(true).SetLink(t.gameObject)
                .OnComplete(ClearReturning);
        }

        private static void ClearReturning()
        {
            _returning = null;
            _downTween = null;
        }

        private static RectTransform Resolve(GameObject selected, out float lift)
        {
            lift = DefaultLift;
            if (selected == null) return null;

            RectTransform rt = selected.transform as RectTransform;
            if (selected.TryGetComponent(out HotkeyLift custom))
            {
                if (custom.Ignore) return null;
                if (custom.Target != null) rt = custom.Target;
                if (custom.LiftPixels > 0f) lift = custom.LiftPixels;
            }
            return rt;
        }

        private static void KillTween(ref Tween t)
        {
            if (t != null && t.IsActive()) t.Kill();
            t = null;
        }
    }
}
