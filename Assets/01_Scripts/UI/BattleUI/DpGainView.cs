using System;
using Cysharp.Text;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 몬스터 처치 DP 획득 연출.
    ///  1) 몬스터 자리에서 DP 조각이 튀어 오르고 "+8 DP"가 뜬다
    ///  2) 조각이 하나씩 상단 스탯 바의 DP 아이콘으로 날아간다
    ///  3) 도착할 때마다 아이콘이 튀고 DP 숫자가 올라간다
    /// 조각 수는 받은 DP가 많을수록 늘어난다. 시간은 게임 배속을 따른다.
    /// DP는 전투가 끝나는 순간 지급되고 곧바로 보상 후보가 정해지므로, 보상 화면은 WhenFinished로 연출이 끝나기를 기다린다.
    /// 황금 주사위·보상·상점의 DP 변화에는 나오지 않는다.
    /// 이 오브젝트는 항상 켜 둔다. 조각 견본(_shard)과 문구는 스스로 켜고 끈다.
    /// 작성자: RMS
    /// </summary>
    public sealed class DpGainView : MonoBehaviour
    {
        [Header("연결")]
        [Tooltip("조각이 나오는 곳 (몬스터 자리)")]
        [SerializeField] private RectTransform _from;
        [Tooltip("조각이 날아가는 곳 (스탯 바의 DP 아이콘)")]
        [SerializeField] private RectTransform _to;
        [Tooltip("스탯 바의 DP 숫자. 조각이 도착할 때마다 올라간다")]
        [SerializeField] private TMP_Text _dpLabel;
        [Tooltip("조각 견본 (이 오브젝트의 자식). 시작할 때 복제해서 쓴다")]
        [SerializeField] private Image _shard;
        [Tooltip("\"+8 DP\" 문구 (이 오브젝트의 자식)")]
        [SerializeField] private TMP_Text _amountLabel;
        [Tooltip("문구 왼쪽의 DP 아이콘 (문구의 자식, 선택 사항). 글자 길이에 맞춰 자리를 잡는다")]
        [SerializeField] private Image _amountIcon;

        [Header("조각 수")]
        [SerializeField, Range(1, 20)] private int _minShards = 5;
        [SerializeField, Range(1, 20)] private int _maxShards = 12;
        [Tooltip("DP가 이만큼 늘 때마다 조각이 하나 더 나온다")]
        [SerializeField, Min(1)] private int _dpPerShard = 6;

        [Header("시간 (초)")]
        [SerializeField, Min(0.01f)] private float _burstSeconds = 0.25f;
        [SerializeField, Min(0f)] private float _holdSeconds = 0.15f;
        [SerializeField, Min(0.01f)] private float _flySeconds = 0.4f;
        [Tooltip("조각이 하나씩 출발하는 간격")]
        [SerializeField, Min(0f)] private float _staggerSeconds = 0.05f;
        [Tooltip("마지막 조각이 도착한 뒤 보상 화면이 뜰 때까지")]
        [SerializeField, Min(0f)] private float _afterSeconds = 0.25f;

        [Header("모양 (px)")]
        [SerializeField, Min(0f)] private float _burstRadius = 30f;
        [SerializeField] private float _labelOffset = 34f;
        [SerializeField] private float _labelRise = 12f;
        [Tooltip("문구와 아이콘 사이 간격")]
        [SerializeField, Min(0f)] private float _iconGap = 3f;

        private static DpGainView s_current;

        private RectTransform[] _shards;
        private Sequence _sequence;
        private Action _onFinished;
        private bool _battleEnded;   // 전투가 끝난 직후의 DP만 처치 보상으로 본다
        private bool _playing;
        private int _startDp, _totalDp, _shown;
        private bool _labelDirty;

        /// <summary>처치 DP 연출이 끝나면 실행한다. 연출 중이 아니거나 씬에 없으면 바로 실행한다.</summary>
        public static void WhenFinished(Action action)
        {
            if (s_current == null || !s_current._playing) action();
            else s_current._onFinished += action;
        }

        private void Awake()
        {
            _shards = new RectTransform[Mathf.Max(_minShards, _maxShards)];
            _shards[0] = _shard.rectTransform;
            for (int i = 1; i < _shards.Length; i++)
                _shards[i] = Instantiate(_shard, _shard.transform.parent).rectTransform;
            HideAll();
            _amountLabel.transform.SetAsLastSibling();   // 문구가 조각 위에 보이게
        }

        private void OnEnable()
        {
            s_current = this;
            SystemEventBus.Subscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Subscribe<GoldChangedEvent>(OnGoldChanged);
            SystemEventBus.Subscribe<RewardOffersGeneratedEvent>(OnOffers);
        }

        private void OnDisable()
        {
            if (s_current == this) s_current = null;
            SystemEventBus.Unsubscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
            SystemEventBus.Unsubscribe<GoldChangedEvent>(OnGoldChanged);
            SystemEventBus.Unsubscribe<RewardOffersGeneratedEvent>(OnOffers);
            _onFinished = null;
            _playing = false;
            _sequence?.Kill();
            _sequence = null;
            HideAll();
        }

        // 순서: 전투 단계 Ended → (GameFlowCoordinator) DP 지급 → 보상 후보
        private void OnPhaseChanged(in BattlePhaseChangedEvent e) => _battleEnded = e.Phase == BattlePhase.Ended;

        private void OnOffers(in RewardOffersGeneratedEvent e) => _battleEnded = false;

        private void OnGoldChanged(in GoldChangedEvent e)
        {
            if (!_battleEnded || e.Delta <= 0) return;
            _battleEnded = false;
            Play(e.Total, e.Delta);
        }

        // BattleHud가 최종 값을 먼저 써 두므로, 같은 프레임에 화면이 그려지기 전에 올라가는 중인 값으로 덮는다
        private void LateUpdate()
        {
            if (!_labelDirty) return;
            _labelDirty = false;
            _dpLabel.SetTextFormat("{0}", _shown);
        }

        // ================= 연출 =================

        private void Play(int total, int amount)
        {
            _sequence?.Kill();
            HideAll();

            _playing = true;
            _totalDp = total;
            _startDp = total - amount;
            ShowDp(_startDp);

            var parent = (RectTransform)_shard.transform.parent;
            Vector2 from = parent.InverseTransformPoint(_from.position);
            Vector2 to = parent.InverseTransformPoint(_to.position);
            int count = Mathf.Clamp(_minShards + amount / _dpPerShard - 1, _minShards, _shards.Length);

            _sequence = DOTween.Sequence();
            for (int i = 0; i < count; i++)
            {
                RectTransform shard = _shards[i];
                shard.gameObject.SetActive(true);
                shard.localPosition = from;
                shard.localScale = Vector3.one;

                // 고르게 퍼지되 위쪽으로 조금 더 튀게
                float angle = (i + Random.Range(0.2f, 0.8f)) / count * Mathf.PI * 2f;
                float radius = _burstRadius * Random.Range(0.6f, 1f);
                Vector2 burst = from + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.7f + 0.3f) * radius;
                float flyAt = _burstSeconds + _holdSeconds + i * _staggerSeconds;
                int arrived = i + 1;

                _sequence.Insert(0f, shard.DOLocalMove(burst, _burstSeconds).SetEase(Ease.OutCubic));
                _sequence.Insert(flyAt, shard.DOLocalMove(to, _flySeconds).SetEase(Ease.InQuad));
                _sequence.InsertCallback(flyAt + _flySeconds, () => OnArrived(shard, arrived, count, amount));
            }

            // "+8 DP"
            Transform label = _amountLabel.transform;
            label.gameObject.SetActive(true);
            _amountLabel.SetTextFormat("+{0} DP", amount);
            _amountLabel.alpha = 1f;
            Vector2 labelFrom = from + new Vector2(PlaceIcon(), _labelOffset);
            label.localPosition = labelFrom;
            label.localScale = Vector3.one;
            float landed = _burstSeconds + _holdSeconds + (count - 1) * _staggerSeconds + _flySeconds;
            _sequence.Insert(0f, label.DOLocalMove(labelFrom + Vector2.up * _labelRise, _burstSeconds).SetEase(Ease.OutCubic));
            float fade = Mathf.Max(0.05f, _afterSeconds);
            _sequence.Insert(landed, _amountLabel.DOFade(0f, fade));
            if (_amountIcon != null) _sequence.Insert(landed, _amountIcon.DOFade(0f, fade));

            _sequence.SetLink(gameObject).OnComplete(Finish);
        }

        // 아이콘을 글자 바로 왼쪽에 놓는다. 아이콘 + 글자가 함께 가운데에 오도록 문구를 옮길 거리를 돌려준다
        private float PlaceIcon()
        {
            if (_amountIcon == null) return 0f;

            Color color = _amountIcon.color;
            color.a = 1f;
            _amountIcon.color = color;

            RectTransform icon = _amountIcon.rectTransform;
            float iconWidth = icon.rect.width;
            float textWidth = _amountLabel.preferredWidth;
            icon.localPosition = new Vector2(-Mathf.Round(textWidth * 0.5f + _iconGap + iconWidth * 0.5f), 0f);
            return Mathf.Round((iconWidth + _iconGap) * 0.5f);
        }

        private void OnArrived(RectTransform shard, int arrived, int count, int amount)
        {
            shard.gameObject.SetActive(false);
            ShowDp(_startDp + Mathf.RoundToInt((float)amount * arrived / count));

            _to.DOKill(true);
            _to.DOPunchScale(Vector3.one * 0.25f, 0.15f, 1, 0f).SetLink(gameObject);
        }

        private void Finish()
        {
            _sequence = null;
            ShowDp(_totalDp);
            HideAll();
            _playing = false;

            Action action = _onFinished;
            _onFinished = null;
            action?.Invoke();
        }

        private void ShowDp(int value)
        {
            _shown = value;
            _labelDirty = true;
        }

        private void HideAll()
        {
            if (_shards != null)
                for (int i = 0; i < _shards.Length; i++)
                    if (_shards[i] != null) _shards[i].gameObject.SetActive(false);
            if (_amountLabel != null) _amountLabel.gameObject.SetActive(false);
        }
    }
}
