using DG.Tweening;
using DiceHero.GameSystem.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 한쪽(플레이어 또는 몬스터)의 행동 배지. 총합 위에 뜬다.
    ///  - 행동 공개: 아이콘 + "공격/회복/카운터"(버스트면 "행동 불가")가 툭 튀어나온다 (Show).
    ///  - 카운터 결과: 발동하면 "막음!"(파랑), 헛돌면 "빗나감"(회색) (ShowCounterResult).
    /// 선공 표시는 행동 카드 팝업(ActionCardsPanel)이 맡는다.
    /// BattlePresentationDirector가 호출한다. 이 오브젝트는 항상 켜 두고, 보이는 부분은 _root로 켜고 끈다.
    /// 작성자: RMS
    /// </summary>
    public sealed class ActionBadgeView : MonoBehaviour
    {
        [SerializeField] private GameObject _root;
        [SerializeField] private Image _icon;
        [SerializeField] private TMP_Text _label;
        [Tooltip("카운터 결과 문구 \"막음!\" / \"빗나감\" (선택 사항)")]
        [SerializeField] private TMP_Text _resultLabel;

        [Header("행동별 아이콘")]
        [SerializeField] private Sprite _attackIcon;
        [SerializeField] private Sprite _healIcon;
        [SerializeField] private Sprite _counterIcon;
        [Tooltip("버스트로 행동하지 못할 때 (비우면 아이콘 숨김)")]
        [SerializeField] private Sprite _noneIcon;

        [Header("행동별 글자색")]
        [SerializeField] private Color _attackColor = Color.white;
        [SerializeField] private Color _healColor = Color.white;
        [SerializeField] private Color _counterColor = new Color32(0xD1, 0x00, 0x00, 0xFF);   // 양쪽 모두 붉은색
        [SerializeField] private Color _noneColor = new Color(0.6f, 0.6f, 0.6f);

        [Header("카운터 결과")]
        [SerializeField] private string _blockedText = "막음!";
        [SerializeField] private Color _blockedColor = new Color(0.2f, 0.45f, 1f);           // 파랑
        [SerializeField] private string _missedText = "빗나감";
        [SerializeField] private Color _missedColor = new Color(0.6f, 0.6f, 0.6f);            // 회색

        [Header("연출")]
        [SerializeField, Min(0.05f)] private float _popSeconds = 0.25f;

        private void Awake() => Hide();

        public void Show(BattleAction action)
        {
            switch (action)
            {
                case BattleAction.Attack: Set(_attackIcon, "공격", _attackColor); break;
                case BattleAction.Heal: Set(_healIcon, "회복", _healColor); break;
                case BattleAction.Counter: Set(_counterIcon, "카운터", _counterColor); break;
                default: Set(_noneIcon, "행동 불가", _noneColor); break;
            }

            if (_resultLabel != null) _resultLabel.gameObject.SetActive(false);

            _root.SetActive(true);
            Pop(_root.transform);
        }

        /// <summary>카운터를 골랐을 때만 부른다. 발동했으면 "막음!", 헛돌았으면 "빗나감".</summary>
        public void ShowCounterResult(bool triggered)
        {
            if (_resultLabel == null) return;
            _resultLabel.text = triggered ? _blockedText : _missedText;
            _resultLabel.color = triggered ? _blockedColor : _missedColor;
            _resultLabel.gameObject.SetActive(true);
            Transform t = _resultLabel.transform;
            t.DOKill(true);
            t.DOPunchScale(Vector3.one * 0.3f, 0.25f, 1, 0f).SetUpdate(true).SetLink(gameObject);
        }

        public void Hide()
        {
            if (_root == null) return;
            _root.transform.DOKill(true);
            _root.SetActive(false);
        }

        private void Pop(Transform t)
        {
            t.DOKill(true);
            t.localScale = Vector3.zero;
            t.DOScale(1f, _popSeconds).SetEase(Ease.OutBack).SetUpdate(true).SetLink(gameObject);
        }

        private void Set(Sprite icon, string text, Color color)
        {
            if (_icon != null)
            {
                _icon.sprite = icon;
                _icon.enabled = icon != null;
            }
            _label.text = text;
            _label.color = color;
        }
    }
}
