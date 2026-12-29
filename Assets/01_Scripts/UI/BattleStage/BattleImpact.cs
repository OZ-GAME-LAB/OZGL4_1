using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Settings;
using DiceHero.UI.Events;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 블랙잭의 타격 / 회복 연출. 화면을 흔들지 않고, 장면이 주인공 쪽으로 부드럽게 다가갔다가 돌아온다 (흔들면 어지럽다).
    /// 순서는 다가가기 → 펑(타격·회복) → 잠깐 머물기 → 원래대로. 다가가는 동안 BattlePresentationDirector가 공격과 회복을 기다려 준다.
    ///  - 타격: 닿는 순간 잠깐 멈추고(히트스톱), 맞은 캐릭터만 떤다. 배경은 어두워진다
    ///      블랙잭 공격, 그리고 블랙잭이 카운터에 반사됐을 때도 나온다 (맞은 쪽 기준). 배율이 높을수록 세다
    ///  - 회복: 멈추지 않는다. 배경이 아주 옅은 초록빛을 띤다
    /// 카메라는 건드리지 않고 배경과 BattleStage(캐릭터, 이펙트)를 함께 키운다. 주인공 쪽 배경 가장자리를 붙잡고 키우므로 화면에 빈 곳이 생기지 않는다.
    /// 멈춤은 GameSpeed.Apply()로 푼다 → 설정한 배속으로 돌아가고, 그사이 설정 창이 열렸으면 멈춘 채로 둔다.
    /// BattleStage 프리팹 맨 위 오브젝트에 붙인다. 캐릭터와 배경은 스스로 찾는다.
    /// 작성자: RMS
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleImpact : MonoBehaviour
    {
        private const float UnitsPerPixel = 0.01f;   // 640×360 화면 1픽셀 (카메라 크기 1.8)

        [Header("순서 (초)")]
        [Tooltip("타격·회복 전에 다가가는 시간. 0이면 미리 다가가지 않는다")]
        [SerializeField, Range(0f, 1f)] private float _zoomInSeconds = 0.3f;
        [Tooltip("타격의 멈춤이 풀린 뒤, 돌아가기 전에 머무는 시간")]
        [SerializeField, Min(0f)] private float _hitHoldSeconds = 0.25f;
        [Tooltip("회복한 뒤, 돌아가기 전에 머무는 시간")]
        [SerializeField, Min(0f)] private float _healHoldSeconds = 0.4f;
        [Tooltip("원래 화면으로 돌아오는 시간. 길수록 부드럽다")]
        [SerializeField, Min(0.05f)] private float _returnSeconds = 0.4f;

        [Header("타격: 멈춤 (초)")]
        [Tooltip("2배일 때 멈추는 시간")]
        [SerializeField, Range(0f, 0.4f)] private float _stopSeconds = 0.12f;
        [Tooltip("3배 이상일 때 멈추는 시간")]
        [SerializeField, Range(0f, 0.4f)] private float _maxStopSeconds = 0.2f;

        [Header("타격: 맞은 캐릭터의 떨림 (화면 픽셀)")]
        [SerializeField, Range(0f, 15f)] private float _tremblePixels = 3f;
        [SerializeField, Range(0f, 15f)] private float _maxTremblePixels = 6f;
        [Tooltip("좌우가 바뀌는 간격 (초)")]
        [SerializeField, Min(0.01f)] private float _trembleStepSeconds = 0.03f;

        [Header("타격: 다가가기와 배경")]
        [Tooltip("2배일 때 다가가는 정도 (0.06 = 6% 확대). 0이면 다가가지 않는다")]
        [SerializeField, Range(0f, 0.3f)] private float _zoom = 0.06f;
        [Tooltip("3배 이상일 때 다가가는 정도")]
        [SerializeField, Range(0f, 0.3f)] private float _maxZoom = 0.12f;
        [Tooltip("멈춘 동안의 배경 밝기. 1이면 어두워지지 않는다")]
        [SerializeField, Range(0f, 1f)] private float _backgroundBrightness = 0.4f;

        [Header("블랙잭 회복")]
        [SerializeField, Range(0f, 0.3f)] private float _healZoom = 0.08f;
        [Tooltip("배경에 입히는 색. 흰색에 가까울수록 옅고, 흰색이면 그대로다")]
        [SerializeField] private Color _healBackgroundColor = new Color(0.82f, 0.94f, 0.84f);

        private const float QuickInSeconds = 0.06f;    // 미리 다가가지 않았을 때
        private const float MaxWaitSeconds = 1.5f;     // 다가간 뒤 타격이 오지 않으면 스스로 돌아온다

        /// <summary>지금 씬에 켜져 있는 BattleImpact (없으면 null).</summary>
        public static BattleImpact Current { get; private set; }

        /// <summary>장면 상태: 크기 배율, 이동, 배경에 곱하는 색. 점 p는 p * Scale + Shift로 옮겨진다.</summary>
        private struct View
        {
            public float Scale;
            public Vector3 Shift;
            public Color Tint;

            public static View None => new View { Scale = 1f, Tint = Color.white };

            public static View Lerp(in View a, in View b, float t) => new View
            {
                Scale = Mathf.Lerp(a.Scale, b.Scale, t),
                Shift = Vector3.Lerp(a.Shift, b.Shift, t),
                Tint = Color.Lerp(a.Tint, b.Tint, t),
            };
        }

        private TurnResult _turn;

        // 멈춤 + 떨림
        private bool _stopped;
        private float _stopLeft, _stopTotal;
        private Transform _body;
        private Vector3 _bodyHome;
        private float _tremble, _stepLeft, _side;

        // 장면 (배경 + BattleStage)
        private bool _viewActive;
        private bool _waiting;   // 다가가 놓고 타격·회복을 기다리는 중
        private View _from, _to, _now;
        private float _viewTime, _in, _hold, _out;
        private Vector3 _stageHome, _stageScale;
        private Vector3 _backgroundHome, _backgroundScale;
        private SpriteRenderer _background;
        private Color _backgroundColor;
        private Bounds _edge;   // 원래 크기의 배경 영역

        private void OnEnable()
        {
            Current = this;
            SystemEventBus.Subscribe<TurnResolvedEvent>(OnTurnResolved);
            UIEventBus.Subscribe<BattleStepEvent>(OnBattleStep);
        }

        private void OnDisable()
        {
            if (Current == this) Current = null;
            SystemEventBus.Unsubscribe<TurnResolvedEvent>(OnTurnResolved);
            UIEventBus.Unsubscribe<BattleStepEvent>(OnBattleStep);
            EndStop();
            EndView();
        }

        private void OnTurnResolved(in TurnResolvedEvent e) => _turn = e.Result;

        // ================= 1) 다가가기 (Director가 공격·회복 직전에 부른다) =================

        /// <summary>곧 나갈 공격이 블랙잭 타격이면 맞을 쪽으로 다가가기 시작하고, 기다려야 할 시간을 돌려준다. 아니면 0.</summary>
        public float PrepareHit(bool attackerIsPlayer, in TurnResult r)
        {
            SideResult me = attackerIsPlayer ? r.Player : r.Enemy;
            if (me.DamageDealt <= 0 || !IsBlackjackHit(attackerIsPlayer, r, out float power)) return 0f;
            return Prepare(!attackerIsPlayer, Mathf.Lerp(_zoom, _maxZoom, power), HitTint);
        }

        /// <summary>곧 나올 회복이 블랙잭 회복이면 다가가기 시작하고, 기다려야 할 시간을 돌려준다. 아니면 0.</summary>
        public float PrepareHeal(bool isPlayer, in TurnResult r)
        {
            SideResult me = isPlayer ? r.Player : r.Enemy;
            if (me.Action != BattleAction.Heal || me.Outcome != RollOutcome.Blackjack) return 0f;
            return Prepare(isPlayer, _healZoom, _healBackgroundColor);
        }

        private float Prepare(bool towardPlayer, float zoom, Color tint)
        {
            if (_zoomInSeconds <= 0f) return 0f;
            StartView(towardPlayer, zoom, tint, _zoomInSeconds, MaxWaitSeconds, _returnSeconds);
            _waiting = _viewActive;
            return _zoomInSeconds;
        }

        // ================= 2) 펑 =================

        private void OnBattleStep(in BattleStepEvent e)
        {
            // 같은 턴에 유물로 한 번 더 회복할 때는 다시 다가가지 않는다 (진짜 블랙잭 회복은 항상 PrepareHeal이 먼저 온다)
            if (e.Step == BattleStep.Heal && e.IsBlackjack && e.Action == BattleAction.Heal && (_waiting || _zoomInSeconds <= 0f))
                Burst(e.ActorIsPlayer, _healZoom, _healBackgroundColor, _healHoldSeconds);
            else if (e.Step == BattleStep.Hit && e.Amount > 0 && IsBlackjackHit(e.ActorIsPlayer, _turn, out float power))
                PlayHit(!e.ActorIsPlayer, power);
        }

        // 때린 쪽이 블랙잭이거나, 상대의 블랙잭 공격을 카운터로 되돌려 준 경우. power: 0 = 2배, 1 = 3배 이상
        private static bool IsBlackjackHit(bool attackerIsPlayer, in TurnResult r, out float power)
        {
            SideResult me = attackerIsPlayer ? r.Player : r.Enemy;
            SideResult other = attackerIsPlayer ? r.Enemy : r.Player;
            bool own = me.Outcome == RollOutcome.Blackjack;
            bool reflected = me.CounterTriggered && other.Outcome == RollOutcome.Blackjack;
            int percent = Mathf.Max(own ? me.MultiplierPercent : 0, reflected ? other.MultiplierPercent : 0);
            power = Mathf.InverseLerp(200f, 300f, percent);
            return own || reflected;
        }

        private void PlayHit(bool targetIsPlayer, float power)
        {
            if (GameSpeed.IsPaused) return;
            float seconds = Mathf.Lerp(_stopSeconds, _maxStopSeconds, power);

            EndStop();
            Burst(targetIsPlayer, Mathf.Lerp(_zoom, _maxZoom, power), HitTint, seconds + _hitHoldSeconds);
            if (seconds <= 0f) return;

            GameObject target = Character(targetIsPlayer);
            _body = target != null && target.transform.childCount > 0 ? target.transform.GetChild(0) : null;   // 자리 오브젝트 안의 본체
            if (_body != null) _bodyHome = _body.localPosition;
            _tremble = Mathf.Lerp(_tremblePixels, _maxTremblePixels, power);
            _stepLeft = 0f;
            _side = 1f;

            _stopped = true;
            _stopLeft = _stopTotal = seconds;
            Time.timeScale = 0f;
        }

        // 다가가 있으면 그대로 hold초 머물다 돌아가고, 아니면 지금 빠르게 다가간다
        private void Burst(bool towardPlayer, float zoom, Color tint, float hold)
        {
            if (_waiting)
            {
                _waiting = false;
                _viewTime = Mathf.Max(_viewTime, _in);
                _hold = _viewTime - _in + hold;
            }
            else StartView(towardPlayer, zoom, tint, QuickInSeconds, hold, _returnSeconds);
        }

        private Color HitTint => new Color(_backgroundBrightness, _backgroundBrightness, _backgroundBrightness);

        // 배속·멈춤과 상관없이 실제 시간으로 잰다
        private void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            if (_stopped)
            {
                _stopLeft -= dt;
                if (_stopLeft > 0f) Tremble(dt);
                else EndStop();
            }
            if (_viewActive) UpdateView(dt);
        }

        // ================= 멈춤 + 떨림 =================

        // 멈춘 동안에는 캐릭터 동작도 멈춰 있어서 본체를 직접 움직여도 겹치지 않는다. 풀리기 전에 제자리로 돌려놓는다
        private void Tremble(float dt)
        {
            if (_body == null) return;
            _stepLeft -= dt;
            if (_stepLeft > 0f) return;
            _stepLeft = _trembleStepSeconds;

            float pixels = Mathf.Max(1f, Mathf.Round(_tremble * (_stopLeft / _stopTotal)));   // 잦아든다
            _side = -_side;
            // 장면이 커지는 중이라 월드 좌표는 계속 바뀐다 → 자리 오브젝트 기준으로 움직인다
            float unit = UnitsPerPixel / Mathf.Max(0.001f, Mathf.Abs(_body.parent.lossyScale.x));
            _body.localPosition = _bodyHome + new Vector3(_side * pixels * unit, 0f, 0f);
        }

        private void EndStop()
        {
            if (!_stopped) return;
            _stopped = false;
            if (_body != null) _body.localPosition = _bodyHome;
            _body = null;
            GameSpeed.Apply();
        }

        // ================= 장면 =================

        private void StartView(bool towardPlayer, float zoom, Color tint, float inSeconds, float hold, float outSeconds)
        {
            if (!_viewActive)
            {
                if (_background == null)
                {
                    var background = FindAnyObjectByType<BattleBackground>();
                    if (background != null) _background = background.GetComponentInChildren<SpriteRenderer>();
                }
                if (_background == null) return;

                _stageHome = transform.position;
                _stageScale = transform.localScale;
                _backgroundHome = _background.transform.position;
                _backgroundScale = _background.transform.localScale;
                _backgroundColor = _background.color;
                _edge = _background.bounds;
                _now = View.None;
                _viewActive = true;
            }

            // 주인공 쪽 배경 가장자리를 붙잡고 키운다 → 장면 전체가 반대쪽으로 밀리며 커지고, 어느 쪽도 비지 않는다
            GameObject target = Character(towardPlayer);
            float y = target != null ? Mathf.Clamp(target.transform.position.y, _edge.min.y, _edge.max.y) : _edge.center.y;
            var pin = new Vector3(towardPlayer ? _edge.min.x : _edge.max.x, y, 0f);

            _waiting = false;
            _from = _now;   // 이미 재생 중이면 지금 모습에서 이어 간다
            _to = new View { Scale = 1f + zoom, Shift = pin * -zoom, Tint = tint };
            _viewTime = 0f;
            _in = inSeconds;
            _hold = hold;
            _out = outSeconds;
        }

        private void UpdateView(float dt)
        {
            _viewTime += dt;
            float t = _viewTime;
            if (t < _in) _now = View.Lerp(_from, _to, Smooth(t / _in));
            else if (t < _in + _hold) _now = _to;
            else if (t < _in + _hold + _out) _now = View.Lerp(_to, View.None, Smooth((t - _in - _hold) / _out));
            else { EndView(); return; }
            ApplyView();
        }

        private void ApplyView()
        {
            transform.position = _stageHome * _now.Scale + _now.Shift;
            transform.localScale = _stageScale * _now.Scale;
            if (_background == null) return;
            _background.transform.position = _backgroundHome * _now.Scale + _now.Shift;
            _background.transform.localScale = _backgroundScale * _now.Scale;
            _background.color = _backgroundColor * _now.Tint;
        }

        private void EndView()
        {
            if (!_viewActive) return;
            _now = View.None;
            ApplyView();
            _viewActive = false;
            _waiting = false;
        }

        private static float Smooth(float t) => t * t * (3f - 2f * t);   // 천천히 출발해서 천천히 멈춘다

        // ================= 공통 =================

        private static GameObject Character(bool isPlayer)
        {
            BattleStage stage = BattleStage.Current;
            if (stage == null) return null;
            return isPlayer ? stage.Player : stage.Enemy;
        }

#if UNITY_EDITOR
        // 플레이 중에만 쓴다. 다가가기 없이 타격·회복 순간만 보여 준다
        [ContextMenu("Test/몬스터가 맞음 (2배)")]
        private void TestWeak() { if (Application.isPlaying) PlayHit(false, 0f); }

        [ContextMenu("Test/몬스터가 맞음 (3배)")]
        private void TestStrong() { if (Application.isPlaying) PlayHit(false, 1f); }

        [ContextMenu("Test/플레이어 블랙잭 회복")]
        private void TestHeal() { if (Application.isPlaying) Burst(true, _healZoom, _healBackgroundColor, _healHoldSeconds); }
#endif
    }
}
