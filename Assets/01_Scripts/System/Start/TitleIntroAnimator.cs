using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Title
{
    /// <summary>
    /// 타이틀 등장 연출 (연출만 담당, 버튼 로직은 TitleScreen이 한다).
    /// 1) 제목·소제목: 투명 → 위에서 천천히 내려오며 나타남 → 끝나면 씬을 떠날 때까지 위아래로 살짝 떠다님
    /// 2) 버튼: 위에서부터 차례로, 왼쪽에서 오른쪽으로 슬라이드하며 서서히 나타나 멈춤
    /// 모든 시간은 unscaled. 버튼은 건드리는 값이 anchoredPosition.x / CanvasGroup.alpha뿐이라,
    /// 단축키 들어올리기(HotkeyLiftFx, anchoredPosition.y)와 축이 겹치지 않는다.
    /// </summary>
    public sealed class TitleIntroAnimator : MonoBehaviour
    {
        [Header("제목 (RawImage / TMP 어느 것이든 연결)")]
        [SerializeField] private Graphic _title;
        [SerializeField] private Graphic _subtitle;
        [SerializeField, Min(0f)] private float _dropDistance = 40f;       // 시작 위치가 제자리보다 얼마나 위인지 (기준 해상도 단위)
        [SerializeField, Min(0.05f)] private float _titleSeconds = 1.2f;
        [SerializeField, Min(0f)] private float _subtitleDelay = 0.35f;
        [SerializeField, Min(0.05f)] private float _subtitleSeconds = 1.0f;

        [Header("대기 모션 (등장 후)")]
        [SerializeField, Min(0f)] private float _titleAmplitude = 4f;
        [SerializeField, Min(0.2f)] private float _titlePeriod = 2.4f;     // 한 번 올라갔다 내려오는 시간
        [SerializeField, Min(0f)] private float _subtitleAmplitude = 3f;
        [SerializeField, Min(0.2f)] private float _subtitlePeriod = 2.9f;  // 제목과 주기를 달리해 어긋나게

        [Header("버튼 (위에서부터 순서대로)")]
        [SerializeField] private Button[] _buttons;
        [SerializeField, Min(0f)] private float _buttonsStartAt = 1.5f;
        [SerializeField, Min(0.05f)] private float _buttonSeconds = 0.45f;
        [SerializeField, Min(0f)] private float _buttonInterval = 0.18f;
        [SerializeField, Min(0f)] private float _slideDistance = 60f;      // 왼쪽으로 이만큼 떨어진 곳에서 출발

        private readonly List<Tween> _idleTweens = new List<Tween>(2);
        private CanvasGroup[] _groups;
        private Sequence _seq;
        private bool _played;

        private void Awake()
        {
            // 첫 프레임부터 보이지 않게 (연출 시작 전에 깜빡이지 않도록)
            SetAlpha(_title, 0f);
            SetAlpha(_subtitle, 0f);

            int n = _buttons != null ? _buttons.Length : 0;
            _groups = new CanvasGroup[n];
            for (int i = 0; i < n; i++)
            {
                if (_buttons[i] == null) continue;
                if (!_buttons[i].TryGetComponent(out CanvasGroup g)) g = _buttons[i].gameObject.AddComponent<CanvasGroup>();
                g.alpha = 0f;
                g.blocksRaycasts = false;   // 등장하는 동안 마우스 클릭도 받지 않는다
                _groups[i] = g;
            }
        }

        /// <summary>연출이 끝날 때까지 기다린다. 끝나면 대기 모션이 이미 돌고 있다.</summary>
        public async UniTask PlayAsync(CancellationToken token)
        {
            if (_played) return;
            _played = true;

            // 레이아웃이 자리를 잡은 뒤의 위치를 "제자리"로 기록하기 위해 한 프레임 기다린다 (그동안 전부 투명)
            await UniTask.Yield(PlayerLoopTiming.Update, token);

            _seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);

            AddDrop(_title, 0f, _titleSeconds, _titleAmplitude, _titlePeriod);
            AddDrop(_subtitle, _subtitleDelay, _subtitleSeconds, _subtitleAmplitude, _subtitlePeriod);

            int slot = 0;
            for (int i = 0; i < _groups.Length; i++)
            {
                if (_groups[i] == null) continue;
                AddSlide((RectTransform)_buttons[i].transform, _groups[i], _buttonsStartAt + slot * _buttonInterval);
                slot++;
            }

            var done = new UniTaskCompletionSource();
            _seq.OnKill(() => done.TrySetResult());   // 정상 종료·Skip·오브젝트 파괴 모두 여기로 온다
            await done.Task;

            FinishButtons();
        }

        /// <summary>연출을 즉시 끝낸다 (아무 키나 눌러 건너뛰기 등에 연결).</summary>
        public void Skip()
        {
            if (_seq != null && _seq.IsActive()) _seq.Complete(true);   // true: 대기 모션 시작 콜백도 실행
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _idleTweens.Count; i++)
                if (_idleTweens[i] != null && _idleTweens[i].IsActive()) _idleTweens[i].Kill();
            _idleTweens.Clear();
        }

        // ───────────────────────── 구성 ─────────────────────────

        private void AddDrop(Graphic g, float at, float seconds, float amplitude, float period)
        {
            if (g == null) return;

            RectTransform rt = g.rectTransform;
            Vector2 rest = rt.anchoredPosition;

            rt.anchoredPosition = new Vector2(rest.x, rest.y + _dropDistance);

            _seq.Insert(at, rt.DOAnchorPosY(rest.y, seconds).SetEase(Ease.OutCubic));
            _seq.Insert(at, FadeTo(g, 1f, seconds * 0.8f));
            _seq.InsertCallback(at + seconds, () => StartIdle(rt, rest.y, amplitude, period));
        }

        private void AddSlide(RectTransform rt, CanvasGroup group, float at)
        {
            Vector2 rest = rt.anchoredPosition;
            rt.anchoredPosition = new Vector2(rest.x - _slideDistance, rest.y);

            _seq.Insert(at, rt.DOAnchorPosX(rest.x, _buttonSeconds).SetEase(Ease.OutCubic));
            _seq.Insert(at, DOTween.To(() => group.alpha, v => group.alpha = v, 1f, _buttonSeconds * 0.8f).SetEase(Ease.OutQuad));
        }

        private void StartIdle(RectTransform rt, float restY, float amplitude, float period)
        {
            if (amplitude <= 0f || rt == null) return;
            // 제자리 → 위 → 제자리를 부드럽게 반복 (씬이 바뀌면 SetLink로 자동 정리)
            Tween t = rt.DOAnchorPosY(restY + amplitude, period * 0.5f)
                .SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo)
                .SetUpdate(true).SetLink(rt.gameObject);
            _idleTweens.Add(t);
        }

        private void FinishButtons()
        {
            // 연출이 끝나면 클릭을 받도록 되돌린다 (눌러도 되는지는 Button.interactable이 정한다 = TitleScreen)
            for (int i = 0; i < _groups.Length; i++)
            {
                if (_groups[i] == null) continue;
                _groups[i].alpha = 1f;
                _groups[i].blocksRaycasts = true;
            }
        }

        // ───────────────────────── 보조 ─────────────────────────

        private static Tween FadeTo(Graphic g, float a, float seconds)
        {
            return DOTween.ToAlpha(() => g.color, c => g.color = c, a, seconds).SetEase(Ease.OutQuad);
        }

        private static void SetAlpha(Graphic g, float a)
        {
            if (g == null) return;
            Color c = g.color;
            c.a = a;
            g.color = c;
        }
    }
}
