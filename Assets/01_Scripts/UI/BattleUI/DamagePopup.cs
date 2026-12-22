using System;
using Cysharp.Text;
using DG.Tweening;
using TMPro;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 데미지/회복 숫자 팝업 하나. DamagePopupPool이 꺼내서 Play를 호출하고, 연출이 끝나면 스스로 풀에 반납한다.
    ///  - 피해: 하얗게 번쩍이며 커졌다 줄고, 위로 톡 튀었다가 살짝 내려앉은 뒤 사라진다
    ///  - 회복: 부드럽게 커지며 천천히 떠오른다
    ///  - 블랙잭: 더 크게 튀어나오고 좌우로 흔들리며, 조금 더 오래 남는다
    /// 픽셀 폰트가 뭉개지지 않도록 멈춰 있을 때 크기(Scale)는 항상 1이고, 숫자 크기는 폰트 크기(13의 배수)로 바꾼다.
    /// 위치는 정수 픽셀로만 움직인다.
    /// 작성자: RMS
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class DamagePopup : MonoBehaviour
    {
        [SerializeField] private TMP_Text _label;

        [Header("커졌다 줄기")]
        [Tooltip("가장 커졌을 때의 배율 (피해)")]
        [SerializeField, Min(1f)] private float _popScale = 1.4f;
        [Tooltip("가장 커졌을 때의 배율 (블랙잭)")]
        [SerializeField, Min(1f)] private float _blackjackPopScale = 1.8f;
        [SerializeField, Min(0.01f)] private float _popInSeconds = 0.08f;
        [SerializeField, Min(0.01f)] private float _popOutSeconds = 0.14f;
        [Tooltip("하얗게 번쩍였다가 제 색으로 돌아오는 시간")]
        [SerializeField, Min(0.01f)] private float _flashSeconds = 0.18f;

        [Header("피해: 톡 튀어 오르기 (640×360 기준 px)")]
        [SerializeField, Min(0)] private int _hopHeight = 20;
        [Tooltip("튀어 오른 뒤 내려앉는 거리")]
        [SerializeField, Min(0)] private int _hopFall = 8;
        [SerializeField, Min(0.01f)] private float _hopUpSeconds = 0.14f;
        [SerializeField, Min(0.01f)] private float _hopDownSeconds = 0.16f;

        [Header("회복: 떠오르기")]
        [SerializeField, Min(0)] private int _healRise = 24;

        [Header("블랙잭: 좌우 흔들림")]
        [SerializeField, Min(0)] private int _shakePixels = 4;
        [SerializeField, Min(0.01f)] private float _shakeSeconds = 0.35f;
        [Tooltip("흔들리는 동안 왕복하는 횟수")]
        [SerializeField, Min(1)] private int _shakeCount = 5;

        [Header("사라지기")]
        [Tooltip("뜬 뒤 사라지기 시작할 때까지")]
        [SerializeField, Min(0.05f)] private float _holdSeconds = 0.65f;
        [Tooltip("블랙잭일 때 더 보여 주는 시간")]
        [SerializeField, Min(0f)] private float _blackjackExtraHold = 0.25f;
        [SerializeField, Min(0.05f)] private float _vanishSeconds = 0.25f;

        private Sequence _sequence;
        private Action<DamagePopup> _release;
        private Vector3 _start;
        private float _offsetX, _offsetY;

        private void Awake()
        {
            if (_label == null) _label = GetComponent<TMP_Text>();
        }

        /// <param name="localPosition">풀 오브젝트 기준 로컬 좌표 (정수로 반올림해서 쓴다)</param>
        /// <param name="fontSize">숫자 크기. 13의 배수면 도트가 깔끔하다</param>
        /// <param name="release">연출이 끝나면 호출할 반납 콜백</param>
        public void Play(Vector3 localPosition, int amount, bool isHeal, bool isBlackjack, Color color, float fontSize, Action<DamagePopup> release)
        {
            KillSequence();
            _release = release;

            _start = localPosition;
            _offsetX = _offsetY = 0f;
            ApplyPosition();

            _label.fontSize = fontSize;
            if (isHeal) _label.SetTextFormat("+{0}", amount);
            else _label.SetTextFormat("{0}", amount);

            color.a = 1f;
            _label.color = Color.white;
            transform.localScale = Vector3.one * 0.5f;

            float pop = isBlackjack ? _blackjackPopScale : (isHeal ? 1f + (_popScale - 1f) * 0.5f : _popScale);
            float hold = _holdSeconds + (isBlackjack ? _blackjackExtraHold : 0f);

            _sequence = DOTween.Sequence();
            _sequence.Append(transform.DOScale(pop, _popInSeconds).SetEase(Ease.OutQuad));
            _sequence.Append(transform.DOScale(1f, _popOutSeconds).SetEase(Ease.InOutQuad));
            _sequence.Insert(0f, _label.DOColor(color, _flashSeconds).SetEase(Ease.InQuad));

            if (isHeal)
            {
                _sequence.Insert(0f, MoveY(0f, _healRise, hold + _vanishSeconds, Ease.OutCubic));
            }
            else
            {
                _sequence.Insert(0f, MoveY(0f, _hopHeight, _hopUpSeconds, Ease.OutQuad));
                _sequence.Insert(_hopUpSeconds, MoveY(_hopHeight, _hopHeight - _hopFall, _hopDownSeconds, Ease.OutBounce));
            }

            if (isBlackjack && _shakePixels > 0) _sequence.Insert(_popInSeconds, ShakeX());

            _sequence.Insert(hold, _label.DOFade(0f, _vanishSeconds));
            _sequence
                .SetUpdate(true)            // 전투 연출(BattlePresentationDirector)과 같이 Time.timeScale 영향 없음
                .SetLink(gameObject)
                .OnComplete(Finish);
        }

        private Tween MoveY(float from, float to, float seconds, Ease ease)
            => DOTween.To(() => from, y => { _offsetY = y; ApplyPosition(); }, to, seconds).SetEase(ease);

        // 좌우로 왕복하면서 점점 잦아든다
        private Tween ShakeX()
            => DOTween.To(() => 0f, t =>
            {
                _offsetX = Mathf.Sin(t * _shakeCount * 2f * Mathf.PI) * _shakePixels * (1f - t);
                ApplyPosition();
            }, 1f, _shakeSeconds).SetEase(Ease.Linear);

        private void ApplyPosition()
            => transform.localPosition = new Vector3(Mathf.Round(_start.x + _offsetX), Mathf.Round(_start.y + _offsetY), 0f);

        private void Finish()
        {
            _sequence = null;
            Action<DamagePopup> release = _release;
            _release = null;
            release?.Invoke(this);
        }

        private void OnDisable() => KillSequence();

        private void KillSequence()
        {
            if (_sequence == null) return;
            _sequence.Kill();
            _sequence = null;
        }
    }
}
