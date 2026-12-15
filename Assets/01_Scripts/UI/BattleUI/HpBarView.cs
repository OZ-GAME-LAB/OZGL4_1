using Cysharp.Text;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>HP 바 하나. 바 이미지는 Image Type = Filled로 설정한다. 숫자는 바 아래에 "현재/최대"로 표시.</summary>
    public sealed class HpBarView : MonoBehaviour
    {
        [SerializeField] private Image _fill;
        [SerializeField] private TMP_Text _label;
        [SerializeField] private float _tweenSeconds = 0.35f;

        public void Set(int current, int max, bool instant)
        {
            float ratio = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;
            _label.SetTextFormat("{0}/{1}", current, max);

            _fill.DOKill();
            if (instant) _fill.fillAmount = ratio;
            else _fill.DOFillAmount(ratio, _tweenSeconds).SetEase(Ease.OutQuad).SetLink(gameObject);
        }
    }
}
