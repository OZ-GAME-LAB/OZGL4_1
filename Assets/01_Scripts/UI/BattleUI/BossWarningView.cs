using Data;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using DiceHero.GameSystem.Run;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 보스 출현 배너. 보스 노드에 들어가면 화면을 막고 경고를 띄운다. 클릭(또는 Enter)하면 닫히고 전투를 시작한다.
    ///  - 이름: 시트 Monster 탭 Name의 쉼표 앞은 수식어("666의 악마,"), 뒤는 보스 이름("사탄 출현!!").
    ///    쉼표가 없으면(중간 보스 등) 수식어 줄을 숨긴다.
    ///  - 디버프: BossDebuff 탭 Desc. 디버프가 없으면(중간 보스) 디버프 줄을 숨긴다.
    ///  - 입력: 전투는 배너 뒤에서 이미 굴림 단계로 시작돼 있다. 화면 전체 Blocker가 마우스를,
    ///    같은 오브젝트의 HotkeyFocusScope(Modal)가 키보드를 막는다. 막 뜬 직후의 실수 클릭은 무시한다.
    /// 이 오브젝트는 항상 켜 두고, 보이는 부분은 _root만 켜고 끈다. 배너 어디를 눌러도 닫힌다.
    /// 작성자: RMS
    /// </summary>
    
    public sealed class BossWarningView : MonoBehaviour, IPointerClickHandler
    {
        [SerializeField] private GameObject _root;
        [Tooltip("화면 전체를 덮는 Blocker의 Button. 클릭과 Enter(키보드 포커스)를 받는다.")]
        [SerializeField] private Button _clickArea;

        [Header("글자")]
        [SerializeField] private RectTransform _banner;
        [SerializeField] private TMP_Text _warningLabel;
        [SerializeField] private TMP_Text _modifierLabel;
        [SerializeField] private TMP_Text _bossNameLabel;
        [SerializeField] private TMP_Text _debuffLabel;
        [Tooltip("\"클릭하여 시작\" 같은 안내 문구 (선택)")]
        [SerializeField] private TMP_Text _hintLabel;
        [SerializeField] private string _bossNameFormat = "{0} 출현!!";

        [Header("대상")]
        [Tooltip("켜면 중간 보스 노드에서도 띄운다 (디버프 줄 없이)")]
        [SerializeField] private bool _showForMidBoss = true;

        [Header("연출 (배속과 상관없이)")]
        [SerializeField, Min(0.05f)] private float _popSeconds = 0.3f;
        [Tooltip("Warning! 글자가 깜빡이는 반 주기 (초). 0이면 깜빡이지 않음")]
        [SerializeField, Min(0f)] private float _blinkSeconds = 0.4f;
        [Tooltip("뜬 뒤 이 시간 동안은 클릭해도 닫히지 않는다 (넘기기 실수 방지)")]
        [SerializeField, Min(0f)] private float _minShowSeconds = 0.6f;
        [SerializeField, Min(0.01f)] private float _closeSeconds = 0.2f;

        private CanvasGroup _group;
        private float _openedAt;
        private bool _closing;

        private void Awake()
        {
            // 닫힐 때 서서히 사라지게 Root에 CanvasGroup을 쓴다 (없으면 붙인다)
            if (!_root.TryGetComponent(out _group)) _group = _root.AddComponent<CanvasGroup>();
            if (_clickArea != null) _clickArea.onClick.AddListener(TryClose);
            if (_hintLabel != null) _hintLabel.raycastTarget = false;
            HideImmediate();
        }

        private void OnEnable() => SystemEventBus.Subscribe<NodeEnteredEvent>(OnNodeEntered);

        private void OnDisable()
        {
            SystemEventBus.Unsubscribe<NodeEnteredEvent>(OnNodeEntered);
            HideImmediate();
        }

        private void OnNodeEntered(in NodeEnteredEvent e)
        {
            NodeEncounter enc = e.Encounter;
            bool show = enc.Type == NodeType.Boss || (_showForMidBoss && enc.Type == NodeType.MidBoss);
            if (!show) return;

            MonsterData monster = enc.Monster;
            if (monster == null) return;

            // 양쪽이 달려 나온 뒤에 띄운다 (StageIntroView가 없으면 바로)
            string fullName = monster.name;
            string debuffDesc = enc.BossDebuff?.desc;
            StageIntroView.WhenFinished(() => Show(fullName, debuffDesc));
        }

        // ================= 표시 =================

        private void Show(string fullName, string debuffDesc)
        {
            SplitName(fullName, out string modifier, out string bossName);

            SetLine(_modifierLabel, modifier);
            if (_bossNameLabel != null) _bossNameLabel.text = string.Format(_bossNameFormat, bossName);
            SetLine(_debuffLabel, debuffDesc);

            KillTweens();
            _closing = false;
            _group.alpha = 1f;
            _group.blocksRaycasts = true;
            _root.SetActive(true);
            _openedAt = Time.unscaledTime;

            if (_banner != null)
            {
                _banner.localScale = Vector3.zero;
                _banner.DOScale(1f, _popSeconds).SetEase(Ease.OutBack).SetUpdate(true).SetLink(gameObject);
            }

            if (_warningLabel != null && _blinkSeconds > 0f)
            {
                _warningLabel.alpha = 1f;
                _warningLabel.DOFade(0.25f, _blinkSeconds).SetLoops(-1, LoopType.Yoyo)
                    .SetEase(Ease.InOutSine).SetUpdate(true).SetLink(gameObject);
            }
        }

        /// <summary>"666의 악마, 사탄" → 수식어 "666의 악마," / 이름 "사탄". 쉼표가 없으면 수식어는 빈 문자열.</summary>
        private static void SplitName(string fullName, out string modifier, out string bossName)
        {
            fullName = fullName ?? "";
            int comma = fullName.IndexOf(',');
            if (comma < 0)
            {
                modifier = "";
                bossName = fullName.Trim();
                return;
            }
            modifier = fullName.Substring(0, comma + 1).Trim();
            bossName = fullName.Substring(comma + 1).Trim();
        }

        private static void SetLine(TMP_Text label, string text)
        {
            if (label == null) return;
            bool has = !string.IsNullOrWhiteSpace(text);
            label.gameObject.SetActive(has);
            if (has) label.text = text;
        }

        // ================= 닫기 =================

        // 배너·글자 위를 눌러도 이벤트가 부모로 올라와 여기서 닫힌다 (Blocker는 Button이 받는다)
        public void OnPointerClick(PointerEventData eventData) => TryClose();

        private void TryClose()
        {
            if (!_root.activeSelf || _closing) return;
            if (Time.unscaledTime - _openedAt < _minShowSeconds) return;

            _closing = true;
            _group.blocksRaycasts = false;   // 사라지는 동안 아래 버튼을 바로 누를 수 있게
            _group.DOFade(0f, _closeSeconds).SetUpdate(true).SetLink(gameObject).OnComplete(HideImmediate);
        }

        private void HideImmediate()
        {
            KillTweens();
            _closing = false;
            if (_group != null) { _group.alpha = 1f; _group.blocksRaycasts = true; }
            if (_banner != null) _banner.localScale = Vector3.one;
            if (_warningLabel != null) _warningLabel.alpha = 1f;
            _root.SetActive(false);
        }

        private void KillTweens()
        {
            if (_group != null) _group.DOKill();
            if (_banner != null) _banner.DOKill();
            if (_warningLabel != null) _warningLabel.DOKill();
        }
    }
}
