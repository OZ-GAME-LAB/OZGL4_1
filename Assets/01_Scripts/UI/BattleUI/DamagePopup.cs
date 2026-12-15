using System;
using Cysharp.Text;
using DG.Tweening;
using TMPro;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 데미지/회복 숫자 팝업 하나. DamagePopupPool이 꺼내서 Play를 호출하고, 연출이 끝나면 스스로 풀에 반납한다.
    /// 픽셀 폰트가 뭉개지지 않도록 크기(Scale)는 건드리지 않고, 위치는 정수 픽셀로만 움직인다.
    /// 작성자: RMS
    /// </summary>
    
    [RequireComponent(typeof(RectTransform))]
    public sealed class DamagePopup : MonoBehaviour
    {
        [SerializeField] private TMP_Text _label;

        [Header("연출 (640×360 기준)")]
        [SerializeField, Min(0)] private int _riseDistance = 24;      // 위로 떠오르는 거리(px, 정수)
        [SerializeField, Min(0.05f)] private float _riseSeconds = 0.6f;
        [SerializeField, Min(0f)] private float _fadeDelay = 0.3f;     // 이 시간 뒤부터 투명해진다

        private Sequence _sequence;
        private Action<DamagePopup> _release;

        private void Awake()
        {
            if (_label == null) _label = GetComponent<TMP_Text>();
        }

        /// <param name="localPosition">풀 오브젝트 기준 로컬 좌표 (정수로 반올림해서 쓴다)</param>
        /// <param name="release">연출이 끝나면 호출할 반납 콜백</param>
        public void Play(Vector3 localPosition, int amount, bool isHeal, Color color, Action<DamagePopup> release)
        {
            _release = release;

            Vector3 start = new Vector3(Mathf.Round(localPosition.x), Mathf.Round(localPosition.y), 0f);
            transform.localPosition = start;

            if (isHeal) _label.SetTextFormat("+{0}", amount);
            else _label.SetTextFormat("{0}", amount);

            color.a = 1f;
            _label.color = color;

            float fadeSeconds = Mathf.Max(0.05f, _riseSeconds - _fadeDelay);

            KillSequence();
            _sequence = DOTween.Sequence()
                .Append(transform.DOLocalMoveY(start.y + _riseDistance, _riseSeconds, true).SetEase(Ease.OutCubic)) // snapping = 정수 위치
                .Insert(_fadeDelay, _label.DOFade(0f, fadeSeconds))
                .SetUpdate(true)            // 전투 연출(BattlePresentationDirector)과 같이 Time.timeScale 영향 없음
                .SetLink(gameObject)
                .OnComplete(Finish);
        }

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