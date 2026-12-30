using AI.MonsterEffect;
using Data;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Items;
using DiceHero.GameSystem.Run;
using DiceHero.UI.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 몬스터 옆 정보: 가진 주사위의 개수와 종류(마우스를 올리면 설명), 보스 디버프 아이콘, 몬스터 이름(몬스터 아래).
    /// 주사위 목록은 EnemyDiceInfoEvent, 이름과 디버프는 NodeEnteredEvent의 몬스터 정보에서 받는다.
    /// 디버프 아이콘 칸은 일반 몬스터와 중간 보스의 특성에도 쓴다 (RMS):
    ///   최종 보스 = BossDebuff 탭 Desc / 일반 몬스터·중간 보스 = "효과 이름(점액막)" + Monster 탭 Desc.
    /// '특성 제거' 유물이 발동하면 특성 아이콘을 어둡게 하고 설명을 "특성 제거됨"으로 바꾼다 (RMS).
    /// </summary>
    public sealed class EnemyInfoView : MonoBehaviour
    {
        [SerializeField] private Image[] _diceIcons;          // 최대 5개 (몬스터 주사위 수 상한)
        [SerializeField] private DiceIconLibrary _icons;
        [SerializeField] private TMP_Text _bossNameLabel;
        [SerializeField] private GameObject _debuffIcon;

        [Header("몬스터 특성 (디버프 아이콘 칸을 같이 씀)")]
        [Tooltip("일반 몬스터일 때 아이콘 그림. 비우면 중간 보스 그림을 같이 쓴다")]
        [SerializeField] private Sprite _normalTraitSprite;
        [Tooltip("중간 보스일 때 아이콘 그림. 비우면 보스 디버프 아이콘 그림 그대로")]
        [SerializeField] private Sprite _midBossTraitSprite;

        [Tooltip("'특성 제거' 유물로 특성이 사라졌을 때 아이콘 색")]
        [SerializeField] private Color _purgedColor = new Color(0.35f, 0.35f, 0.4f, 1f);

        private NodeEncounter _encounter;
        private bool _traitPurged;         // 이번 전투에서 특성이 제거됐다
        private string[] _ids = System.Array.Empty<string>();
        private string _debuffDesc = "";   // 보스 디버프 / 일반 몬스터·중간 보스 특성 설명 (마우스를 올리면 말풍선)
        private Image _debuffImage;
        private Color _debuffColor;
        private Sprite _debuffSprite;      // 프리팹에 들어 있는 원래 디버프 아이콘 그림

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

            _debuffImage = _debuffIcon.GetComponent<Image>();
            if (_debuffImage != null)
            {
                _debuffSprite = _debuffImage.sprite;
                _debuffColor = _debuffImage.color;
            }

            _bossNameLabel.gameObject.SetActive(false);
            _debuffIcon.SetActive(false);
        }

        private void OnEnable()
        {
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Subscribe<EnemyDiceInfoEvent>(OnEnemyDice);
            SystemEventBus.Subscribe<ItemTriggeredEvent>(OnItemTriggered);
            SystemEventBus.Subscribe<BattleEndedEvent>(OnBattleEnded);
        }

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            SystemEventBus.Unsubscribe<EnemyDiceInfoEvent>(OnEnemyDice);
            SystemEventBus.Unsubscribe<ItemTriggeredEvent>(OnItemTriggered);
            SystemEventBus.Unsubscribe<BattleEndedEvent>(OnBattleEnded);
        }

        // 유물은 노드에 들어서자마자 발동해서 이 이벤트보다 먼저 올 수도, 나중에 올 수도 있다 → 어느 쪽이든 Show가 다시 그린다
        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            _encounter = e.Encounter;
            Show();
        }

        private void OnItemTriggered(in ItemTriggeredEvent e)
        {
            ItemDefinition item = ItemCatalog.Get(e.ItemId);
            if (item == null || item.Kind != ItemKind.PurgeEffect) return;
            _traitPurged = true;
            Show();
        }

        private void OnBattleEnded(in BattleEndedEvent e) => _traitPurged = false;

        private void Show()
        {
            NodeType type = _encounter.Type;
            bool showName = _encounter.IsBattle;   // 일반 몬스터, 중간 보스, 최종 보스 모두 (상점은 제외)
            MonsterData monster = _encounter.Monster;

            _bossNameLabel.gameObject.SetActive(showName && monster != null);
            if (showName && monster != null) _bossNameLabel.text = monster.name;

            _debuffDesc = "";
            bool hasTrait = false;

            BossDebuffData debuff = _encounter.BossDebuff;   // 최종 보스 디버프, 또는 일반 적·중간 보스의 전투 특성(카운터 약점 등)

            if (type == NodeType.Boss)
            {
                if (debuff != null) _debuffDesc = TooltipText.Build("[" + BossName(monster) + "]", debuff.desc);   // 보스 이름 + 디버프 설명
            }
            else
            {
                if (_encounter.IsBattle && monster != null)   // 일반 몬스터와 중간 보스 (상점은 제외)
                {
                    _debuffDesc = _traitPurged ? PurgedText(monster) : TraitText(monster);
                    hasTrait = _debuffDesc.Length > 0;
                }

                if (debuff != null && !string.IsNullOrEmpty(debuff.desc))
                    _debuffDesc = _debuffDesc.Length > 0 ? _debuffDesc + "\n" + TooltipText.Desc(debuff.desc) : TooltipText.Desc(debuff.desc);
            }

            if (_debuffImage != null)
            {
                _debuffImage.sprite = hasTrait ? TraitSprite(type) : _debuffSprite;
                bool onlyPurged = _traitPurged && hasTrait && debuff == null;   // 다른 특성이 남아 있으면 그대로 밝게
                _debuffImage.color = onlyPurged ? _purgedColor : _debuffColor;
            }
            _debuffIcon.SetActive(_debuffDesc.Length > 0);
        }

        // 일반 몬스터 → 중간 보스 → 보스 디버프 그림 순서로, 비어 있으면 다음 것을 쓴다
        private Sprite TraitSprite(NodeType type)
        {
            if (type != NodeType.MidBoss && _normalTraitSprite != null) return _normalTraitSprite;
            return _midBossTraitSprite != null ? _midBossTraitSprite : _debuffSprite;
        }

        private static string PurgedText(MonsterData monster)
        {
            IMonsterEffect rule = MonsterEffectRegistry.Get(monster.id);
            return TooltipText.Build(rule != null ? "[" + rule.EffectName + "]" : "", "특성 제거됨");
        }

        // "탐욕의 징수원, 마몬" → "마몬" (쉼표가 없으면 이름 그대로)
        private static string BossName(MonsterData monster)
        {
            string name = monster != null && monster.name != null ? monster.name : "";
            return name.Substring(name.IndexOf(',') + 1).Trim();
        }

        /// <summary>특성 이름(굵게) + 설명(연하게). 규칙이 없으면 Desc만, 둘 다 없으면 빈 문자열.</summary>
        private static string TraitText(MonsterData monster)
        {
            IMonsterEffect rule = MonsterEffectRegistry.Get(monster.id);
            return TooltipText.Build(rule != null ? "[" + rule.EffectName + "]" : "", monster.desc);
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
