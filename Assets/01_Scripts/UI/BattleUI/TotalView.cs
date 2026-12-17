using System;
using System.Threading;
using Cysharp.Text;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using TMPro;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 캐릭터 옆 총합 표시 하나 (플레이어용 / 몬스터용 각각 1개).
    /// 색: 목표 숫자에 가까워질수록 흰색 → 노란색 → 주황색(깜빡임), 목표를 넘으면 회색(버스트).
    /// 몬스터 총합은 공개 전까지 "?"로 숨긴다. 데미지 계산 과정(21 → 49 → 110)을 단계별로 보여 주는 연출도 맡는다.
    /// </summary>
    public sealed class TotalView : MonoBehaviour
    {
        [SerializeField] private TMP_Text _label;
        [SerializeField] private TMP_Text _calcLabel;   // "+28 ATK!" / "×2.25" 보조 문구 (없어도 됨)

        [Header("색")]
        [SerializeField] private Color _normal = Color.white;
        [SerializeField] private Color _near = new Color(1f, 0.92f, 0.2f);
        [SerializeField] private Color _close = new Color(1f, 0.55f, 0.1f);
        [SerializeField] private Color _bust = new Color(0.55f, 0.55f, 0.55f);
        [SerializeField, Min(0)] private int _nearDistance = 5;    // 목표까지 이 이하면 노란색
        [SerializeField, Min(0)] private int _closeDistance = 2;   // 목표까지 이 이하면 주황색 + 깜빡임
        [SerializeField] private float _blinkSeconds = 0.25f;

        private int _target;
        private Tween _blink;

        private void Awake()
        {
            if (_calcLabel != null) _calcLabel.gameObject.SetActive(false);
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

        public void ShowValue(int total)
        {
            _label.SetTextFormat("{0}", total);
            HideCalc();

            if (total > _target) { StopBlink(); _label.color = _bust; return; }

            int distance = _target - total;
            if (distance <= _closeDistance) { _label.color = _close; StartBlink(); }
            else { StopBlink(); _label.color = distance <= _nearDistance ? _near : _normal; }
        }

        /// <summary>숫자를 눈에 띄게 튕긴다 (공개 순간 등).</summary>
        public void Punch()
        {
            _label.transform.DOKill(true);
            _label.transform.DOPunchScale(Vector3.one * 0.25f, 0.25f).SetLink(gameObject);
        }

        /// <summary>
        /// 총합 → (+공격력) → (×콤보 배율) 순으로 숫자를 바꿔 보여 준다. 예: 21 → 49(+28 ATK!) → 110(×2.25).
        /// 끝나면 최종 수치(finalPower)가 남는다.
        /// </summary>
        public async UniTask PlayCalculationAsync(int total, int attack, int multiplierPercent, int finalPower,
                                                  float stepSeconds, CancellationToken ct)
        {
            StopBlink();
            _label.color = _normal;
            _label.SetTextFormat("{0}", total);

            if (attack > 0)
            {
                ShowCalc("+{0} ATK!", attack);
                _label.SetTextFormat("{0}", total + attack);
                Punch();
                await UniTask.Delay(TimeSpan.FromSeconds(stepSeconds), DelayType.UnscaledDeltaTime, cancellationToken: ct);
            }

            if (multiplierPercent != 100 && multiplierPercent > 0)
            {
                if (_calcLabel != null)
                {
                    _calcLabel.gameObject.SetActive(true);
                    _calcLabel.SetTextFormat("x{0:0.##}", multiplierPercent / 100f);
                }
                _label.SetTextFormat("{0}", finalPower);
                Punch();
                await UniTask.Delay(TimeSpan.FromSeconds(stepSeconds), DelayType.UnscaledDeltaTime, cancellationToken: ct);
            }
            else
            {
                _label.SetTextFormat("{0}", finalPower);
            }
        }

        private void ShowCalc(string format, int value)
        {
            if (_calcLabel == null) return;
            _calcLabel.gameObject.SetActive(true);
            _calcLabel.SetTextFormat(format, value);
        }

        private void HideCalc()
        {
            if (_calcLabel != null) _calcLabel.gameObject.SetActive(false);
        }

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
