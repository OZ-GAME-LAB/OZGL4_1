using Cysharp.Text;
using Data;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Run;
using DiceHero.UI.Common;
using TMPro;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 전투 화면의 회복력 표시. 플레이어(상단 스탯 바)와 몬스터(공격력 아래)가 같이 쓴다.
    ///  - 플레이어: RunState의 회복력. 보상·상점에서 늘어나면 숫자가 튄다
    ///  - 몬스터: 전투 설정과 같은 식 EnemyStats.HealPower(몬스터, 루프) → 루프 강화 포함. 상점 노드에서는 숨긴다
    /// 이 스크립트는 항상 켜져 있는 오브젝트에 붙이고, 숨길 부분은 _root에 연결한다.
    /// 작성자: RMS
    /// </summary>
    public sealed class HealPowerView : MonoBehaviour
    {
        [Tooltip("켜면 몬스터, 끄면 플레이어의 회복력을 보여 준다")]
        [SerializeField] private bool _isMonster;
        [SerializeField] private TMP_Text _label;
        [Tooltip("상점에서 숨길 부분 (몬스터만, 선택 사항). 이 스크립트가 붙은 오브젝트 자신은 넣지 않는다")]
        [SerializeField] private GameObject _root;
        [Tooltip("마우스를 올리면 설명 (선택 사항)")]
        [SerializeField] private TooltipTarget _tooltip;

        private int _value = -1;   // 아직 표시한 적 없음

        private void Awake()
        {
            if (_tooltip != null) _tooltip.TextProvider = BuildTooltip;
            if (_isMonster && _root != null) _root.SetActive(false);
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<PlayerStatsChangedEvent>(OnPlayerStatsChanged);
            if (!_isMonster) ShowPlayer();
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<PlayerStatsChangedEvent>(OnPlayerStatsChanged);
        }

        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            if (!_isMonster) { ShowPlayer(); return; }

            NodeEncounter enc = e.Encounter;
            MonsterData monster = enc.IsBattle ? enc.Monster : null;
            if (_root != null) _root.SetActive(monster != null);
            if (monster != null) Show(EnemyStats.HealPower(monster, enc.LoopIndex), punch: false);
        }

        // 보상·상점·런 시작 때 온다. 이벤트에 회복력이 없어서 RunState에서 읽는다
        private void OnPlayerStatsChanged(in PlayerStatsChangedEvent e)
        {
            if (!_isMonster) ShowPlayer();
        }

        private void ShowPlayer()
        {
            if (!Data.Run.HasRun) return;
            int value = Data.Run.Current.HealPower;
            Show(value, punch: _value >= 0 && value > _value);
        }

        private void Show(int value, bool punch)
        {
            if (value == _value) return;
            _value = value;
            _label.SetTextFormat("{0}", value);

            if (!punch) return;
            Transform t = _label.transform;
            t.DOKill(true);
            t.DOPunchScale(Vector3.one * 0.3f, 0.3f).SetUpdate(true).SetLink(gameObject);
        }

        private string BuildTooltip() => ZString.Format("회복력 {0}", Mathf.Max(0, _value));
    }
}
