using Cysharp.Text;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Battle;
using DiceHero.GameSystem.Events;
using TMPro;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 전투의 현재 턴 수 ("TURN 2"). 새 턴의 굴림이 시작될 때 바뀌며 살짝 튄다.
    /// "2번째 턴에 공격 위력 증가" 같은 몬스터 특성을 플레이어가 셀 수 있게 하려는 것.
    /// 전투가 아닐 때(상점, 보상 화면)는 숨긴다. 글자 오브젝트(Turn_Text)에 바로 붙인다.
    /// 작성자: RMS
    /// </summary>
    [RequireComponent(typeof(TMP_Text))]
    public sealed class TurnCountView : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float _punchScale = 0.25f;
        [SerializeField, Min(0.01f)] private float _punchSeconds = 0.25f;

        private TMP_Text _label;

        private void Awake()
        {
            _label = GetComponent<TMP_Text>();
            _label.enabled = false;   // 오브젝트를 끄면 이벤트를 못 받으므로 글자만 숨긴다
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<BattlePhaseChangedEvent>(OnPhaseChanged);
        }

        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            if (!e.Encounter.IsBattle) _label.enabled = false;
        }

        private void OnPhaseChanged(in BattlePhaseChangedEvent e)
        {
            if (e.Phase == BattlePhase.Ended) { _label.enabled = false; return; }
            if (e.Phase != BattlePhase.Rolling) return;

            _label.SetTextFormat("TURN {0}", e.TurnIndex);
            _label.enabled = true;

            transform.DOKill(true);
            if (_punchScale > 0f)
                transform.DOPunchScale(Vector3.one * _punchScale, _punchSeconds, 1, 0f).SetUpdate(true).SetLink(gameObject);
        }
    }
}
