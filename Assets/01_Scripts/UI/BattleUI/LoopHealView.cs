using Cysharp.Text;
using Data;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.UI.Events;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 루프를 넘길 때의 체력 회복 연출.
    /// 회복은 보스 보상을 받는 순간 로직에서 조용히 끝나므로, 다음 전투에서 플레이어가 자리에 선 뒤에 보여 준다.
    ///  1) 달려 나오는 동안 HP 바는 회복 전 값
    ///  2) 화면 가운데에 "1루프 클리어! / 체력 30 회복"이 먼저 떠서 왜 회복되는지 알려 준다
    ///  3) 회복 이펙트(BattleEffectPool의 Loop Heal 칸) + 초록 숫자 + 하트가 떠오르며 HP 바와 숫자가 차오른다
    /// 언제 시작할지는 StageIntroView가 정한다 (그동안 입력도 막아 준다).
    /// 새 루프의 첫 노드가 상점이면 그다음 전투에서 나온다. 체력이 가득 차 있었으면 나오지 않는다.
    /// 이 오브젝트는 항상 켜 두고 플레이어 발밑에 놓는다. 하트는 이 위치에서 떠오른다.
    /// 작성자: RMS
    /// </summary>
    public sealed class LoopHealView : MonoBehaviour
    {
        [Header("연결")]
        [Tooltip("플레이어 HP 바 (PlayerHP_Fill)")]
        [SerializeField] private HpBarView _hpBar;
        [Tooltip("하트 견본 (이 오브젝트의 자식). 시작할 때 복제해서 쓴다")]
        [SerializeField] private Image _heart;
        [Tooltip("\"1루프 클리어! / 체력 30 회복\" 문구 (이 오브젝트의 자식, 선택 사항). 내용은 아래 Caption Format으로 채운다")]
        [SerializeField] private TMP_Text _caption;
        [Tooltip("{0} = 클리어한 루프, {1} = 회복량")]
        [SerializeField, TextArea(2, 3)] private string _captionFormat = "{0}루프 클리어!\n<size=14><color=#8CFF9E>체력 {1} 회복</color></size>";

        [Header("시간 (초, 배속을 따름)")]
        [Tooltip("문구가 뜬 뒤 회복이 시작될 때까지 (문구를 먼저 읽게)")]
        [SerializeField, Min(0f)] private float _captionLeadSeconds = 0.5f;
        [Tooltip("HP 바와 숫자가 차오르는 시간")]
        [SerializeField, Min(0.05f)] private float _fillSeconds = 0.8f;
        [Tooltip("하트 하나가 떠올라 사라지는 시간")]
        [SerializeField, Min(0.1f)] private float _riseSeconds = 0.6f;
        [Tooltip("하트가 하나씩 나오는 간격")]
        [SerializeField, Min(0f)] private float _staggerSeconds = 0.06f;
        [Tooltip("다 끝난 뒤 전투를 시작할 때까지")]
        [SerializeField, Min(0.05f)] private float _afterSeconds = 0.2f;

        [Header("하트")]
        [SerializeField, Range(1, 20)] private int _heartCount = 10;
        [Tooltip("좌우로 퍼지는 폭 (가운데에서 px)")]
        [SerializeField, Min(0f)] private float _spreadX = 28f;
        [Tooltip("떠오르는 높이 (px)")]
        [SerializeField, Min(0f)] private float _riseHeight = 55f;

        private static LoopHealView s_current;

        private Image[] _hearts;
        private Sequence _sequence;
        private int _hp;          // 마지막으로 알려진 플레이어 체력 (루프 회복은 이벤트로 오지 않는다)
        private int _pending;     // 아직 보여 주지 않은 회복량
        private bool _holdBar;    // 이번 프레임에 HP 바를 회복 전 값으로 되돌린다

        /// <summary>보여 줄 루프 회복이 있으면 연출에 걸리는 시간, 없으면 0.</summary>
        public static float PendingSeconds => s_current != null && s_current._pending > 0 ? s_current.TotalSeconds : 0f;

        /// <summary>기다리던 루프 회복 연출을 시작한다. 없으면 아무 일도 하지 않는다.</summary>
        public static void Play()
        {
            if (s_current != null && s_current._pending > 0) s_current.PlayPending();
        }

        private float HealAt => _caption != null ? _captionLeadSeconds : 0f;

        private float TotalSeconds => HealAt + Mathf.Max(_fillSeconds, (_heartCount - 1) * _staggerSeconds + _riseSeconds) + _afterSeconds;

        private void Awake()
        {
            _hearts = new Image[_heartCount];
            _hearts[0] = _heart;
            for (int i = 1; i < _hearts.Length; i++) _hearts[i] = Instantiate(_heart, _heart.transform.parent);
            HideAll();
        }

        private void OnEnable()
        {
            s_current = this;
            SystemEventBus.Subscribe<RunStartedEvent>(OnRunStarted);
            SystemEventBus.Subscribe<HpChangedEvent>(OnHpChanged);
            SystemEventBus.Subscribe<LoopStartedEvent>(OnLoopStarted);
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
        }

        private void OnDisable()
        {
            if (s_current == this) s_current = null;
            SystemEventBus.Unsubscribe<RunStartedEvent>(OnRunStarted);
            SystemEventBus.Unsubscribe<HpChangedEvent>(OnHpChanged);
            SystemEventBus.Unsubscribe<LoopStartedEvent>(OnLoopStarted);
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            _sequence?.Kill();
            _sequence = null;
            _pending = 0;
            _holdBar = false;
            HideAll();
        }

        // ================= 회복량 알아내기 =================

        private void OnRunStarted(in RunStartedEvent e) => _pending = 0;

        private void OnHpChanged(in HpChangedEvent e)
        {
            if (e.IsPlayer) _hp = e.Current;
        }

        // 이때 RunState의 체력은 이미 회복된 값이다. 마지막으로 알려진 체력과의 차이가 회복량
        // (새 게임·이어 하기는 바로 앞에서 체력을 알려 주므로 차이가 0)
        private void OnLoopStarted(in LoopStartedEvent e)
        {
            _pending = 0;
            if (_hp <= 0 || !Data.Run.HasRun) return;

            RunState run = Data.Run.Current;
            int max = Mathf.CeilToInt(run.MaxHp * Mathf.Clamp01(GameData.Config.loopHealRatio));
            _pending = Mathf.Clamp(run.Hp - _hp, 0, max);
        }

        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            if (e.Encounter.IsBattle && _pending > 0) _holdBar = true;
        }

        // 전투가 시작되면서 BattleHud가 회복된 체력을 바로 그리므로, 화면에 나오기 전에 회복 전 값으로 덮는다
        private void LateUpdate()
        {
            if (!_holdBar) return;
            _holdBar = false;
            if (Data.Run.HasRun) ShowHp(Data.Run.Current.Hp - _pending);
        }

        // ================= 연출 =================

        private void PlayPending()
        {
            int amount = _pending;
            _pending = 0;
            if (!Data.Run.HasRun) return;

            _sequence?.Kill();
            HideAll();

            int after = Data.Run.Current.Hp;
            float healAt = HealAt;

            _sequence = DOTween.Sequence();
            _sequence.InsertCallback(healAt, () =>
            {
                if (BattleStage.Current != null) BattleStage.Current.PlayLoopHeal();
                UIEventBus.Publish(new DamageTextRequestedEvent(true, amount, true));   // 초록 숫자 + 회복 효과음
            });
            _sequence.Insert(healAt, DOVirtual.Float(after - amount, after, _fillSeconds, v => ShowHp(Mathf.RoundToInt(v))).SetEase(Ease.OutQuad));

            for (int i = 0; i < _hearts.Length; i++) InsertHeart(_hearts[i], i, healAt);

            if (_caption != null)
            {
                _caption.SetTextFormat(_captionFormat, Data.Run.Current.Loop - 1, amount);
                _caption.gameObject.SetActive(true);
                _caption.alpha = 1f;
                Transform caption = _caption.transform;
                caption.localScale = Vector3.one * 0.5f;
                _sequence.Insert(0f, caption.DOScale(Vector3.one, 0.2f).SetEase(Ease.OutBack));
                float fade = Mathf.Min(0.2f, _afterSeconds);
                _sequence.Insert(TotalSeconds - fade, _caption.DOFade(0f, fade));
            }

            _sequence.SetLink(gameObject).OnComplete(Finish);
        }

        private void InsertHeart(Image heart, int index, float startAt)
        {
            // 왼쪽·오른쪽 번갈아 나오게
            float side = index % 2 == 0 ? -1f : 1f;
            var from = new Vector2(Mathf.Round(side * Random.Range(0.15f, 1f) * _spreadX), Mathf.Round(Random.Range(-4f, 8f)));
            float at = startAt + index * _staggerSeconds;
            Transform t = heart.transform;

            t.localPosition = from;
            t.localScale = Vector3.one * 0.5f;
            SetAlpha(heart, 1f);
            _sequence.InsertCallback(at, () => heart.gameObject.SetActive(true));
            _sequence.Insert(at, t.DOScale(Vector3.one, _riseSeconds * 0.25f).SetEase(Ease.OutBack));
            _sequence.Insert(at, t.DOLocalMoveY(from.y + _riseHeight, _riseSeconds).SetEase(Ease.OutQuad));
            _sequence.Insert(at + _riseSeconds * 0.6f, heart.DOFade(0f, _riseSeconds * 0.4f));
        }

        private void Finish()
        {
            _sequence = null;
            if (Data.Run.HasRun) ShowHp(Data.Run.Current.Hp);
            HideAll();
        }

        private void ShowHp(int hp) => _hpBar.Set(hp, Data.Run.Current.MaxHp, true);

        private static void SetAlpha(Image image, float alpha)
        {
            Color color = image.color;
            color.a = alpha;
            image.color = color;
        }

        private void HideAll()
        {
            if (_hearts != null)
                for (int i = 0; i < _hearts.Length; i++)
                    if (_hearts[i] != null) _hearts[i].gameObject.SetActive(false);
            if (_caption != null) _caption.gameObject.SetActive(false);
        }
    }
}
