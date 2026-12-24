using System.Collections.Generic;
using Core;
using DiceHero.UI.Common;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DiceHero.GameSystem.Hotkey
{
    /// <summary>
    /// 단축키가 가리키는 UI에 금색 모서리 프레임을 씌운다 (한 번에 하나만). HotkeyManager가 선택이 바뀔 때만 부른다.
    /// 예전에는 버튼을 살짝 들어 올렸지만, 마우스 올림 연출과 겹치고 눈에 덜 띄어서 프레임으로 바꿨다.
    /// 프레임은 대상의 자식으로 붙으므로 대상이 움직이거나 스크롤돼도 따라간다. 대상의 위치·크기는 건드리지 않는다.
    /// 대상에 TooltipTarget이 있으면 마우스를 올렸을 때와 같은 툴팁도 띄운다 (대상이 멈춘 뒤 TooltipDelay만큼 지나서).
    /// 그림: 04_Art/UI/Resources/HotkeyFocusFrame.png (9분할, 모서리 8px). 같은 이름으로 바꾸면 모든 화면에 적용된다.
    /// </summary>
    internal static class HotkeyLiftFx
    {
        private const string SpritePath = "HotkeyFocusFrame";
        private const float Margin = 4f;          // 대상 바깥으로 나가는 폭 (640×360 기준 px)
        private const float BreathPixels = 1f;    // 커졌다 작아지는 폭 (픽셀이 흐려지지 않게 1px씩 끊어서)
        private const float BreathSeconds = 0.4f; // 한 번 커지거나 작아져 있는 시간. 게임 배속과 무관
        private const float TooltipDelay = 0.1f;  // 빠르게 지나갈 때 깜빡이지 않고, 등장 연출이 끝난 자리에 뜨게
        private static readonly Vector2 BaseResolution = new Vector2(640f, 360f);

        private static Sprite _sprite;
        private static RectTransform _target;     // 지금 프레임이 씌워진 대상
        private static RectTransform _frame;      // 대상의 자식. 대상이 파괴되면 같이 사라지므로 필요할 때 다시 만든다
        private static Image _image;
        private static Canvas _canvas;
        private static float _shownAt;
        private static float _appliedUnit;
        private static float _appliedMargin;

        private static TooltipTarget _tooltip;    // 대상의 툴팁 (없으면 null)
        private static bool _tooltipShown;
        private static Vector3 _tooltipPos;       // 마지막으로 본 대상 위치 (움직이는 중인지 확인용)
        private static float _stillSince;
        private static readonly List<RaycastResult> Hits = new List<RaycastResult>(8);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _sprite = null; _target = null; _frame = null; _image = null; _canvas = null;
            _tooltip = null; _tooltipShown = false;
        }

        /// <summary>selected가 null이면 프레임을 숨긴다.</summary>
        public static void Apply(GameObject selected)
        {
            RectTransform next = Resolve(selected);
            if (next != null && next == _target) return;

            bool hadTooltip = _tooltipShown;
            Hide();
            if (next == null)
            {
                if (hadTooltip) ShowHoveredTooltip();
                return;
            }
            if (!EnsureFrame()) return;

            Canvas canvas = next.GetComponentInParent<Canvas>();
            if (canvas == null) return;

            _target = next;
            _canvas = canvas.rootCanvas;
            _shownAt = Time.unscaledTime;

            _frame.SetParent(next, false);
            _frame.SetAsLastSibling();
            _frame.gameObject.layer = next.gameObject.layer;
            _frame.anchorMin = Vector2.zero;
            _frame.anchorMax = Vector2.one;
            _frame.localRotation = Quaternion.identity;
            _frame.localScale = Vector3.one;
            _appliedUnit = 0f;   // 크기를 새로 맞추게
            Layout();
            _frame.gameObject.SetActive(true);
            BeginTooltip(selected);
        }

        /// <summary>매 프레임: 대상이 꺼졌으면 숨기고, 켜져 있으면 1px씩 커졌다 작아지게 한다.</summary>
        public static void Tick()
        {
            if (_target == null) { _target = null; return; }   // 파괴된 경우 참조 정리
            if (_frame == null || !_target.gameObject.activeInHierarchy) { Hide(); return; }
            Layout();
            UpdateTooltip();
        }

        private static void Hide()
        {
            _target = null;
            if (_frame != null) _frame.gameObject.SetActive(false);
            HideTooltip();
            _tooltip = null;
        }

        // ───────────────────────── 툴팁 ─────────────────────────

        private static void BeginTooltip(GameObject selected)
        {
            if (TooltipView.Instance != null) TooltipView.Instance.Hide();   // 마우스로 띄워 둔 다른 툴팁은 치운다
            selected.TryGetComponent(out _tooltip);
            _tooltipPos = selected.transform.position;
            _stillSince = Time.unscaledTime;
        }

        // 대상이 움직이는 동안에는 숨기고, 멈추면 그 자리에 띄운다
        private static void UpdateTooltip()
        {
            if (_tooltip == null) return;

            Vector3 pos = _tooltip.transform.position;
            if ((pos - _tooltipPos).sqrMagnitude > 0.01f)
            {
                _tooltipPos = pos;
                _stillSince = Time.unscaledTime;
                HideTooltip();
                return;
            }
            if (_tooltipShown || Time.unscaledTime - _stillSince < TooltipDelay) return;

            _tooltip.OnPointerEnter(null);
            _tooltipShown = true;
        }

        private static void HideTooltip()
        {
            if (_tooltipShown && _tooltip != null) _tooltip.OnPointerExit(null);
            _tooltipShown = false;
        }

        // 마우스로 바꾼 순간: 커서 아래 대상의 툴팁이 이미 떴다가 위에서 같이 꺼졌을 수 있어 다시 띄운다
        private static void ShowHoveredTooltip()
        {
            EventSystem es = EventSystem.current;
            if (es == null || es.currentSelectedGameObject == null) return;   // 선택이 사라진 것뿐이면 마우스로 바꾼 게 아니다

            es.RaycastAll(new PointerEventData(es) { position = HotkeyInput.PointerPosition }, Hits);
            if (Hits.Count > 0)
            {
                TooltipTarget hovered = Hits[0].gameObject.GetComponentInParent<TooltipTarget>();
                if (hovered != null) hovered.OnPointerEnter(null);
            }
            Hits.Clear();
        }

        // ───────────────────────── 프레임 ─────────────────────────

        // 값이 바뀔 때만 다시 그린다
        private static void Layout()
        {
            float unit = PixelUnit();
            bool wide = Mathf.FloorToInt((Time.unscaledTime - _shownAt) / BreathSeconds) % 2 == 1;
            float margin = (Margin + (wide ? BreathPixels : 0f)) * unit;
            if (Mathf.Approximately(unit, _appliedUnit) && Mathf.Approximately(margin, _appliedMargin)) return;

            _appliedUnit = unit;
            _appliedMargin = margin;
            _image.pixelsPerUnitMultiplier = 1f / unit;
            _frame.offsetMin = new Vector2(-margin, -margin);
            _frame.offsetMax = new Vector2(margin, margin);
        }

        /// <summary>
        /// 640×360 기준 1px이 대상 안에서는 몇 단위인지. 게임 화면(640×360)과 타이틀(1920×1080 + Scale 3)은 1,
        /// 타이틀에서 Scale이 1인 UI는 3. 캔버스마다 기준이 달라도 프레임 굵기가 같게 보인다.
        /// </summary>
        private static float PixelUnit()
        {
            float canvasScale = _canvas != null ? _canvas.transform.lossyScale.y : 0f;
            if (canvasScale <= 0f) return 1f;

            float screenPerPixel = Mathf.Sqrt(Screen.width / BaseResolution.x * (Screen.height / BaseResolution.y));   // Canvas Scaler Match 0.5와 같은 식
            float screenPerUnit = _target.lossyScale.y / canvasScale * _canvas.scaleFactor;
            if (screenPerUnit <= 0f) return 1f;   // 팝업이 크기 0에서 튀어나오는 첫 순간
            return Mathf.Clamp(screenPerPixel / screenPerUnit, 0.25f, 4f);
        }

        private static bool EnsureFrame()
        {
            if (_frame != null) return true;

            if (_sprite == null) _sprite = Resources.Load<Sprite>(SpritePath);
            if (_sprite == null)
            {
                Utils.LogWarning("[Hotkey] 선택 프레임 그림이 없습니다 (04_Art/UI/Resources/HotkeyFocusFrame.png).");
                return false;
            }

            var go = new GameObject("[HotkeyFocusFrame]", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(LayoutElement));
            go.SetActive(false);
            go.GetComponent<LayoutElement>().ignoreLayout = true;   // 대상에 Layout Group이 있어도 자리를 차지하지 않게
            _frame = (RectTransform)go.transform;
            _image = go.GetComponent<Image>();
            _image.sprite = _sprite;
            _image.type = Image.Type.Sliced;
            _image.fillCenter = false;
            _image.raycastTarget = false;   // 마우스를 가로채지 않게
            return true;
        }

        private static RectTransform Resolve(GameObject selected)
        {
            if (selected == null) return null;
            if (selected.TryGetComponent(out HotkeyLift custom))
            {
                if (custom.Ignore) return null;
                if (custom.Target != null) return custom.Target;
            }
            return selected.transform as RectTransform;
        }
    }
}
