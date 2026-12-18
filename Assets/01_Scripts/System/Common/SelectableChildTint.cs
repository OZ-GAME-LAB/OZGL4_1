using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Common
{
    /// <summary>
    /// 버튼(Selectable)이 비활성화되면 자식 글자·아이콘까지 버튼 이미지와 같은 색으로 어둡게 만든다 (RMS).
    /// - 반투명 없이 어둡게만: 버튼의 Disabled Color 알파는 실행 중 항상 255로 고정하고, 자식에는 RGB만 곱한다.
    /// - 색은 버튼의 Colors > Disabled Color × Color Multiplier를 그대로 쓴다. 어두운 정도는 그 한 곳에서만 정한다.
    /// - Graphic.color는 건드리지 않고 CanvasRenderer 색만 곱한다(CrossFadeColor).
    ///   그래서 다른 스크립트가 글자 색을 바꿔도 서로 덮어쓰지 않고, 원래 색을 따로 기억할 필요도 없다.
    /// - 버튼의 Target Graphic은 버튼이 직접 칠하므로 여기서는 건너뛴다.
    /// - interactable을 바꾸는 쪽(ActionCardsPanel 등)은 고칠 필요가 없다. 바뀌면 다음 프레임 전에 알아서 따라간다.
    ///   CanvasGroup.interactable로 막혀도 같이 어두워진다.
    /// 상점·보상 버튼 등 다른 버튼에도 그대로 붙여 쓸 수 있다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Selectable))]
    public sealed class SelectableChildTint : MonoBehaviour
    {
        [Tooltip("버튼 Transition이 Color Tint가 아닐 때 쓰는 비활성 색")]
        [SerializeField] private Color _fallbackDisabledColor = new Color(0.45f, 0.45f, 0.45f, 1f);

        private Selectable _selectable;
        private Graphic[] _graphics;
        private bool _lastInteractable;

        private void Awake()
        {
            _selectable = GetComponent<Selectable>();
            _graphics = GetComponentsInChildren<Graphic>(true);
            ForceOpaqueDisabledColor();
        }

        // 비활성일 때 반투명해지지 않게: 인스펙터의 Disabled Color 알파가 몇이든 255로 고정한다 (실행 중에만, 에셋은 그대로)
        private void ForceOpaqueDisabledColor()
        {
            ColorBlock cb = _selectable.colors;
            Color c = cb.disabledColor;
            if (c.a >= 1f) return;
            c.a = 1f;
            cb.disabledColor = c;
            _selectable.colors = cb;
        }

        private void OnEnable()
        {
            _lastInteractable = _selectable.IsInteractable();
            Apply(_lastInteractable, instant: true);   // 켜지는 순간 바로 맞춘다 (페이드 없이)
        }

        private void LateUpdate()
        {
            bool now = _selectable.IsInteractable();
            if (now == _lastInteractable) return;
            _lastInteractable = now;
            Apply(now, instant: false);
        }

        private void Apply(bool interactable, bool instant)
        {
            Color color = interactable ? Color.white : DisabledColor();
            float duration = instant ? 0f : FadeDuration();
            Graphic target = _selectable.targetGraphic;

            for (int i = 0; i < _graphics.Length; i++)
            {
                Graphic g = _graphics[i];
                if (g == null || g == target) continue;
                g.CrossFadeColor(color, duration, true, false);   // 배속과 상관없이, 알파는 건드리지 않음(어둡게만)
            }
        }

        private Color DisabledColor()
        {
            if (_selectable.transition != Selectable.Transition.ColorTint) return _fallbackDisabledColor;
            ColorBlock cb = _selectable.colors;
            return cb.disabledColor * cb.colorMultiplier;
        }

        private float FadeDuration()
            => _selectable.transition == Selectable.Transition.ColorTint ? _selectable.colors.fadeDuration : 0f;
    }
}
