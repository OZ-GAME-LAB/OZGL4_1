using Cysharp.Text;
using DG.Tweening;
using TMPro;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 캐릭터 옆 총합 표시 하나 (플레이어용 / 몬스터용 각각 1개).
    /// 색: 목표 숫자에 가까워질수록 흰색 → 노란색 → 주황색(깜빡임), 목표를 넘으면 회색(버스트).
    /// 몬스터 총합은 공개 전까지 "?"로 숨긴다. 데미지 계산 과정(6 → 8 → 16)을 단계별로 보여 주는 연출도 맡는다 (단계 순서는 Director가 정한다).
    /// 보조 문구 (RMS): "+28 ATK!"와 "+2 HEAL!"은 _calcLabel, "x2.25 COMBO!"는 _comboLabel에 따로 띄운다.
    ///   두 문구 모두 나타나면서 서서히 위로 떠오르다 사라진다 (배속과 상관없이).
    /// 블랙잭이면 번쩍이며 커지고, 버스트면 떨다가 기울어져 떨어진다. 기울어진 숫자는 다음에 값을 바꿀 때 제자리로 돌아온다 (RMS).
    ///   떠오르는 시작 위치는 프리팹에 놓인 자리라, 문구 위치는 프리팹에서 옮기면 된다.
    /// </summary>
    public sealed class TotalView : MonoBehaviour
    {
        [SerializeField] private TMP_Text _label;

        [Header("보조 문구 (없어도 됨)")]
        [Tooltip("공격력 / 회복력 문구: \"+28 ATK!\", \"+2 HEAL!\"")]
        [SerializeField] private TMP_Text _calcLabel;
        [Tooltip("콤보 배율 문구: \"x2.25\". 비워 두면 공격력 문구 칸을 같이 쓴다")]
        [SerializeField] private TMP_Text _comboLabel;
        [Tooltip("배율 뒤에 붙는 단어: \"x2.25 COMBO!\". 비우면 배율만 나온다 (몬스터는 콤보가 없어 비워 둔다)")]
        [SerializeField] private string _comboWord = "COMBO!";
        [Tooltip("떠오르는 높이 (640×360 기준 px)")]
        [SerializeField] private float _popupRise = 14f;
        [Tooltip("나타나서 사라질 때까지 걸리는 시간 (초)")]
        [SerializeField, Min(0.1f)] private float _popupSeconds = 1.0f;
        [Tooltip("처음에 서서히 나타나는 시간 (초)")]
        [SerializeField, Min(0f)] private float _popupFadeInSeconds = 0.1f;
        [Tooltip("전체 시간 중 이 비율이 지나면 사라지기 시작한다")]
        [SerializeField, Range(0f, 1f)] private float _popupFadeOutStart = 0.55f;

        [Header("숫자 튕김 (또잉)")]
        [SerializeField] private float _punchScale = 0.3f;
        [SerializeField, Min(0.05f)] private float _punchSeconds = 0.35f;
        [Tooltip("튕기는 횟수. 클수록 떨림이 많아진다")]
        [SerializeField, Min(1)] private int _punchVibrato = 6;
        [Tooltip("0~1. 클수록 원래 크기보다 작아지는 반동이 커진다")]
        [SerializeField, Range(0f, 1f)] private float _punchElasticity = 0.6f;

        [Header("색")]
        [SerializeField] private Color _normal = Color.white;
        [SerializeField] private Color _near = new Color(1f, 0.92f, 0.2f);
        [SerializeField] private Color _close = new Color(1f, 0.55f, 0.1f);
        [SerializeField] private Color _bust = new Color(0.55f, 0.55f, 0.55f);
        [Tooltip("버스트로 떨리는 동안의 색. 떨어진 뒤에는 위의 Bust 색이 된다")]
        [SerializeField] private Color _bustShake = new Color(1f, 0.3f, 0.3f);
        [Tooltip("공격력 감소 디버프(마몬)로 깎인 양: \"+5 ATK! -3\"의 -3")]
        [SerializeField] private Color _attackDown = new Color(1f, 0.3f, 0.3f);
        [SerializeField, Min(0)] private int _nearDistance = 5;    // 목표까지 이 이하면 노란색
        [SerializeField, Min(0)] private int _closeDistance = 2;   // 목표까지 이 이하면 주황색 + 깜빡임
        [SerializeField] private float _blinkSeconds = 0.25f;

        [Header("블랙잭 / 버스트 (공개 순간)")]
        [Tooltip("블랙잭 때 번쩍이며 커지는 크기")]
        [SerializeField, Min(1f)] private float _blackjackScale = 1.9f;
        [SerializeField, Min(0.05f)] private float _blackjackSeconds = 0.35f;
        [Tooltip("버스트 때 좌우로 떠는 세기 (px)")]
        [SerializeField, Min(0f)] private float _bustShakePixels = 3f;
        [SerializeField, Min(0.05f)] private float _bustShakeSeconds = 0.3f;
        [Tooltip("버스트로 떨어지는 거리 (px)")]
        [SerializeField, Min(0f)] private float _bustDrop = 9f;
        [Tooltip("떨어진 뒤 기울어진 각도")]
        [SerializeField] private float _bustTilt = -14f;

        private int _target;
        private int _shown;      // 지금 화면에 보이는 숫자 (음수 → 0 보정 순간을 알기 위해)
        private Tween _blink;

        private Vector2 _home;          // 숫자의 원래 자리
        private Sequence _outcomeSeq;   // 블랙잭 / 버스트 연출

        private Popup _atkPopup;
        private Popup _comboPopup;

        private void Awake()
        {
            _home = _label.rectTransform.anchoredPosition;
            _atkPopup = new Popup(_calcLabel);
            _comboPopup = _comboLabel != null ? new Popup(_comboLabel) : _atkPopup;
            HideCalc();
        }

        public void SetTarget(int target) => _target = target;

        /// <summary>공개 전 상태.</summary>
        public void ShowHidden()
        {
            ResetOutcome();
            StopBlink();
            _label.text = "?";
            _label.color = _normal;
            HideCalc();
        }

        /// <summary>총합 표시. 음수도 그대로 보여 준다 (마이너스 주사위).</summary>
        public void ShowValue(int total)
        {
            ResetOutcome();
            _shown = total;
            _label.SetTextFormat("{0}", total);
            HideCalc();

            if (total > _target) { StopBlink(); _label.color = _bust; return; }

            int distance = _target - total;
            if (distance <= _closeDistance) { _label.color = _close; StartBlink(); }
            else { StopBlink(); _label.color = distance <= _nearDistance ? _near : _normal; }
        }

        /// <summary>숫자를 "또잉" 하고 튕긴다 (공개 순간, 계산 단계마다). 배속과 상관없이.</summary>
        public void Punch()
        {
            Transform t = _label.transform;
            t.DOKill(true);
            t.DOPunchScale(Vector3.one * _punchScale, _punchSeconds, _punchVibrato, _punchElasticity)
                .SetUpdate(true).SetLink(gameObject);
        }

        // ================= 블랙잭 / 버스트 (공개 순간, RMS) =================

        /// <summary>블랙잭: 하얗게 번쩍이며 커졌다가 color로 물든다. 배속과 상관없이.</summary>
        public void PlayBlackjack(Color color)
        {
            ResetOutcome();
            StopBlink();
            Transform t = _label.transform;
            t.DOKill(true);

            _label.color = Color.white;
            t.localScale = Vector3.one * _blackjackScale;
            _outcomeSeq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .Insert(0f, t.DOScale(1f, _blackjackSeconds).SetEase(Ease.OutBack))
                .Insert(0f, _label.DOColor(color, _blackjackSeconds));
        }

        /// <summary>버스트: 빨갛게 떨다가 기울어지며 툭 떨어지고 회색이 된다. 다음에 값을 바꿀 때까지 그대로 있다.</summary>
        public void PlayBust()
        {
            ResetOutcome();
            StopBlink();
            RectTransform rect = _label.rectTransform;
            rect.DOKill(true);

            _label.color = _bustShake;
            float dropSeconds = 0.3f;
            _outcomeSeq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .Append(DOTween.To(() => 0f, x =>
                {
                    float offset = Mathf.Sin(x * Mathf.PI * 10f) * _bustShakePixels;
                    rect.anchoredPosition = _home + new Vector2(Mathf.Round(offset), 0f);
                }, 1f, _bustShakeSeconds).SetEase(Ease.Linear))
                .Append(rect.DOAnchorPosY(_home.y - _bustDrop, dropSeconds).SetEase(Ease.OutBounce))
                .Join(rect.DOLocalRotate(new Vector3(0f, 0f, _bustTilt), dropSeconds).SetEase(Ease.OutBack))
                .Join(_label.DOColor(_bust, dropSeconds));
        }

        // 연출을 멈추고 숫자를 원래 자리·크기·각도로
        private void ResetOutcome()
        {
            if (_outcomeSeq == null) return;
            _outcomeSeq.Kill();
            _outcomeSeq = null;
            RectTransform rect = _label.rectTransform;
            rect.anchoredPosition = _home;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
        }

        // ================= 데미지 계산 (단계별) =================
        // BattlePresentationDirector가 양쪽을 같은 박자로 맞추려고 단계마다 따로 부른다.
        // 예: 6 → "+2 ATK!" → 8 → "x2" → 16

        /// <summary>
        /// 계산 시작: 깜빡임을 끄고 총합을 흰색으로 보여 준다. total은 판정용(0 보정) 값.
        /// 화면에 음수가 떠 있었다면 여기서 0으로 바뀌며 튕기고 true를 돌려준다 (행동할 때만 0 보정).
        /// </summary>
        public bool BeginCalculation(int total)
        {
            ResetOutcome();
            StopBlink();
            HideCalc();
            _label.color = _normal;
            _label.SetTextFormat("{0}", total);
            bool clamped = _shown < 0 && total != _shown;
            if (clamped) Punch();
            _shown = total;
            return clamped;
        }

        // 문구를 먼저 띄우고(Play~Step), 잠시 뒤 Director가 ApplyNumber를 불러 숫자를 바꾼다.
        // "+13 ATK!" → 총합 변화 → "x2.25" → 총합 변화 (RMS)

        /// <summary>
        /// 1단계 문구: "+공격력 ATK!". 숫자에 더할 값이 있으면 true (없으면 숫자를 바꾸지 않아도 된다).
        /// reduced = 디버프로 깎인 양. 있으면 원래 공격력 옆에 빨간색으로 보여 준다: 공격력 5, 감소 3 → "+5 ATK! -3" (총합은 +2) (RMS)
        /// </summary>
        public bool PlayAttackStep(int attack, int reduced = 0)
        {
            if (attack <= 0 && reduced <= 0) return false;
            if (reduced > 0)
                PlayPopup(_atkPopup, ZString.Format("+{0} ATK! <color=#{1}>-{2}</color>",
                    attack + reduced, ColorUtility.ToHtmlStringRGB(_attackDown), reduced));
            else
                PlayPopup(_atkPopup, ZString.Format("+{0} ATK!", attack));
            return attack > 0;   // 전부 깎였으면 더할 값이 없다
        }

        /// <summary>
        /// 1단계 문구 (회복할 때): "+회복력 HEAL!". 회복력이 0이면 아무것도 안 하고 false. (RMS)
        /// 회복에는 공격력이 더해지지 않으므로 공격력 감소(마몬)도 표시하지 않는다.
        /// </summary>
        public bool PlayHealStep(int healPower)
        {
            if (healPower <= 0) return false;
            PlayPopup(_atkPopup, ZString.Format("+{0} HEAL!", healPower));
            return true;
        }

        /// <summary>2단계 문구: "x배율 COMBO!". 배율이 1배면 아무것도 안 하고 false.</summary>
        public bool PlayComboStep(int multiplierPercent)
        {
            if (multiplierPercent == 100 || multiplierPercent <= 0) return false;
            float multiplier = multiplierPercent / 100f;
            PlayPopup(_comboPopup, string.IsNullOrEmpty(_comboWord)
                ? ZString.Format("x{0:0.##}", multiplier)
                : ZString.Format("x{0:0.##} {1}", multiplier, _comboWord));
            return true;
        }

        /// <summary>문구가 나온 뒤 총합 숫자를 바꾼다. punch = 바뀌면서 튕길지. (RMS)</summary>
        public void ApplyNumber(int value, bool punch = true)
        {
            _shown = value;
            _label.SetTextFormat("{0}", value);
            if (punch) Punch();
        }

        // ================= 보조 문구 =================

        /// <summary>문구 하나와 그 원래 자리, 재생 중인 연출.</summary>
        private sealed class Popup
        {
            public readonly TMP_Text Label;
            public readonly RectTransform Rect;
            public readonly Vector2 BasePos;
            public Sequence Seq;

            public Popup(TMP_Text label)
            {
                Label = label;
                if (label == null) return;
                Rect = label.rectTransform;
                BasePos = Rect.anchoredPosition;   // 프리팹에 놓인 자리 = 떠오르기 시작하는 자리
            }

            public void Stop()
            {
                if (Label == null) return;
                if (Seq != null && Seq.IsActive()) Seq.Kill();
                Seq = null;
                Rect.anchoredPosition = BasePos;
                Label.alpha = 1f;
                Label.gameObject.SetActive(false);
            }
        }

        private void PlayPopup(Popup p, string text)
        {
            if (p == null || p.Label == null) return;
            p.Stop();

            p.Label.text = text;
            p.Label.alpha = _popupFadeInSeconds > 0f ? 0f : 1f;
            p.Label.gameObject.SetActive(true);

            float fadeOutAt = _popupSeconds * _popupFadeOutStart;
            Popup captured = p;
            p.Seq = DOTween.Sequence().SetUpdate(true).SetLink(gameObject)
                .Insert(0f, p.Rect.DOAnchorPosY(p.BasePos.y + _popupRise, _popupSeconds).SetEase(Ease.OutQuad))
                .Insert(0f, p.Label.DOFade(1f, _popupFadeInSeconds))
                .Insert(fadeOutAt, p.Label.DOFade(0f, _popupSeconds - fadeOutAt).SetEase(Ease.InQuad))
                .OnComplete(captured.Stop);
        }

        private void HideCalc()
        {
            _atkPopup?.Stop();
            if (_comboPopup != _atkPopup) _comboPopup?.Stop();
        }

        // ================= 깜빡임 =================

        private void StartBlink()
        {
            if (_blink != null && _blink.IsActive()) return;
            _blink = _label.DOFade(0.3f, _blinkSeconds).SetLoops(-1, LoopType.Yoyo).SetLink(gameObject);
        }

        private void StopBlink()
        {
            if (_blink != null) { _blink.Kill(); _blink = null; }
            Color c = _label.color;
            c.a = 1f;
            _label.color = c;
        }
    }
}
