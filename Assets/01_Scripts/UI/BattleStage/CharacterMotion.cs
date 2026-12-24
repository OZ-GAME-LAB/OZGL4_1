using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 전투 캐릭터 한 명의 동작 (공격 / 피격 / 회복 / 사망 / 원래대로).
    /// BattleStage가 캐릭터를 세울 때 자동으로 붙인다. 직접 붙일 필요 없음.
    ///
    /// 캐릭터 종류를 스스로 알아내서 맞는 방식으로 모션을 튼다.
    ///  - SPUM 유닛 (SPUM_Prefabs가 있음)        → PlayAnimation(ATTACK / DAMAGED / DEATH / IDLE)
    ///  - Pixem 캐릭터 (Animator에 "Hit" 트리거) → 트리거 (공격 트리거 이름은 BattleStage에서 지정)
    ///      Pixem 애니메이터는 모션이 끝나도 Idle로 돌아가는 연결이 없어서, 모션 길이만큼 지난 뒤 Idle 트리거를 직접 건다.
    ///  - 그 밖 (슬라임처럼 모션이 없는 그림)     → 트윈만 (찌그러짐·통통 튐 + 가만히 있을 때 숨쉬듯 늘었다 줄었다)
    ///      프리팹에 SpriteMotionFrames가 있으면 공격은 점프 그림으로 상대에게 뛰어들었다가 돌아온다.
    /// 셋 다 공통으로 트윈 연출이 붙는다: 공격 때 상대 쪽으로 튀어 나갔다 돌아옴, 피격 때 밀림 + 빨간 깜빡임,
    /// 회복 때 초록 깜빡임, 사망 때 서서히 사라짐.
    ///
    /// 구조: 바깥 오브젝트(BattleStage가 자리·크기·좌우를 정함) 안에 프리팹 본체가 있고, 이 스크립트는 본체만 움직인다.
    /// 그래서 자리 맞추기 값과 동작이 서로 덮어쓰지 않는다.
    /// 시간은 게임 속도를 따른다 (설정창이 열려 멈추면 같이 멈춤).
    /// 작성자: RMS
    /// </summary>
    public sealed class CharacterMotion : MonoBehaviour
    {
        [Serializable]
        public sealed class Settings
        {
            [Header("공격 (상대 쪽으로 튀어 나감)")]
            [Min(0f)] public float lungeDistance = 0.25f;
            [Min(0.01f)] public float lungeOutSeconds = 0.1f;
            [Min(0.01f)] public float lungeBackSeconds = 0.2f;

            [Header("피격")]
            [Min(0f)] public float knockbackDistance = 0.08f;
            [Min(0.01f)] public float knockbackSeconds = 0.18f;
            public Color hitColor = new Color(1f, 0.35f, 0.35f);

            [Header("회복")]
            public Color healColor = new Color(0.45f, 1f, 0.45f);

            [Header("깜빡임 (피격·회복 공통)")]
            [Min(0.01f)] public float flashSeconds = 0.3f;

            [Header("사망")]
            [Tooltip("사망 모션이 보인 뒤 사라지기 시작할 때까지")]
            [Min(0f)] public float deathFadeDelay = 0.6f;
            [Min(0.01f)] public float deathFadeSeconds = 0.5f;

            [Header("모션 없는 그림 (슬라임 등) 대기 동작")]
            [Tooltip("숨쉬듯 늘었다 줄었다 하는 정도 (0이면 끔)")]
            [Range(0f, 0.3f)] public float idleBreath = 0.06f;
            [Min(0.05f)] public float idleBreathSeconds = 0.7f;

            [Header("모션 없는 그림의 점프 공격 (SpriteMotionFrames가 있을 때)")]
            [Min(0f)] public float jumpDistance = 0.35f;
            [Tooltip("점프 높이 (월드 단위)")]
            [Min(0f)] public float jumpPower = 0.3f;
            [Tooltip("상대에게 닿을 때까지 (이때 상대가 맞는다)")]
            [Min(0.05f)] public float jumpSeconds = 0.3f;
            [Min(0.05f)] public float jumpBackSeconds = 0.25f;

            [Header("모션 없는 그림의 등장 (달리기 대신 통통 뛰어 들어옴)")]
            [Min(1)] public int enterHops = 3;

            [Header("SPUM 대기(Idle) 모션 속도")]
            [Tooltip("SPUM 유닛(몬스터)이 가만히 있을 때만 이 속도로. 1 = 원래 속도, 0.7 = 70%. 공격·피격·사망은 원래 속도")]
            [Range(0.1f, 2f)] public float spumIdleSpeed = 0.7f;

            [Header("Pixem")]
            [Tooltip("모션 길이를 못 찾았을 때 Idle로 돌아가기까지 (초)")]
            [Min(0.05f)] public float pixemFallbackSeconds = 0.5f;
        }

        private enum Kind { Generic, Pixem, Spum }

        private const string PixemHit = "Hit";
        private const string PixemDeath = "Death";
        private const string PixemIdle = "Idle";
        private const string PixemRun = "Run";

        private Transform _body;
        private Settings _s;
        private string _attackTrigger;
        private Kind _kind;

        private Animator _anim;
        private SPUM_Prefabs _spum;
        private bool _spumReady;

        private SpriteRenderer[] _renderers;
        private Color[] _baseColors;
        private Tween _colorTween;
        private Sequence _moveSeq;
        private Tween _idleTween;     // 모션 없는 그림의 숨쉬기
        private Tween _returnTween;   // Pixem: 모션 끝나면 Idle로
        private SpriteMotionFrames _frames;   // 모션 없는 그림의 점프/낙하 그림 (없으면 null)
        private Dictionary<string, float> _clipSeconds;   // Pixem: 트리거 이름 → 클립 길이 (처음 찾을 때 저장)
        private static readonly int SpumIdleState = Animator.StringToHash("IDLE");   // SPUMController의 대기 상태 이름

        private float _centerY;   // 발밑(바깥 오브젝트)에서 그림 가운데까지의 높이, 크기 배율 적용 전

        public bool IsDead { get; private set; }

        /// <summary>캐릭터 가운데의 월드 좌표 (이펙트를 띄울 자리). 돌진·밀림에는 흔들리지 않는다.</summary>
        public Vector3 CenterWorld => transform.TransformPoint(0f, _centerY, 0f);

        /// <summary>공격을 시작해서 상대에게 닿기까지 걸리는 시간. 상대의 피격을 이 시간 뒤에 맞춘다.</summary>
        public float AttackImpactSeconds => HasJumpAttack ? _s.jumpSeconds : _s.lungeOutSeconds;

        private bool HasJumpAttack => _kind == Kind.Generic && _frames != null && _frames.Jump != null && _frames.Renderer != null;

        /// <summary>BattleStage가 캐릭터를 만든 직후 부른다. body = 프리팹 본체.</summary>
        public void Init(Transform body, Settings settings, string attackTrigger)
        {
            _body = body;
            _s = settings;
            _attackTrigger = attackTrigger;

            _spum = body.GetComponentInChildren<SPUM_Prefabs>(true);
            if (_spum != null) _kind = Kind.Spum;
            else
            {
                _anim = body.GetComponentInChildren<Animator>(true);
                _kind = _anim != null && HasParameter(_anim, PixemHit) ? Kind.Pixem : Kind.Generic;
                if (_kind == Kind.Generic) _frames = body.GetComponentInChildren<SpriteMotionFrames>(true);
            }

            enabled = _kind == Kind.Spum;   // Update(대기 속도 조절)는 SPUM만 필요
            _renderers = body.GetComponentsInChildren<SpriteRenderer>(true);
            _baseColors = new Color[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++) _baseColors[i] = _renderers[i].color;
            _centerY = MeasureCenterY();

            StartIdleLoop();
        }

        // 그림의 가운데 높이. 처음 세울 때 한 번만 잰다 (공격 모션 중에는 무기 때문에 달라져서).
        //  - Pixem: 그림 한 장이 64×64인데 캐릭터는 그 아래쪽 21픽셀 정도라, 투명 여백을 뺀 외곽선(메시)으로 잰다
        //  - 그 밖: 보이는 그림 전체를 감싸는 상자로 잰다
        private float MeasureCenterY()
        {
            if (_kind == Kind.Pixem) return MeasureOutlineCenterY();

            bool found = false;
            Bounds bounds = default;
            for (int i = 0; i < _renderers.Length; i++)
            {
                SpriteRenderer r = _renderers[i];
                if (r.sprite == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (!found) { bounds = r.bounds; found = true; }
                else bounds.Encapsulate(r.bounds);
            }
            return found ? transform.InverseTransformPoint(bounds.center).y : 0f;
        }

        private float MeasureOutlineCenterY()
        {
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < _renderers.Length; i++)
            {
                SpriteRenderer r = _renderers[i];
                if (r.sprite == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                Vector2[] outline = r.sprite.vertices;
                for (int k = 0; k < outline.Length; k++)
                {
                    float y = transform.InverseTransformPoint(r.transform.TransformPoint(outline[k].x, outline[k].y, 0f)).y;
                    if (y < min) min = y;
                    if (y > max) max = y;
                }
            }
            return max >= min ? (min + max) * 0.5f : 0f;
        }

        // ================= 동작 =================

        /// <summary>공격 (카운터 반사 포함). worldDir = 상대 쪽 방향.</summary>
        public void PlayAttack(Vector3 worldDir)
        {
            if (IsDead) return;
            if (HasJumpAttack) { JumpAttack(worldDir); return; }
            switch (_kind)
            {
                case Kind.Spum: PlaySpum(PlayerState.ATTACK); break;
                case Kind.Pixem: PlayPixem(_attackTrigger); break;
                case Kind.Generic: Squash(new Vector3(1.15f, 0.85f, 1f)); break;
            }
            Bump(worldDir, _s.lungeDistance, _s.lungeOutSeconds, _s.lungeBackSeconds);
        }

        /// <summary>피격. worldDir = 맞고 밀려날 방향 (때린 쪽 반대).</summary>
        public void PlayHit(Vector3 worldDir)
        {
            if (IsDead) return;
            switch (_kind)
            {
                case Kind.Spum: PlaySpum(PlayerState.DAMAGED); break;
                case Kind.Pixem: PlayPixem(PixemHit); break;
                case Kind.Generic: Squash(new Vector3(0.85f, 1.15f, 1f)); break;
            }
            Bump(worldDir, _s.knockbackDistance, _s.knockbackSeconds * 0.35f, _s.knockbackSeconds * 0.65f);
            Flash(_s.hitColor);
        }

        public void PlayHeal()
        {
            if (IsDead) return;
            if (_kind == Kind.Generic) Squash(new Vector3(0.9f, 1.12f, 1f));
            Flash(_s.healColor);
        }

        public void PlayDeath()
        {
            if (IsDead) return;
            IsDead = true;
            _returnTween?.Kill();
            _idleTween?.Kill();
            switch (_kind)
            {
                case Kind.Spum: PlaySpum(PlayerState.DEATH); break;
                case Kind.Pixem: _anim.SetTrigger(PixemDeath); break;
            }

            _colorTween?.Kill();
            _colorTween = DOVirtual.Float(1f, 0f, _s.deathFadeSeconds, SetAlpha)
                .SetDelay(_s.deathFadeDelay)
                .SetLink(gameObject);
        }

        /// <summary>등장: 제자리에서 worldOffset만큼 떨어진 곳에서 달려와 제자리에 선다.</summary>
        public void PlayEnter(Vector3 worldOffset, float seconds)
        {
            if (IsDead || _body == null) return;
            _moveSeq?.Kill();
            _body.localPosition = Vector3.zero;
            Vector3 home = _body.position;
            _body.position = home + worldOffset;
            MoveTo(home, seconds);
        }

        // 달리는 모션으로 target까지. 달리는 모션이 없는 그림(슬라임)은 통통 뛰어서 간다
        private void MoveTo(Vector3 target, float seconds)
        {
            if (HasJumpAttack) { HopTo(target, seconds); return; }

            SetRunning(true);
            _moveSeq = DOTween.Sequence()
                .Append(_body.DOMove(target, seconds).SetEase(Ease.Linear))
                .OnComplete(() => { if (!IsDead) SetRunning(false); })
                .SetLink(gameObject);
        }

        private void SetRunning(bool running)
        {
            switch (_kind)
            {
                case Kind.Spum: PlaySpum(running ? PlayerState.MOVE : PlayerState.IDLE); break;
                case Kind.Pixem:
                    if (!_anim.isActiveAndEnabled) break;
                    _returnTween?.Kill();
                    _anim.ResetTrigger(running ? PixemIdle : PixemRun);
                    _anim.SetTrigger(running ? PixemRun : PixemIdle);
                    break;
            }
        }

        private void HopTo(Vector3 target, float seconds)
        {
            _idleTween?.Kill();
            _body.localScale = Vector3.one;

            SpriteRenderer sr = _frames.Renderer;
            Sprite before = sr.sprite;
            if (_anim != null) _anim.enabled = false;   // Animator가 켜져 있으면 그림을 매 프레임 덮어쓴다

            int hops = Mathf.Max(1, _s.enterHops);
            float hopSeconds = seconds / hops;

            sr.sprite = _frames.Jump;
            _moveSeq = DOTween.Sequence().Append(_body.DOJump(target, _s.jumpPower, hops, seconds).SetEase(Ease.Linear));
            for (int i = 0; i < hops; i++)   // 뛸 때마다 올라가는 그림 → 내려가는 그림
            {
                if (i > 0) _moveSeq.InsertCallback(hopSeconds * i, () => sr.sprite = _frames.Jump);
                _moveSeq.InsertCallback(hopSeconds * (i + 0.5f), () => sr.sprite = _frames.Fall);
            }
            _moveSeq.OnComplete(() => { if (!IsDead) Squash(new Vector3(1.15f, 0.85f, 1f)); })   // 착지
                .OnKill(() =>
                {
                    if (_anim != null) _anim.enabled = true;
                    else if (sr != null) sr.sprite = before;
                })
                .SetLink(gameObject);
        }

        /// <summary>다시 쓸 때 (다음 전투에서 같은 몬스터가 나오는 경우 등) 원래 모습으로.</summary>
        public void ResetPose()
        {
            IsDead = false;
            _moveSeq?.Kill();
            _colorTween?.Kill();
            _returnTween?.Kill();
            _idleTween?.Kill();
            if (_body != null)
            {
                _body.localPosition = Vector3.zero;
                _body.localScale = Vector3.one;
            }
            ApplyColors(1f, Color.white, 0f);

            switch (_kind)
            {
                case Kind.Spum: if (_spumReady) PlaySpum(PlayerState.IDLE); break;
                case Kind.Pixem:
                    if (_anim.isActiveAndEnabled)
                    {
                        _anim.ResetTrigger(PixemDeath);
                        _anim.SetTrigger(PixemIdle);
                    }
                    break;
            }
            StartIdleLoop();
        }

        // ================= 트윈 =================

        // 본체를 worldDir 쪽으로 distance만큼 갔다가 제자리로 (공격 돌진, 피격 밀림 공통)
        private void Bump(Vector3 worldDir, float distance, float outSeconds, float backSeconds)
        {
            if (_body == null || distance <= 0f) return;
            _moveSeq?.Kill();
            _body.localPosition = Vector3.zero;

            Vector3 target = _body.position + worldDir.normalized * distance;
            _moveSeq = DOTween.Sequence()
                .Append(_body.DOMove(target, outSeconds).SetEase(Ease.OutQuad))
                .Append(_body.DOLocalMove(Vector3.zero, backSeconds).SetEase(Ease.InOutQuad))
                .SetLink(gameObject);
        }

        // 모션이 없는 그림 + 점프 그림: 상대에게 뛰어들었다가(Jump → Fall) 제자리로 다시 뛰어 돌아온다
        private void JumpAttack(Vector3 worldDir)
        {
            _idleTween?.Kill();
            _moveSeq?.Kill();
            _body.localPosition = Vector3.zero;
            _body.localScale = Vector3.one;

            SpriteRenderer sr = _frames.Renderer;
            Sprite before = sr.sprite;
            if (_anim != null) _anim.enabled = false;   // Animator가 켜져 있으면 그림을 매 프레임 덮어쓴다

            Vector3 home = _body.position;
            Vector3 target = home + worldDir.normalized * _s.jumpDistance;
            float t1 = _s.jumpSeconds, t2 = _s.jumpBackSeconds;

            sr.sprite = _frames.Jump;
            _moveSeq = DOTween.Sequence()
                .Append(_body.DOJump(target, _s.jumpPower, 1, t1).SetEase(Ease.Linear))
                .InsertCallback(t1 * 0.5f, () => sr.sprite = _frames.Fall)
                .AppendCallback(() => sr.sprite = _frames.Jump)
                .Append(_body.DOJump(home, _s.jumpPower * 0.6f, 1, t2).SetEase(Ease.Linear))
                .InsertCallback(t1 + t2 * 0.5f, () => sr.sprite = _frames.Fall)
                .OnComplete(() => { if (!IsDead) Squash(new Vector3(1.15f, 0.85f, 1f)); })   // 착지
                .OnKill(() =>
                {
                    // 끝났거나 도중에 끊겨도 원래 그림으로 (Animator가 있으면 Animator가 다시 그린다)
                    if (_body != null) _body.localPosition = Vector3.zero;
                    if (_anim != null) _anim.enabled = true;
                    else if (sr != null) sr.sprite = before;
                })
                .SetLink(gameObject);
        }

        // 모션이 없는 그림용: 순간 찌그러졌다가 튕기며 돌아온 뒤 다시 숨쉬기
        private void Squash(Vector3 squash)
        {
            if (_body == null) return;
            _idleTween?.Kill();
            _body.localScale = squash;
            _idleTween = _body.DOScale(Vector3.one, 0.3f).SetEase(Ease.OutElastic)
                .OnComplete(StartIdleLoop)
                .SetLink(gameObject);
        }

        // 모션이 없는 그림이 가만히 있을 때: 위아래로 살짝 늘었다 줄었다 (바닥 기준이 아니라 가운데 기준)
        private void StartIdleLoop()
        {
            if (_kind != Kind.Generic || _body == null || IsDead || _s.idleBreath <= 0f) return;
            _idleTween?.Kill();
            _body.localScale = Vector3.one;
            float b = _s.idleBreath;
            _idleTween = _body.DOScale(new Vector3(1f + b * 0.5f, 1f - b, 1f), _s.idleBreathSeconds)
                .SetEase(Ease.InOutSine)
                .SetLoops(-1, LoopType.Yoyo)
                .SetLink(gameObject);
        }

        // ================= Pixem =================

        // 트리거를 걸고, 그 모션 길이만큼 지나면 Idle로 돌려놓는다 (Pixem 애니메이터에는 돌아가는 연결이 없음)
        private void PlayPixem(string trigger)
        {
            if (string.IsNullOrEmpty(trigger) || !_anim.isActiveAndEnabled) return;
            _anim.ResetTrigger(PixemIdle);
            _anim.SetTrigger(trigger);

            _returnTween?.Kill();
            _returnTween = DOVirtual.DelayedCall(ClipSeconds(trigger), ReturnToIdle, false).SetLink(gameObject);
        }

        private void ReturnToIdle()
        {
            if (IsDead || _anim == null || !_anim.isActiveAndEnabled) return;
            _anim.SetTrigger(PixemIdle);
        }

        // 트리거 이름으로 시작하는 클립의 길이 (Pixem 클립 이름: AttackSlash_Modified 등).
        // animationClips는 부를 때마다 새 배열을 만들어서, 한 번 찾은 길이는 저장해 두고 쓴다.
        private float ClipSeconds(string trigger)
        {
            _clipSeconds ??= new Dictionary<string, float>();
            if (!_clipSeconds.TryGetValue(trigger, out float length))
            {
                length = _s.pixemFallbackSeconds;
                RuntimeAnimatorController rac = _anim.runtimeAnimatorController;
                if (rac != null)
                {
                    AnimationClip[] clips = rac.animationClips;
                    for (int i = 0; i < clips.Length; i++)
                        if (clips[i] != null && clips[i].name.StartsWith(trigger, StringComparison.Ordinal))
                        { length = clips[i].length; break; }
                }
                _clipSeconds[trigger] = length;
            }
            return length / Mathf.Max(0.01f, _anim.speed);
        }

        private void Flash(Color color)
        {
            _colorTween?.Kill();
            ApplyColors(1f, color, 1f);
            _colorTween = DOVirtual.Float(1f, 0f, _s.flashSeconds, t => ApplyColors(1f, color, t))
                .SetLink(gameObject);
        }

        private void SetAlpha(float alpha) => ApplyColors(alpha, Color.white, 0f);

        // 원래 색에 tint를 amount만큼 곱하고 알파를 곱한다
        private void ApplyColors(float alpha, Color tint, float amount)
        {
            if (_renderers == null) return;
            for (int i = 0; i < _renderers.Length; i++)
            {
                SpriteRenderer r = _renderers[i];
                if (r == null) continue;
                Color c = _baseColors[i];
                Color tinted = c * tint;
                c = Color.Lerp(c, new Color(tinted.r, tinted.g, tinted.b, c.a), amount);
                c.a *= alpha;
                r.color = c;
            }
        }

        // ================= SPUM =================

        private void PlaySpum(PlayerState state)
        {
            if (!EnsureSpum()) return;
            if (!_spum.StateAnimationPairs.TryGetValue(state.ToString(), out var clips) || clips == null || clips.Count == 0) return;
            _spum.PlayAnimation(state, 0);
        }

        // SPUM 샘플(PlayerObj)과 같은 준비: 모션 목록이 비어 있으면 채우고, 오버라이드 컨트롤러를 만든다 (처음 한 번)
        private bool EnsureSpum()
        {
            if (_spumReady) return true;
            if (_spum == null || _spum._anim == null || !_spum.isActiveAndEnabled) return false;
            if (!_spum.allListsHaveItemsExist()) _spum.PopulateAnimationLists();
            _spum.OverrideControllerInit();
            _spumReady = true;
            return true;
        }

        // SPUM: 대기 상태일 때만 느리게, 공격·피격·사망이나 상태가 바뀌는 중에는 원래 속도.
        // (SPUMController는 공격·피격이 끝나면 저절로 IDLE로 돌아가므로 매 프레임 지금 상태를 보고 맞춘다. SPUM 캐릭터만 켜짐)
        private void Update()
        {
            Animator a = _spum != null ? _spum._anim : null;
            if (a == null || !a.isActiveAndEnabled || a.runtimeAnimatorController == null) return;
            bool idle = !a.IsInTransition(0) && a.GetCurrentAnimatorStateInfo(0).shortNameHash == SpumIdleState;
            a.speed = idle ? _s.spumIdleSpeed : 1f;
        }

        private static bool HasParameter(Animator anim, string name)
        {
            if (anim.runtimeAnimatorController == null) return false;
            AnimatorControllerParameter[] ps = anim.parameters;
            for (int i = 0; i < ps.Length; i++) if (ps[i].name == name) return true;
            return false;
        }
    }
}
