using Cysharp.Text;
using Data;
using TMPro;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 플레이어 스탯 표시 (현재 체력/최대 체력, 공격력, 회복력, DP).
    /// 화면이 켜질 때마다 RunState에서 읽으므로, 켜고 끄는 팝업의 Root 안에 넣어 쓴다 (보상 화면).
    /// 보상을 받으면 화면이 닫히기 때문에 켜져 있는 동안에는 값이 바뀌지 않는다.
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

        private void OnEnable()
        {
            if (!Data.Run.HasRun) return;
            RunState run = Data.Run.Current;
            _hpLabel.SetTextFormat(_hpFormat, run.Hp, run.MaxHp);
            _attackLabel.SetTextFormat("{0}", run.Atk);
            if (_healPowerLabel != null) _healPowerLabel.SetTextFormat("{0}", run.HealPower);
            _goldLabel.SetTextFormat("{0}", run.Gold);
        }
    }
}
