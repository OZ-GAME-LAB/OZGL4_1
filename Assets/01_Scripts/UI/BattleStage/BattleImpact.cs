using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Settings;
using DiceHero.UI.Events;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 블랙잭 공격의 타격감. 카메라는 움직이지 않는다 (화면 전체가 흔들리면 어지럽다).
    ///  1) 닿는 순간 게임이 아주 잠깐 멈추고(히트스톱), 그동안 맞은 캐릭터만 제자리에서 부르르 떤다
    ///  2) 배경만 어두워져서 캐릭터와 이펙트가 도드라졌다가, 멈춤이 풀리면 서서히 돌아온다
    /// 배율이 높을수록 오래 멈추고 세게 떤다.
    /// 멈춤은 GameSpeed.Apply()로 푼다 → 설정한 배속으로 돌아가고, 그사이 설정 창이 열렸으면 멈춘 채로 둔다.
    /// BattleStage 프리팹 맨 위 오브젝트에 붙인다. 캐릭터와 배경은 스스로 찾는다.
    /// 작성자: RMS
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BattleImpact : MonoBehaviour
    {
        private const float UnitsPerPixel = 0.01f;   // 640×360 화면 1픽셀 (카메라 크기 1.8)

        [Header("멈춤 (초)")]
        [Tooltip("2배일 때 멈추는 시간")]
        [SerializeField, Range(0f, 0.4f)] private float _stopSeconds = 0.12f;
        [Tooltip("3배 이상일 때 멈추는 시간")]
        [SerializeField, Range(0f, 0.4f)] private float _maxStopSeconds = 0.2f;

        [Header("맞은 캐릭터의 떨림 (화면 픽셀)")]
        [SerializeField, Range(0f, 15f)] private float _tremblePixels = 3f;
        [SerializeField, Range(0f, 15f)] private float _maxTremblePixels = 6f;
        [Tooltip("좌우가 바뀌는 간격 (초)")]
        [SerializeField, Min(0.01f)] private float _trembleStepSeconds = 0.03f;

        [Header("배경")]
        [Tooltip("멈춘 동안의 배경 밝기. 1이면 어두워지지 않는다")]
        [SerializeField, Range(0f, 1f)] private float _backgroundBrightness = 0.4f;
        [Tooltip("멈춤이 풀린 뒤 배경이 원래 밝기로 돌아오는 시간 (초)")]
        [SerializeField, Min(0.01f)] private float _backgroundReturnSeconds = 0.3f;

        private TurnResult _turn;

        private bool _stopped;
        private float _stopLeft, _stopTotal;

        private Transform _body;        // 떨고 있는 캐릭터 본체
        private Vector3 _bodyHome;
        private float _tremble, _stepLeft;
        private float _side;

        private SpriteRenderer _background;
        private Color _backgroundColor;
        private bool _dimmed;
        private float _returnLeft;

        private void OnEnable()
        {
            SystemEventBus.Subscribe<TurnResolvedEvent>(OnTurnResolved);
            UIEventBus.Subscribe<BattleStepEvent>(OnBattleStep);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<TurnResolvedEvent>(OnTurnResolved);
            UIEventBus.Unsubscribe<BattleStepEvent>(OnBattleStep);
            EndStop();
            RestoreBackground();
        }

        private void OnTurnResolved(in TurnResolvedEvent e) => _turn = e.Result;

        private void OnBattleStep(in BattleStepEvent e)
        {
            if (e.Step != BattleStep.Hit || !e.IsBlackjack || e.Amount <= 0) return;

            int percent = e.ActorIsPlayer ? _turn.Player.MultiplierPercent : _turn.Enemy.MultiplierPercent;
            Play(!e.ActorIsPlayer, Mathf.InverseLerp(200f, 300f, percent));
        }

        /// <param name="power">0 = 2배, 1 = 3배 이상</param>
        private void Play(bool targetIsPlayer, float power)
        {
            float seconds = Mathf.Lerp(_stopSeconds, _maxStopSeconds, power);
            if (seconds <= 0f || GameSpeed.IsPaused) return;

            EndStop();
            FindBody(targetIsPlayer);
            _tremble = Mathf.Lerp(_tremblePixels, _maxTremblePixels, power);
            _stepLeft = 0f;
            _side = 1f;
            DimBackground();

            _stopped = true;
            _stopLeft = _stopTotal = seconds;
            Time.timeScale = 0f;
        }

        // 배속·멈춤과 상관없이 실제 시간으로 잰다
        private void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;

            if (_stopped)
            {
                _stopLeft -= dt;
                if (_stopLeft > 0f) Tremble(dt);
                else EndStop();
                return;
            }

            if (!_dimmed) return;
            _returnLeft -= dt;
            if (_returnLeft <= 0f) RestoreBackground();
            else SetBrightness(Mathf.Lerp(1f, _backgroundBrightness, _returnLeft / _backgroundReturnSeconds));
        }

        // 멈춘 동안에는 캐릭터 동작도 멈춰 있어서 본체를 직접 움직여도 겹치지 않는다. 풀리기 전에 제자리로 돌려놓는다
        private void Tremble(float dt)
        {
            if (_body == null) return;
            _stepLeft -= dt;
            if (_stepLeft > 0f) return;
            _stepLeft = _trembleStepSeconds;

            float pixels = Mathf.Max(1f, Mathf.Round(_tremble * (_stopLeft / _stopTotal)));   // 잦아든다
            _side = -_side;
            _body.position = _bodyHome + new Vector3(_side * pixels * UnitsPerPixel, 0f, 0f);
        }

        private void EndStop()
        {
            if (!_stopped) return;
            _stopped = false;
            if (_body != null) _body.position = _bodyHome;
            _body = null;
            _returnLeft = _backgroundReturnSeconds;
            GameSpeed.Apply();
        }

        private void FindBody(bool isPlayer)
        {
            _body = null;
            BattleStage stage = BattleStage.Current;
            GameObject character = stage == null ? null : isPlayer ? stage.Player : stage.Enemy;
            if (character == null || character.transform.childCount == 0) return;
            _body = character.transform.GetChild(0);   // 바깥 오브젝트(자리) 안의 프리팹 본체
            _bodyHome = _body.position;
        }

        // ================= 배경 =================

        private void DimBackground()
        {
            if (_background == null)
            {
                var background = FindAnyObjectByType<BattleBackground>();
                if (background != null) _background = background.GetComponentInChildren<SpriteRenderer>();
            }
            if (_background == null) return;
            if (!_dimmed) _backgroundColor = _background.color;
            _dimmed = true;
            SetBrightness(_backgroundBrightness);
        }

        private void SetBrightness(float brightness)
        {
            if (_background == null) return;
            Color c = _backgroundColor * brightness;
            c.a = _backgroundColor.a;
            _background.color = c;
        }

        private void RestoreBackground()
        {
            if (!_dimmed) return;
            _dimmed = false;
            if (_background != null) _background.color = _backgroundColor;
        }

#if UNITY_EDITOR
        // 플레이 중에만 쓴다
        [ContextMenu("Test/몬스터가 맞음 (2배)")]
        private void TestWeak() { if (Application.isPlaying) Play(false, 0f); }

        [ContextMenu("Test/몬스터가 맞음 (3배)")]
        private void TestStrong() { if (Application.isPlaying) Play(false, 1f); }
#endif
    }
}
