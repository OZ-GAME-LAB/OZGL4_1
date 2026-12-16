using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.UI.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 몬스터 옆 정보: 가진 주사위의 개수와 종류(마우스를 올리면 설명), 보스 디버프 아이콘, 보스 이름(보스 아래).
    /// 주사위 목록은 EnemyDiceInfoEvent, 이름과 디버프는 NodeEnteredEvent의 몬스터 정보에서 받는다.
    /// </summary>
    public sealed class EnemyInfoView : MonoBehaviour
    {
        [SerializeField] private Image[] _diceIcons;          // 최대 5개 (몬스터 주사위 수 상한)
        [SerializeField] private DiceIconLibrary _icons;
        [SerializeField] private TMP_Text _bossNameLabel;
        [SerializeField] private GameObject _debuffIcon;

        private string[] _ids = System.Array.Empty<string>();
        private string _debuffDesc = "";   // 보스 디버프 설명 (마우스를 올리면 말풍선)

        private void Awake()
        {
            for (int i = 0; i < _diceIcons.Length; i++)
            {
                int index = i;   // 칸마다 설명 문구를 올려 둘 때 만든다
                TooltipTarget tip = _diceIcons[i].GetComponent<TooltipTarget>();
                if (tip != null) tip.TextProvider = () => index < _ids.Length ? DiceInfoText.Build(_ids[index]) : "";
                _diceIcons[i].gameObject.SetActive(false);
            }
            TooltipTarget debuffTip = _debuffIcon.GetComponent<TooltipTarget>();
            if (debuffTip != null) debuffTip.TextProvider = () => _debuffDesc;

            _bossNameLabel.gameObject.SetActive(false);
            _debuffIcon.SetActive(false);
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<EnemyDiceInfoEvent>(OnEnemyDice);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<EnemyDiceInfoEvent>(OnEnemyDice);
        }

        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            bool boss = e.Encounter.Type == NodeType.Boss || e.Encounter.Type == NodeType.MidBoss;
            MonsterData monster = e.Encounter.Monster;

            _bossNameLabel.gameObject.SetActive(boss && monster != null);
            if (boss && monster != null) _bossNameLabel.text = monster.name;

            BossDebuffData debuff = e.Encounter.Type == NodeType.Boss ? e.Encounter.BossDebuff : null;
            _debuffDesc = debuff != null ? debuff.desc : "";
            _debuffIcon.SetActive(debuff != null);
        }

        private void OnEnemyDice(in EnemyDiceInfoEvent e)
        {
            _ids = e.DiceIds;   // 읽기 전용 공유 배열 (전투 동안 유지)
            for (int i = 0; i < _diceIcons.Length; i++)
            {
                bool on = i < e.Count;
                _diceIcons[i].gameObject.SetActive(on);
                if (on) _diceIcons[i].sprite = _icons != null ? _icons.Get(e.DiceIds[i]) : null;
            }
        }
    }
}