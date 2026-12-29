using System;
using Data;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Run;
using TMPro;
using UnityEngine;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 스테이지 시작 표시. 플레이어와 몬스터가 화면 밖에서 달려 나오는 동안(BattleStage)
    /// 띠에 "STAGE 3 / 고블린"을 보여 주고, 둘이 자리에 설 때까지 전투 입력을 막는다.
    ///  - 전투는 이미 굴림 단계로 시작돼 있다. 투명한 Blocker가 마우스를, 같은 오브젝트의 HotkeyFocusScope(Modal)가 키보드를 막는다
    ///  - 최종 보스는 띠 없이 달려 나오기만 하고, 끝나면 보스 배너(BossWarningView)가 뜬다
    ///  - 상점에서는 나오지 않는다
    ///  - 루프를 넘긴 뒤 첫 전투에서는 둘이 선 다음 체력 회복 연출(LoopHealView)까지 보여 주고 전투를 시작한다
    /// 이 오브젝트는 항상 켜 두고, 보이는 부분은 _root만 켜고 끈다.
    /// 작성자: RMS
    /// </summary>
    public sealed class StageIntroView : MonoBehaviour
    {
        private const float DefaultSeconds = 0.8f;   // 씬에 BattleStage가 없을 때

        [SerializeField] private GameObject _root;

        [Header("띠")]
        [SerializeField] private RectTransform _band;
        [SerializeField] private TMP_Text _stageLabel;
        [SerializeField] private TMP_Text _nameLabel;
        [SerializeField] private string _stageFormat = "STAGE {0}";
        [Tooltip("루프의 첫 스테이지. {0} = 루프, {1} = 스테이지")]
        [SerializeField] private string _loopStartFormat = "LOOP {0}  STAGE {1}";

        [Header("시간 (초, 배속을 따름)")]
        [SerializeField, Min(0.01f)] private float _popSeconds = 0.15f;
        [Tooltip("둘이 자리에 선 뒤 띠를 더 보여 주는 시간. 이때까지 입력이 막힌다")]
        [SerializeField, Min(0f)] private float _afterSeconds = 0.2f;
        [SerializeField, Min(0.01f)] private float _closeSeconds = 0.2f;

        private static StageIntroView s_current;

        private CanvasGroup _group;
        private Sequence _sequence;
        private Action _onFinished;

        /// <summary>
        /// 달려 나오기가 끝나면 실행한다 (보스 배너처럼 그 뒤에 떠야 하는 것). 씬에 StageIntroView가 없으면 바로 실행한다.
        /// NodeEnteredEvent를 받은 자리에서 부른다.
        /// </summary>
        public static void WhenFinished(Action action)
        {
            if (s_current == null) action();
            else s_current._onFinished += action;
        }

        private void Awake()
        {
            if (!_root.TryGetComponent(out _group)) _group = _root.AddComponent<CanvasGroup>();
            Hide();
        }

        private void OnEnable()
        {
            s_current = this;
            SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);
        }

        private void OnDisable()
        {
            if (s_current == this) s_current = null;
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            _onFinished = null;
            Hide();
        }

        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            NodeEncounter node = e.Encounter;
            Hide();
            if (!node.IsBattle) return;

            _root.SetActive(true);

            bool showBand = node.Type != NodeType.Boss;
            _band.gameObject.SetActive(showBand);
            if (showBand)
            {
                int stage = node.NodeIndex + 1;
                _stageLabel.text = node.NodeIndex == 0
                    ? string.Format(_loopStartFormat, node.LoopIndex, stage)
                    : string.Format(_stageFormat, stage);

                MonsterData monster = node.Monster;
                _nameLabel.text = monster != null ? monster.name : "";

                _band.localScale = new Vector3(1f, 0f, 1f);
                _band.DOScale(Vector3.one, _popSeconds).SetEase(Ease.OutQuad).SetLink(gameObject);
            }

            BattleStage battleStage = BattleStage.Current;
            float seconds = battleStage != null ? battleStage.EntranceSeconds : DefaultSeconds;

            _sequence = DOTween.Sequence();
            _sequence.AppendInterval(seconds + _afterSeconds);

            // 루프를 넘긴 뒤 첫 전투: 띠를 접고, 체력 회복 연출이 끝날 때까지 입력을 더 막는다
            float healSeconds = LoopHealView.PendingSeconds;
            if (healSeconds > 0f)
            {
                _sequence.Append(_band.DOScaleY(0f, _popSeconds).SetEase(Ease.InQuad));
                _sequence.AppendCallback(LoopHealView.Play);
                _sequence.AppendInterval(healSeconds);
            }
            _sequence.SetLink(gameObject).OnComplete(Finish);
        }

        private void Finish()
        {
            _sequence = null;

            Action action = _onFinished;
            _onFinished = null;
            action?.Invoke();

            _group.blocksRaycasts = false;   // 사라지는 동안에도 전투 버튼을 바로 누를 수 있게
            _group.DOFade(0f, _closeSeconds).SetLink(gameObject).OnComplete(Hide);
        }

        private void Hide()
        {
            if (_sequence != null)
            {
                _sequence.Kill();
                _sequence = null;
            }
            _band.DOKill();
            _band.localScale = Vector3.one;
            if (_group != null)
            {
                _group.DOKill();
                _group.alpha = 1f;
                _group.blocksRaycasts = true;
            }
            _root.SetActive(false);
        }
    }
}
