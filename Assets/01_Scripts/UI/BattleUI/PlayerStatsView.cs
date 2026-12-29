using Cysharp.Text;
using Data;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using TMPro;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 플레이어 스탯 표시 (현재 체력/최대 체력, 공격력, 회복력, DP).
    /// 화면이 켜질 때 RunState에서 읽으므로, 켜고 끄는 팝업의 Root 안에 넣어 쓴다 (보상 화면, 상점).
    /// 켜져 있는 동안 값이 바뀌면(상점 구매, 다시 굴리기) 바로 고치고 바뀐 숫자만 톡 튄다.
    /// 작성자: RMS
    /// </summary>
    public sealed class PlayerStatsView : MonoBehaviour
    {
        [SerializeField] private TMP_Text _hpLabel;
        [Tooltip("{0} = 현재 체력, {1} = 최대 체력")]
        [SerializeField] private string _hpFormat = "{0}/{1}";
        [SerializeField] private TMP_Text _attackLabel;
        [Tooltip("회복력 (비워 두면 표시하지 않는다)")]
        [SerializeField] private TMP_Text _healPowerLabel;
        [SerializeField] private TMP_Text _goldLabel;

        private int _hp, _maxHp, _attack, _healPower, _gold;   // 지금 화면에 보이는 값

        private void OnEnable()
        {
            SystemEventBus.Subscribe<PlayerStatsChangedEvent>(OnStatsChanged);
            SystemEventBus.Subscribe<GoldChangedEvent>(OnGoldChanged);
            Refresh(punch: false);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<PlayerStatsChangedEvent>(OnStatsChanged);
            SystemEventBus.Unsubscribe<GoldChangedEvent>(OnGoldChanged);
        }

        // 이벤트에 회복력이 없어서 값은 모두 RunState에서 읽는다
        private void OnStatsChanged(in PlayerStatsChangedEvent e) => Refresh(punch: true);
        private void OnGoldChanged(in GoldChangedEvent e) => Refresh(punch: true);

        private void Refresh(bool punch)
        {
            if (!Data.Run.HasRun) return;
            RunState run = Data.Run.Current;

            bool hpChanged = run.Hp != _hp || run.MaxHp != _maxHp;
            _hp = run.Hp;
            _maxHp = run.MaxHp;
            _hpLabel.SetTextFormat(_hpFormat, _hp, _maxHp);
            if (punch && hpChanged) Punch(_hpLabel);

            Show(_attackLabel, ref _attack, run.Atk, punch);
            Show(_healPowerLabel, ref _healPower, run.HealPower, punch);
            Show(_goldLabel, ref _gold, run.Gold, punch);
        }

        private void Show(TMP_Text label, ref int shown, int value, bool punch)
        {
            if (label == null) return;
            bool changed = shown != value;
            shown = value;
            label.SetTextFormat("{0}", value);
            if (punch && changed) Punch(label);
        }

        // 긴 글자(체력)와 짧은 글자(공격력)가 비슷하게 튀도록, 비율이 아니라 커지는 폭(약 6px)에 맞춘다
        private void Punch(TMP_Text label)
        {
            float strength = Mathf.Clamp(6f / Mathf.Max(1f, label.preferredWidth), 0.12f, 0.35f);
            Transform t = label.transform;
            t.DOKill(true);
            t.DOPunchScale(Vector3.one * strength, 0.25f).SetUpdate(true).SetLink(gameObject);   // 배속과 상관없이
        }
    }
}
