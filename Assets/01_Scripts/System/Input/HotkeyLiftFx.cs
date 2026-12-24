using System.Collections.Generic;
using Core;
using DiceHero.UI.Common;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace DiceHero.GameSystem.Hotkey
{
    /// <summary>
    /// 단축키나 마우스가 가리키는 UI에 금색 모서리 프레임을 씌운다 (한 번에 하나만). HotkeyManager가 선택이 바뀔 때만 부른다.
    /// 예전에는 버튼을 살짝 들어 올렸지만, 마우스 올림 연출과 겹치고 눈에 덜 띄어서 프레임으로 바꿨다.
    /// 프레임은 대상의 자식으로 붙으므로 대상이 움직이거나 스크롤돼도 따라간다. 대상의 위치·크기는 건드리지 않는다.
    /// 단축키로 가리킨 대상에 TooltipTarget이 있으면 마우스를 올렸을 때와 같은 툴팁도 띄운다 (대상이 멈춘 뒤 TooltipDelay만큼 지나서).
    /// 버튼 그림 가장자리가 투명하면 그만큼 안쪽으로 붙어, 보이는 부분에만 맞는다.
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
        private static Vector4 _appliedInset;

        private const int MaxMeasureSize = 512;   // 이보다 큰 그림은 여백을 재지 않는다
        private const byte VisibleAlpha = 10;     // 이 값(0~255)보다 진하면 보이는 부분
        private static Image _targetImage;        // 대상의 그림 (없으면 null)
        private static readonly Dictionary<Sprite, Vector4> Paddings = new Dictionary<Sprite, Vector4>(16);   // 그림마다 한 번만 잰다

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
            _targetImage = null; Paddings.Clear();
        }

        /// <summary>
        /// selected가 null이면 프레임을 숨긴다.
        /// keyboard가 false(마우스)면 툴팁은 건드리지 않는다. 마우스 툴팁은 TooltipTarget이 스스로 띄우고 지운다.
        /// </summary>
        public static void Apply(GameObject selected, bool keyboard)
        {
            RectTransform next = Resolve(selected);
            if (next != null && next == _target)
            {
                // 같은 대상에서 키보드 ↔ 마우스만 바뀜: 툴팁을 누가 맡는지만 바꾼다
                _tooltip = null;
                _tooltipShown = false;
                if (keyboard) TrackTooltip(selected);
                return;
            }

            bool hadTooltip = _tooltipShown;
            Hide();
            if (hadTooltip && !keyboard) ShowHoveredTooltip();
            if (next == null || !EnsureFrame()) return;

            Canvas canvas = next.GetComponentInParent<Canvas>();
            if (canvas == null) return;

            _target = next;
            next.TryGetComponent(out _targetImage);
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
            if (keyboard) BeginTooltip(selected);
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
            _targetImage = null;
            if (_frame != null) _frame.gameObject.SetActive(false);
            HideTooltip();
            _tooltip = null;
        }

        // ───────────────────────── 툴팁 ─────────────────────────

        private static void BeginTooltip(GameObject selected)
        {
            if (TooltipView.Instance != null) TooltipView.Instance.Hide();   // 마우스로 띄워 둔 다른 툴팁은 치운다
            TrackTooltip(selected);
        }

        private static void TrackTooltip(GameObject selected)
        {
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
            if (es == null) return;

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
            Vector4 inset = VisibleInset();
            if (Mathf.Approximately(unit, _appliedUnit) && Mathf.Approximately(margin, _appliedMargin) && inset == _appliedInset) return;

            _appliedUnit = unit;
            _appliedMargin = margin;
            _appliedInset = inset;
            _image.pixelsPerUnitMultiplier = 1f / unit;
            _frame.offsetMin = new Vector2(inset.x - margin, inset.y - margin);
            _frame.offsetMax = new Vector2(margin - inset.z, margin - inset.w);
        }

        // ───────────────────────── 그림의 투명 여백 ─────────────────────────

        // 대상 테두리에서 실제로 보이는 부분까지의 거리 (x 왼쪽, y 아래, z 오른쪽, w 위 / 대상 안의 단위)
        private static Vector4 VisibleInset()
        {
            if (_targetImage == null || !_targetImage.isActiveAndEnabled || _targetImage.color.a <= 0f) return Vector4.zero;
            Sprite sprite = _targetImage.overrideSprite;
            if (sprite == null || _targetImage.type == Image.Type.Tiled) return Vector4.zero;

            Vector4 pad = GetPadding(sprite);
            if (pad == Vector4.zero) return pad;

            // 9분할: 가장자리는 늘어나지 않으므로 버튼 폭과 상관없이 여백이 그대로다
            if (_targetImage.type == Image.Type.Sliced && _targetImage.hasBorder)
            {
                float perPixel = 1f / Mathf.Max(0.01f, _targetImage.pixelsPerUnit * _targetImage.pixelsPerUnitMultiplier);
                return Vector4.Min(pad, sprite.border) * perPixel;
            }

            // 그 밖에는 그림 전체가 대상 크기에 맞춰 늘어난다
            Vector2 size = _target.rect.size;
            Vector2 source = sprite.rect.size;
            Vector2 scale = new Vector2(size.x / source.x, size.y / source.y);
            Vector2 blank = Vector2.zero;   // 비율 유지일 때 남는 자리
            if (_targetImage.preserveAspect)
            {
                float fit = Mathf.Min(scale.x, scale.y);
                blank = size - source * fit;
                scale = new Vector2(fit, fit);
            }
            Vector2 pivot = _target.pivot;
            return new Vector4(
                pad.x * scale.x + blank.x * pivot.x,
                pad.y * scale.y + blank.y * pivot.y,
                pad.z * scale.x + blank.x * (1f - pivot.x),
                pad.w * scale.y + blank.y * (1f - pivot.y));
        }

        // 그림 가장자리의 투명한 픽셀 수 (왼쪽, 아래, 오른쪽, 위)
        private static Vector4 GetPadding(Sprite sprite)
        {
            if (Paddings.TryGetValue(sprite, out Vector4 pad)) return pad;
            pad = MeasurePadding(sprite);
            Paddings.Add(sprite, pad);
            return pad;
        }

        // 그림의 Read/Write가 꺼져 있어도 읽을 수 있게 GPU에서 복사해 온다
        private static Vector4 MeasurePadding(Sprite sprite)
        {
            Texture2D source = sprite.texture;
            if (source == null) return Vector4.zero;

            Vector4 uv = DataUtility.GetOuterUV(sprite);
            int w = Mathf.RoundToInt((uv.z - uv.x) * source.width);
            int h = Mathf.RoundToInt((uv.w - uv.y) * source.height);
            if (w <= 0 || h <= 0 || w > MaxMeasureSize || h > MaxMeasureSize) return Vector4.zero;

            RenderTexture before = RenderTexture.active;
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(source, rt, new Vector2(uv.z - uv.x, uv.w - uv.y), new Vector2(uv.x, uv.y));
            RenderTexture.active = rt;
            var copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0f, 0f, w, h), 0, 0, false);
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(rt);
            Color32[] pixels = copy.GetPixels32();
            Object.Destroy(copy);

            int left = w, right = -1, bottom = h, top = -1;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (pixels[y * w + x].a <= VisibleAlpha) continue;
                    if (x < left) left = x;
                    if (x > right) right = x;
                    if (y < bottom) bottom = y;
                    if (y > top) top = y;
                }
            }
            if (right < 0) return Vector4.zero;   // 전부 투명하면 원래 크기대로

            return DataUtility.GetPadding(sprite) + new Vector4(left, bottom, w - 1 - right, h - 1 - top);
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
