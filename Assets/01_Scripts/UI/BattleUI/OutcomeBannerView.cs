using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 총합 공개 때의 BLACK JACK!! / BUST!! 문구 연출. BattlePresentationDirector가 부르고, 정해진 시간 안에 스스로 사라진다.
    ///  - 블랙잭: 화면이 어두워지고, 주인공 쪽(플레이어 왼쪽, 몬스터 오른쪽)에서 글자가 빠르게 들어와
    ///    가운데를 천천히 지나고, 반대쪽으로 빠르게 빠져나간다 (멈추지 않아서 움찔거리지 않는다)
    ///  - 버스트: 가운데로 떨어져 통통 튀고 삐딱하게 멈춘다. 글자 수가 적어서 블랙잭보다 크게 띄운다
    /// 카메라는 흔들지 않는다 (흔들림은 실제로 때릴 때만, BattleImpact).
    /// 시간은 Director와 같이 배속과 상관없이 흐른다. 이 오브젝트(Result_Text)는 항상 켜 둔다.
    /// 작성자: RMS
    /// </summary>
    public sealed class OutcomeBannerView : MonoBehaviour
    {
        [SerializeField] private TMP_Text _label;
        [Tooltip("화면을 어둡게 하는 전체 화면 Image (선택). L2_Dynamic 맨 위에 두면 총합과 문구만 밝게 남는다")]
        [SerializeField] private Image _dim;

        [Header("공통")]
        [SerializeField, Min(0.01f)] private float _fadeOutSeconds = 0.12f;

        [Header("블랙잭")]
        [Tooltip("들어오고 나가는 거리 (가운데에서 px). 글자가 화면 밖에 완전히 숨는 값")]
        [SerializeField, Min(0f)] private float _enterDistance = 480f;
        [SerializeField, Min(0.05f)] private float _enterSeconds = 0.32f;
        [SerializeField, Min(0.05f)] private float _exitSeconds = 0.2f;
        [Tooltip("가운데에서 천천히 흘러가는 거리 (px)")]
        [SerializeField, Min(0f)] private float _driftPixels = 16f;
        [Tooltip("빠르게 움직일 때 가로로 늘어나는 정도")]
        [SerializeField, Range(1f, 2f)] private float _stretch = 1.25f;
        [SerializeField, Range(0f, 1f)] private float _dimAlpha = 0.45f;

        [Header("버스트")]
        [Tooltip("떨어지는 높이 (px)")]
        [SerializeField, Min(0f)] private float _bustDropHeight = 110f;
        [SerializeField, Min(0.05f)] private float _dropSeconds = 0.4f;
        [Tooltip("멈췄을 때 기울어진 각도")]
        [SerializeField] private float _tilt = -7f;
        [Tooltip("글자 크기 배율 (1.333 = 글자 크기 42 → 56)")]
        [SerializeField, Range(0.5f, 2.5f)] private float _bustScale = 1.333f;
        [SerializeField, Range(0f, 1f)] private float _bustDimAlpha = 0.35f;

        private RectTransform _rect;
        private Vector2 _home;
        private Sequence _sequence;

        private void Awake()
        {
            _rect = _label.rectTransform;
            _home = _rect.anchoredPosition;
            Hide();
        }

        private void OnDisable() => Hide();

        /// <summary>문구를 띄운다. seconds가 지나면 스스로 사라진다.</summary>
        public void Play(bool isPlayer, bool bust, Color color, float seconds)
        {
            Hide();
            _label.text = bust ? "BUST!!" : "BLACK JACK!!";
            _label.color = color;
            _label.gameObject.SetActive(true);

            _sequence = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
            if (bust)
            {
                BuildBust();
                float fadeAt = Mathf.Max(0f, seconds - _fadeOutSeconds);
                _sequence.Insert(fadeAt, _label.DOFade(0f, _fadeOutSeconds));
                InsertDim(_bustDimAlpha, _dropSeconds * 0.4f, fadeAt, _fadeOutSeconds);
            }
            else BuildBlackjack(isPlayer ? -1f : 1f, seconds);
            _sequence.OnComplete(Hide);
        }

        // side = 들어오는 쪽 (-1 왼쪽, 1 오른쪽)
        private void BuildBlackjack(float side, float seconds)
        {
            float exitAt = Mathf.Max(_enterSeconds, seconds - _exitSeconds);
            float half = _driftPixels * 0.5f;
            Vector3 stretched = new Vector3(_stretch, 1f / _stretch, 1f);

            _rect.anchoredPosition = _home + new Vector2(side * _enterDistance, 0f);
            _rect.localScale = stretched;

            // 빠르게 들어와서 → 천천히 지나가고 → 반대쪽으로 빠르게
            _sequence.Insert(0f, _rect.DOAnchorPosX(_home.x + side * half, _enterSeconds).SetEase(Ease.OutCubic));
            _sequence.Insert(0f, _rect.DOScale(Vector3.one, _enterSeconds).SetEase(Ease.OutCubic));
            if (exitAt > _enterSeconds)
                _sequence.Insert(_enterSeconds, _rect.DOAnchorPosX(_home.x - side * half, exitAt - _enterSeconds).SetEase(Ease.Linear));
            _sequence.Insert(exitAt, _rect.DOAnchorPosX(_home.x - side * _enterDistance, _exitSeconds).SetEase(Ease.InCubic));
            _sequence.Insert(exitAt, _rect.DOScale(stretched, _exitSeconds).SetEase(Ease.InCubic));

            InsertDim(_dimAlpha, _enterSeconds * 0.6f, exitAt, _exitSeconds);
        }

        // 화면을 어둡게 했다가 문구가 사라질 때 같이 밝힌다
        private void InsertDim(float alpha, float inSeconds, float outAt, float outSeconds)
        {
            if (_dim == null || alpha <= 0f) return;
            SetDim(0f);
            _dim.gameObject.SetActive(true);
            _sequence.Insert(0f, _dim.DOFade(alpha, inSeconds));
            _sequence.Insert(outAt, _dim.DOFade(0f, outSeconds));
        }

        private void BuildBust()
        {
            _rect.anchoredPosition = _home + Vector2.up * _bustDropHeight;
            _rect.localScale = Vector3.one * _bustScale;
            _sequence.Insert(0f, _rect.DOAnchorPosY(_home.y, _dropSeconds).SetEase(Ease.OutBounce));
            _sequence.Insert(_dropSeconds * 0.35f, _rect.DOLocalRotate(new Vector3(0f, 0f, _tilt), _dropSeconds * 0.4f).SetEase(Ease.OutBack));
        }

        private void Hide()
        {
            if (_sequence != null)
            {
                _sequence.Kill();
                _sequence = null;
            }
            if (_rect != null)
            {
                _rect.anchoredPosition = _home;
                _rect.localScale = Vector3.one;
                _rect.localRotation = Quaternion.identity;
            }
            if (_label != null) _label.gameObject.SetActive(false);
            if (_dim != null) _dim.gameObject.SetActive(false);
        }

        private void SetDim(float alpha)
        {
            Color c = _dim.color;
            c.a = alpha;
            _dim.color = c;
        }

#if UNITY_EDITOR
        [ContextMenu("Test/플레이어 블랙잭")]
        private void TestPlayerBlackjack() => Play(true, false, new Color(0.2f, 0.45f, 1f), 0.9f);

        [ContextMenu("Test/몬스터 블랙잭")]
        private void TestEnemyBlackjack() => Play(false, false, new Color(1f, 0.25f, 0.25f), 0.9f);

        [ContextMenu("Test/플레이어 버스트")]
        private void TestPlayerBust() => Play(true, true, new Color(0.6f, 0.6f, 0.6f), 0.9f);

        [ContextMenu("Test/몬스터 버스트")]
        private void TestEnemyBust() => Play(false, true, new Color(0.6f, 0.6f, 0.6f), 0.9f);
#endif
    }
}
