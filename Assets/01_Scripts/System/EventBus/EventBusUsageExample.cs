using Cysharp.Text;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.UI.Events;
using TMPro;
using UnityEngine;

namespace DiceHero.Examples
{
    /// <summary>[구독자] UI는 System을 직접 참조하지 않고 이벤트만 듣는다.</summary>
    public sealed class HpBarView : MonoBehaviour
    {
        [SerializeField] private TMP_Text _hpText;
        [SerializeField] private bool _isPlayer;

        private void OnEnable()  => SystemEventBus.Subscribe<HpChangedEvent>(OnHpChanged);
        private void OnDisable() => SystemEventBus.Unsubscribe<HpChangedEvent>(OnHpChanged);

        private void OnHpChanged(in HpChangedEvent e)
        {
            if (e.IsPlayer != _isPlayer) return;
            _hpText.SetTextFormat("{0} / {1}", e.Current, e.Max); // ZString: 문자열 할당 없이 TMP에 반영
        }
    }

    /// <summary>[발행자] 전투 시스템이 결과를 알리면, UI 쪽 연출 요청은 UIEventBus로 따로 보낸다.</summary>
    public sealed class BattleSystemSample : MonoBehaviour
    {
        private int _playerHp = 100;
        private const int PlayerMaxHp = 100;

        public void ApplyDamageToPlayer(int amount)
        {
            _playerHp = Mathf.Max(0, _playerHp - amount);

            SystemEventBus.Publish(new HpChangedEvent(true, _playerHp, PlayerMaxHp));
            UIEventBus.Publish(new DamageTextRequestedEvent(true, amount, false));

            if (_playerHp == 0)
                SystemEventBus.Publish(new BattleEndedEvent(false));
        }

        public void OnBlackjack(int comboCount, float multiplier)
        {
            SystemEventBus.Publish(new ComboChangedEvent(comboCount, multiplier));
            UIEventBus.Publish(new BlackjackEffectRequestedEvent(multiplier));
        }
    }
}
