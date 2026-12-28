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
    /// 보조 문구 (RMS): "+28 ATK!"와 "+2 HEAL!"은 _calcLabel, "x2.25"는 _comboLabel에 따로 띄운다.
    ///   두 문구 모두 나타나면서 서서히 위로 떠오르다 사라진다 (배속과 상관없이).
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
        [Tooltip("공격력 감소 디버프(마몬)로 깎인 양: \"+5 ATK! -3\"의 -3")]
        [SerializeField] private Color _attackDown = new Color(1f, 0.3f, 0.3f);
        [SerializeField, Min(0)] private int _nearDistance = 5;    // 목표까지 이 이하면 노란색
        [SerializeField, Min(0)] private int _closeDistance = 2;   // 목표까지 이 이하면 주황색 + 깜빡임
        [SerializeField] private float _blinkSeconds = 0.25f;

        private int _target;
        private int _shown;      // 지금 화면에 보이는 숫자 (음수 → 0 보정 순간을 알기 위해)
        private Tween _blink;

        private Popup _atkPopup;
        private Popup _comboPopup;

        private void Awake()
        {
            _atkPopup = new Popup(_calcLabel);
            _comboPopup = _comboLabel != null ? new Popup(_comboLabel) : _atkPopup;
            HideCalc();
        }

        public void SetTarget(int target) => _target = target;

        /// <summary>공개 전 상태.</summary>
        public void ShowHidden()
        {
            StopBlink();
            _label.text = "?";
            _label.color = _normal;
            HideCalc();
        }

        /// <summary>총합 표시. 음수도 그대로 보여 준다 (마이너스 주사위).</summary>
        public void ShowValue(int total)
        {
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

        // ================= 데미지 계산 (단계별) =================
        // BattlePresentationDirector가 양쪽을 같은 박자로 맞추려고 단계마다 따로 부른다.
        // 예: 6 → (+2 ATK!) 8 → (x2) 16

        /// <summary>
        /// 계산 시작: 깜빡임을 끄고 총합을 흰색으로 보여 준다. total은 판정용(0 보정) 값.
        /// 화면에 음수가 떠 있었다면 여기서 0으로 바뀌며 튕기고 true를 돌려준다 (행동할 때만 0 보정).
        /// </summary>
        public bool BeginCalculation(int total)
        {
            StopBlink();
            HideCalc();
            _label.color = _normal;
            _label.SetTextFormat("{0}", total);
            bool clamped = _shown < 0 && total != _shown;
            if (clamped) Punch();
            _shown = total;
            return clamped;
        }

        /// <summary>
        /// 1단계: "+공격력 ATK!"를 띄우고 총합에 더한다. 공격력이 0이면 아무것도 안 하고 false.
        /// reduced = 디버프로 깎인 양. 있으면 원래 공격력 옆에 빨간색으로 보여 준다: 공격력 5, 감소 3 → "+5 ATK! -3" (총합은 +2) (RMS)
        /// </summary>
        public bool PlayAttackStep(int total, int attack, int reduced = 0)
        {
            if (attack <= 0 && reduced <= 0) return false;
            if (reduced > 0)
                PlayPopup(_atkPopup, ZString.Format("+{0} ATK! <color=#{1}>-{2}</color>",
                    attack + reduced, ColorUtility.ToHtmlStringRGB(_attackDown), reduced));
            else
                PlayPopup(_atkPopup, ZString.Format("+{0} ATK!", attack));
            if (attack <= 0) return true;   // 전부 깎여서 더할 값이 없다
            _label.SetTextFormat("{0}", total + attack);
            Punch();
            return true;
        }

        /// <summary>
        /// 1단계 (회복할 때): "+회복력 HEAL!"을 띄우고 총합에 더한다. 회복력이 0이면 아무것도 안 하고 false. (RMS)
        /// 회복에는 공격력이 더해지지 않으므로 공격력 감소(마몬)도 표시하지 않는다.
        /// </summary>
        public bool PlayHealStep(int total, int healPower)
        {
            if (healPower <= 0) return false;
            PlayPopup(_atkPopup, ZString.Format("+{0} HEAL!", healPower));
            _label.SetTextFormat("{0}", total + healPower);
            Punch();
            return true;
        }

        /// <summary>2단계: "x배율"을 띄우고 최종 수치로 바꾼다. 배율이 1배면 숫자만 맞추고 false.</summary>
        public bool PlayComboStep(int multiplierPercent, int finalPower)
        {
            _label.SetTextFormat("{0}", finalPower);
            if (multiplierPercent == 100 || multiplierPercent <= 0) return false;
            PlayPopup(_comboPopup, ZString.Format("x{0:0.##}", multiplierPercent / 100f));
            Punch();
            return true;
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
