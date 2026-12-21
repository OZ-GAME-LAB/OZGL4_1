using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Title
{
    /// <summary>
    /// 캐릭터들이 원형으로 서 있고, 돌리면 다음 캐릭터가 앞(가운데)으로 오는 연출.
    /// 슬롯(Image)은 Build에서 코드로 만든다 — 프리팹을 따로 만들 필요 없음.
    /// 앞(가운데) = 크고 선명, 뒤 = 작고 흐리고 위쪽. 위치는 "연속 번호(_pos)" 하나로 계산하므로 돌리는 트윈도 값 하나만 움직인다.
    /// 모든 시간은 unscaled.
    /// </summary>
    public sealed class CharacterCarousel : MonoBehaviour
    {
        [Header("배치")]
        [Tooltip("슬롯이 만들어질 부모. 비우면 이 오브젝트.")]
        [SerializeField] private RectTransform _root;
        [SerializeField] private Vector2 _slotSize = new Vector2(96f, 96f);
        [SerializeField, Min(0f)] private float _radiusX = 130f;       // 좌우로 퍼지는 반지름
        [SerializeField, Min(0f)] private float _depthY = 28f;         // 뒤에 있을수록 이만큼 위로
        [SerializeField, Range(0.2f, 1f)] private float _backScale = 0.55f;
        [SerializeField, Range(0f, 1f)] private float _backAlpha = 0.6f;

        [Header("연출")]
        [SerializeField, Min(0.05f)] private float _rotateSeconds = 0.45f;
        [SerializeField, Min(0f)] private float _hopHeight = 14f;
        [SerializeField, Min(0.02f)] private float _hopUpSeconds = 0.12f;
        [SerializeField, Min(0.02f)] private float _hopDownSeconds = 0.18f;
        [SerializeField, Min(0.02f)] private float _flashSeconds = 0.14f;

        private sealed class Slot
        {
            public RectTransform Rt;
            public Image Body;
            public Image Flash;
            public CanvasGroup Group;
            public float Hop;
            public float Depth;
            public Tween HopTween;
            public Tween FlashTween;
            public Tween TintTween;
        }

        private readonly List<Slot> _slots = new List<Slot>(8);
        private int[] _order = new int[0];      // 현재 그려지는 순서 (뒤 → 앞)
        private int[] _applied = new int[0];    // 마지막으로 SiblingIndex에 반영한 순서
        private float _pos;                     // 연속 번호: 정수일 때 그 번호의 캐릭터가 정면
        private Tween _rotateTween;

        public int Count => _slots.Count;

        /// <summary>지금 정면에 서 있는 캐릭터 번호.</summary>
        public int CurrentIndex => _slots.Count == 0 ? 0 : Mod(Mathf.RoundToInt(_pos), _slots.Count);

        // ───────────────────────── 만들기 / 정리 ─────────────────────────

        public void Build(IReadOnlyList<Sprite> sprites)
        {
            Clear();

            RectTransform parent = _root != null ? _root : (RectTransform)transform;
            for (int i = 0; i < sprites.Count; i++)
            {
                var go = new GameObject("Character_" + i, typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
                var rt = (RectTransform)go.transform;
                rt.SetParent(parent, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0f);   // 발 밑이 기준 → 뛰어오를 때 자연스럽다
                rt.sizeDelta = _slotSize;

                var body = go.GetComponent<Image>();
                body.sprite = sprites[i];
                body.preserveAspect = true;
                body.raycastTarget = false;

                var flashGo = new GameObject("Flash", typeof(RectTransform), typeof(Image));
                var flashRt = (RectTransform)flashGo.transform;
                flashRt.SetParent(rt, false);
                flashRt.anchorMin = Vector2.zero;
                flashRt.anchorMax = Vector2.one;
                flashRt.offsetMin = flashRt.offsetMax = Vector2.zero;

                var flash = flashGo.GetComponent<Image>();
                flash.sprite = sprites[i];
                flash.preserveAspect = true;
                flash.raycastTarget = false;
                flash.color = new Color(1f, 1f, 1f, 0f);

                _slots.Add(new Slot { Rt = rt, Body = body, Flash = flash, Group = go.GetComponent<CanvasGroup>() });
            }

            _order = new int[_slots.Count];
            _applied = new int[_slots.Count];
            for (int i = 0; i < _applied.Length; i++) _applied[i] = -1;

            _pos = 0f;
            Layout();
        }

        public void Clear()
        {
            KillAll();
            for (int i = 0; i < _slots.Count; i++)
                if (_slots[i].Rt != null) Destroy(_slots[i].Rt.gameObject);
            _slots.Clear();
        }

        private void OnDestroy() => KillAll();

        private void KillAll()
        {
            if (_rotateTween != null && _rotateTween.IsActive()) _rotateTween.Kill();
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot s = _slots[i];
                if (s.HopTween != null && s.HopTween.IsActive()) s.HopTween.Kill();
                if (s.FlashTween != null && s.FlashTween.IsActive()) s.FlashTween.Kill();
                if (s.TintTween != null && s.TintTween.IsActive()) s.TintTween.Kill();
            }
        }

        // ───────────────────────── 돌리기 ─────────────────────────

        /// <summary>애니메이션 없이 바로 그 캐릭터를 정면에 세운다.</summary>
        public void SnapTo(int index)
        {
            if (_slots.Count == 0) return;
            StopMotion();
            _pos = Mod(index, _slots.Count);
            Layout();
        }

        /// <summary>한 칸씩 돌린다. dir = +1 이면 다음 캐릭터가 정면으로, -1 이면 이전 캐릭터가.</summary>
        public UniTask RotateByAsync(int dir)
        {
            if (_slots.Count < 2 || dir == 0) return UniTask.CompletedTask;
            StopMotion();   // 목적지는 멈춘 뒤의 위치로 계산해야 한다
            return RotateTween(_pos + Mathf.Sign(dir), _rotateSeconds);
        }

        /// <summary>그 캐릭터가 정면에 오도록 가까운 방향으로 돌린다.</summary>
        public UniTask RotateToAsync(int index)
        {
            int n = _slots.Count;
            if (n < 2) return UniTask.CompletedTask;
            StopMotion();

            float cur = Mod(_pos, n);
            float delta = index - cur;
            delta -= n * Mathf.Round(delta / n);   // -n/2 ~ n/2 : 가까운 쪽
            if (Mathf.Abs(delta) < 0.001f) return UniTask.CompletedTask;

            return RotateTween(_pos + delta, _rotateSeconds * Mathf.Clamp(Mathf.Abs(delta), 1f, 2f));
        }

        private UniTask RotateTween(float target, float seconds)
        {
            _rotateTween = DOTween.To(() => _pos, v => { _pos = v; Layout(); }, target, seconds)
                .SetEase(Ease.InOutCubic).SetUpdate(true).SetLink(gameObject)
                .OnKill(() => { _pos = Mod(_pos, _slots.Count); });   // 끝나면 0 ~ n 안으로 되돌림 (겉모습 그대로)
            return _rotateTween.Completed();
        }

        /// <summary>돌아가는 중이면 목적지로 바로 보낸다 (스킵용).</summary>
        public void CompleteMotion()
        {
            if (_rotateTween != null && _rotateTween.IsActive()) _rotateTween.Complete(true);
        }

        /// <summary>돌리기·뛰기 같은 움직임을 멈추고 뛰던 높이를 되돌린다.</summary>
        public void StopMotion()
        {
            if (_rotateTween != null && _rotateTween.IsActive()) _rotateTween.Kill();
            for (int i = 0; i < _slots.Count; i++)
            {
                Slot s = _slots[i];
                if (s.HopTween != null && s.HopTween.IsActive()) s.HopTween.Kill();
                s.Hop = 0f;
            }
            Layout();
        }

        // ───────────────────────── 연출 ─────────────────────────

        /// <summary>팔짝 뛰었다가 돌아온다 (가운데에 왔을 때, 해금 연출 끝, 선택 직후).</summary>
        public UniTask HopAsync(int index)
        {
            if (!IsValid(index)) return UniTask.CompletedTask;
            Slot s = _slots[index];
            if (s.HopTween != null && s.HopTween.IsActive()) s.HopTween.Kill();

            Sequence seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
            seq.Append(DOTween.To(() => s.Hop, v => { s.Hop = v; Layout(); }, _hopHeight, _hopUpSeconds).SetEase(Ease.OutQuad));
            seq.Append(DOTween.To(() => s.Hop, v => { s.Hop = v; Layout(); }, 0f, _hopDownSeconds).SetEase(Ease.InQuad));
            s.HopTween = seq;
            return seq.Completed();
        }

        /// <summary>색을 바꾼다 (검정 실루엣 → 흰색). 돌려준 트윈을 기다리면 된다.</summary>
        public Tween TintTo(int index, Color color, float seconds)
        {
            if (!IsValid(index)) return null;
            Slot s = _slots[index];
            if (s.TintTween != null && s.TintTween.IsActive()) s.TintTween.Kill();
            s.TintTween = s.Body.DOColor(color, seconds).SetUpdate(true).SetLink(gameObject);
            return s.TintTween;
        }

        /// <summary>색을 바로 바꾼다.</summary>
        public void SetTint(int index, Color color)
        {
            if (!IsValid(index)) return;
            Slot s = _slots[index];
            if (s.TintTween != null && s.TintTween.IsActive()) s.TintTween.Kill();
            s.Body.color = color;
        }

        /// <summary>"선택하기" 반짝: 하얗게 두 번 번쩍이며 살짝 커졌다 돌아온다.</summary>
        public UniTask FlashAsync(int index)
        {
            if (!IsValid(index)) return UniTask.CompletedTask;
            Slot s = _slots[index];
            if (s.FlashTween != null && s.FlashTween.IsActive()) s.FlashTween.Kill();

            s.Flash.color = new Color(1f, 1f, 1f, 0f);
            Sequence seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
            for (int k = 0; k < 2; k++)
            {
                seq.Append(s.Flash.DOFade(1f, _flashSeconds * 0.4f));
                seq.Append(s.Flash.DOFade(0f, _flashSeconds));
            }
            seq.Insert(0f, s.Rt.DOPunchScale(Vector3.one * 0.12f, _flashSeconds * 2.8f, 6, 0.6f));
            s.FlashTween = seq;
            return seq.Completed();
        }

        // ───────────────────────── 배치 계산 ─────────────────────────

        private void Layout()
        {
            int n = _slots.Count;
            if (n == 0) return;

            // 3명 미만이면 4칸짜리 원으로 본다 (2명이 정면과 옆에 서도록)
            float step = Mathf.PI * 2f / Mathf.Max(n, n < 3 ? 4 : n);

            for (int i = 0; i < n; i++)
            {
                float d = i - _pos;
                d -= n * Mathf.Floor(d / n + 0.5f);          // -n/2 ~ n/2 : 정면과의 거리(칸)
                float ang = d * step;
                float depth = (1f - Mathf.Cos(ang)) * 0.5f;   // 0 = 정면, 1 = 맨 뒤

                Slot s = _slots[i];
                s.Depth = depth;
                s.Rt.anchoredPosition = new Vector2(Mathf.Sin(ang) * _radiusX, depth * _depthY + s.Hop);
                s.Rt.localScale = Vector3.one * Mathf.Lerp(1f, _backScale, depth);
                s.Group.alpha = Mathf.Lerp(1f, _backAlpha, depth);
            }

            ApplyDrawOrder(n);
        }

        // 뒤에 있는 것부터 그린다. 순서가 바뀐 때만 SetSiblingIndex를 부른다.
        private void ApplyDrawOrder(int n)
        {
            for (int i = 0; i < n; i++) _order[i] = i;

            for (int a = 1; a < n; a++)   // 삽입 정렬: Depth 큰 것(뒤) → 작은 것(앞)
            {
                int cur = _order[a];
                int b = a - 1;
                while (b >= 0 && _slots[_order[b]].Depth < _slots[cur].Depth)
                {
                    _order[b + 1] = _order[b];
                    b--;
                }
                _order[b + 1] = cur;
            }

            bool changed = false;
            for (int i = 0; i < n; i++)
                if (_order[i] != _applied[i]) { changed = true; break; }
            if (!changed) return;

            for (int i = 0; i < n; i++)
            {
                _slots[_order[i]].Rt.SetSiblingIndex(i);
                _applied[i] = _order[i];
            }
        }

        private bool IsValid(int index) => index >= 0 && index < _slots.Count;

        private static int Mod(int v, int n) => n <= 0 ? 0 : ((v % n) + n) % n;
        private static float Mod(float v, int n) => n <= 0 ? 0f : v - n * Mathf.Floor(v / n);
    }
}
