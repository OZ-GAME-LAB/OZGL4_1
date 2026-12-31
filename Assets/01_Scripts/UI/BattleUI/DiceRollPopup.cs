using System;
using System.Threading;
using Cysharp.Text;
using Cysharp.Threading.Tasks;
using Data;
using DG.Tweening;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Dice;
using DiceHero.GameSystem.Events;
using DiceHero.UI.Common;
using DiceHero.UI.Events;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.UI.Battle
{
    /// <summary>
    /// 화면 가운데 주사위 굴림 팝업. ROLL을 누르면(= 플레이어의 DiceRolledEvent) 주사위가 굴러가고 나온 눈을 보여 준 뒤 닫히며,
    /// 끝나는 순간 RollAnimationFinishedEvent를 발행한다 (총합 갱신, ROLL/STOP 재활성화, 총합 공개의 기준 시점).
    /// 몬스터의 굴림은 이벤트로 오지 않으므로 이 팝업에도 나타나지 않는다.
    /// 굴리는 동안은 _rollFrames(스프라이트 시트 프레임)를 스크립트로 바꿔 끼우고,
    /// 끝나면 나온 눈 값의 숫자 주사위 그림(_faces)을 보여 준다. 그림이 없는 값은 아이콘 + 숫자 텍스트로 대신한다.
    /// 벨페고르 디버프로 눈이 가려진 턴(DiceRolledEvent.HideFace)에는 나온 눈 대신 "?" 주사위를 보여 준다. 총합 표시 여부는 BattlePresentationDirector에서 처리한다. (RMS)
    /// 굴러가는 그림과 숫자 주사위는 주사위 등급(일반/희귀/영웅/전설)에 맞는 색으로 보인다. 그림은 하나만 쓰고 셰이더가 색을 바꾼다. (RMS)
    /// Animator를 쓰지 않는 이유: UI에 Animator를 붙이면 재생하지 않을 때도 Canvas를 매 프레임 다시 그리고,
    /// 이 팝업의 다른 연출과 시간 기준(배속 무시)을 맞추기도 어렵다. (RMS: 프레임 굴림 추가)
    /// </summary>
    public sealed class DiceRollPopup : MonoBehaviour
    {
        [SerializeField] private GameObject _root;
        [SerializeField] private Image _diceImage;
        [SerializeField] private TMP_Text _valueLabel;
        [SerializeField] private DiceIconLibrary _icons;
        [SerializeField] private float _rollSeconds = 0.8f;
        [SerializeField] private float _holdSeconds = 0.4f;

        [Header("굴림 프레임 (비워 두면 예전처럼 아이콘을 회전)")]
        [Tooltip("DiceRoll_sprite_0 ~ 12 순서대로")]
        [SerializeField] private Sprite[] _rollFrames;
        [SerializeField, Min(1)] private int _framesPerSecond = 16;
        [Tooltip("결과 그림이 없는 값일 때, 굴린 주사위의 아이콘으로 바꿔 보여 준다. 끄면 마지막 프레임에서 멈춘다.")]
        [SerializeField] private bool _showIconAfterRoll = true;

        [Header("결과 눈 그림")]
        [Tooltip("눈 값 → 숫자 주사위 그림. 그림이 있는 값은 숫자 텍스트를 숨긴다.")]
        [SerializeField] private DiceFaceLibrary _faces;
        [Tooltip("눈이 가려진 턴(벨페고르)에 보여 줄 ? 주사위. 비워 두면 주사위 아이콘 + ? 글자로 대신한다.")]
        [SerializeField] private Sprite _hiddenFace;
        [Tooltip("결과 그림이 나올 때 한 번 커졌다 돌아오는 정도 (0.2 = 20%). 0이면 끔.")]
        [SerializeField, Range(0f, 1f)] private float _facePunch = 0.2f;
        [SerializeField, Min(0.05f)] private float _facePunchSeconds = 0.25f;

        /// <summary>등급 하나의 주사위 색. 밝기 순서대로 입힌다 (DiceGradeColor 셰이더).</summary>
        [Serializable]
        private sealed class GradeColors
        {
            [Tooltip("숫자와 점")] public Color ink;
            [Tooltip("외곽선")] public Color outline;
            [Tooltip("옆면 (어두운 쪽)")] public Color side;
            [Tooltip("옆면과 앞면 사이 모서리")] public Color edge;
            [Tooltip("앞면")] public Color front;
            [Tooltip("앞면과 윗면 사이의 줄")] public Color ridge;
            [Tooltip("윗면")] public Color top;

            public GradeColors(uint ink, uint outline, uint side, uint edge, uint front, uint ridge, uint top)
            {
                this.ink = Hex(ink);
                this.outline = Hex(outline);
                this.side = Hex(side);
                this.edge = Hex(edge);
                this.front = Hex(front);
                this.ridge = Hex(ridge);
                this.top = Hex(top);
            }

            private static Color Hex(uint rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
        }

        [Header("등급별 색")]
        [Tooltip("DiceGradeColor 셰이더. 비워 두면 색을 바꾸지 않고 원래 그림(하늘색)대로 보인다.")]
        [SerializeField] private Shader _gradeShader;
        [SerializeField] private GradeColors _common = new GradeColors(0x4A1E34, 0x662C44, 0xCC8492, 0xE6BCB2, 0xEFE8DC, 0xBEE0D2, 0xD3F3E6);
        [SerializeField] private GradeColors _rare = new GradeColors(0x06245E, 0x0B357F, 0x1F70E0, 0x45AEF8, 0x8CCBFF, 0xC6CEF5, 0xFFD0EA);
        [SerializeField] private GradeColors _epic = new GradeColors(0x3E0C52, 0x5C1670, 0x9A34C0, 0xD84CC4, 0xFF82CE, 0xE8B9E6, 0xD2F0FF);
        [SerializeField] private GradeColors _legend = new GradeColors(0x4E1640, 0x6E2150, 0xE2654E, 0xFFA552, 0xFFDA66, 0xF8DDB3, 0xF1E0FF);

        private static readonly int InkId = Shader.PropertyToID("_Ink");
        private static readonly int OutlineId = Shader.PropertyToID("_Outline");
        private static readonly int SideId = Shader.PropertyToID("_Side");
        private static readonly int EdgeId = Shader.PropertyToID("_Edge");
        private static readonly int FrontId = Shader.PropertyToID("_Front");
        private static readonly int RidgeId = Shader.PropertyToID("_Ridge");
        private static readonly int TopId = Shader.PropertyToID("_Top");

        private Material _gradeMaterial;   // 실행 중에 하나만 만들어 굴릴 때마다 색을 바꿔 쓴다

        public bool IsPlaying { get; private set; }

        private void Awake()
        {
            if (_gradeShader != null) _gradeMaterial = new Material(_gradeShader) { hideFlags = HideFlags.HideAndDontSave };
            _root.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_gradeMaterial != null) Destroy(_gradeMaterial);
        }

        private void OnEnable() => SystemEventBus.Subscribe<DiceRolledEvent>(OnDiceRolled);
        private void OnDisable() => SystemEventBus.Unsubscribe<DiceRolledEvent>(OnDiceRolled);

        private void OnDiceRolled(in DiceRolledEvent e)
        {
            if (!e.IsPlayer) return;
            PlayAsync(e.Batch.R0, e.Batch.RunningRawTotal, e.HideFace, SkipNextRoll).Forget();
            SkipNextRoll = false;
        }

        /// <summary>
        /// 다음 굴림 결과는 연출 없이 끝낸다. 선택 팝업(DiceChoicePopup)이 PreviewAsync로 이미 굴리는 모습을 보여 준 주사위용.
        /// </summary>
        public bool SkipNextRoll { get; set; }

        /// <summary>
        /// 굴리는 모습만 보여 준다. 결과가 확정된 것이 아니라서 총합을 갱신하는 RollAnimationFinishedEvent는 보내지 않는다.
        /// </summary>
        public async UniTask PreviewAsync(string diceId, int value)
        {
            IsPlaying = true;
            await ShowRollAsync(diceId, value, false, this.GetCancellationTokenOnDestroy());
            IsPlaying = false;
        }

        private async UniTaskVoid PlayAsync(DiceFaceResult face, int runningTotal, bool hideFace, bool skip)
        {
            var ct = this.GetCancellationTokenOnDestroy();
            IsPlaying = true;

            // 연출이 없어도 한 프레임은 기다린다. 다른 곳이 DiceRolledEvent를 모두 받은 뒤에 "끝났다"를 알려야 한다
            if (skip) await UniTask.Yield(PlayerLoopTiming.Update, ct);
            else await ShowRollAsync(face.DefinitionId, face.Value, hideFace, ct);

            IsPlaying = false;
            UIEventBus.Publish(new RollAnimationFinishedEvent(face.SlotIndex, face.DefinitionId, face.Value, runningTotal));
        }

        // 굴러가는 그림 → 결과 → 잠깐 멈춤 → 닫기
        private async UniTask ShowRollAsync(string diceId, int value, bool hideFace, CancellationToken ct)
        {
            UIEventBus.Publish(new RollAnimationStartedEvent(diceId));

            // 교환 주사위는 눈이 없다(값이 항상 0) → ? 주사위로 보여 준다 (RMS)
            DiceData data = GameData.GetDice(diceId);
            if (data != null && data.effectType == DiceEffectType.SwapTotals) hideFace = true;

            _root.SetActive(true);
            _valueLabel.text = "";
            Sprite icon = _icons != null ? _icons.Get(diceId) : null;

            // 굴림 프레임과 숫자 주사위는 등급 색으로. 아이콘은 이미 등급별 그림이라 색을 바꾸지 않는다
            bool usesFrames = _rollFrames != null && _rollFrames.Length > 0;
            ApplyGradeColor(diceId);
            _diceImage.material = usesFrames ? _gradeMaterial : null;

            Transform dice = _diceImage.transform;
            dice.DOKill(true);
            dice.localRotation = Quaternion.identity;

            if (usesFrames)
            {
                // 프레임 굴림: 시트 그림이 이미 구르고 있으므로 회전하지 않는다 (회전하면 픽셀이 깨짐)
                float step = 1f / _framesPerSecond;
                float elapsed = 0f;
                int frame = 0;
                while (elapsed < _rollSeconds)
                {
                    _diceImage.sprite = _rollFrames[frame % _rollFrames.Length];
                    frame++;
                    await UniTask.Delay(TimeSpan.FromSeconds(step), DelayType.UnscaledDeltaTime, cancellationToken: ct);
                    elapsed += step;
                }
            }
            else
            {
                // 프레임이 없을 때: 예전 방식 (아이콘 회전)
                _diceImage.sprite = icon;
                dice.DORotate(new Vector3(0f, 0f, 360f * 3f), _rollSeconds, RotateMode.FastBeyond360)
                    .SetEase(Ease.OutCubic).SetLink(gameObject);
                await UniTask.Delay(TimeSpan.FromSeconds(_rollSeconds), DelayType.UnscaledDeltaTime, cancellationToken: ct);
            }

            // 결과 표시: 숫자 주사위 그림이 있으면 그것만, 없으면 아이콘 + 숫자 텍스트
            if (TryGetFace(value, hideFace, out Sprite faceSprite))
            {
                dice.DOKill(true);
                dice.localRotation = Quaternion.identity;
                _diceImage.sprite = faceSprite;
                _diceImage.material = _gradeMaterial;
                _valueLabel.gameObject.SetActive(false);

                // 결과 강조: 한 번 "툭" 커졌다 돌아옴 (vibrato 1, elasticity 0 → 흔들림 없이 한 번만)
                if (_facePunch > 0f)
                {
                    dice.localScale = Vector3.one;
                    dice.DOPunchScale(Vector3.one * _facePunch, _facePunchSeconds, 1, 0f)
                        .SetUpdate(true)   // 이 팝업은 배속과 상관없이 돈다
                        .SetLink(gameObject);
                }
            }
            else
            {
                if (usesFrames && _showIconAfterRoll && icon != null)
                {
                    _diceImage.sprite = icon;
                    _diceImage.material = null;
                }
                _valueLabel.gameObject.SetActive(true);
                if (hideFace) _valueLabel.text = "?";
                else _valueLabel.SetTextFormat("{0}", value);
                _valueLabel.transform.DOKill(true);
                _valueLabel.transform.DOPunchScale(Vector3.one * 0.4f, 0.3f).SetLink(gameObject);
            }

            await UniTask.Delay(TimeSpan.FromSeconds(_holdSeconds), DelayType.UnscaledDeltaTime, cancellationToken: ct);

            _root.SetActive(false);
        }

        /// <summary>이 주사위의 등급 색을 입힌 머티리얼 (선택 팝업이 숫자 주사위를 같은 색으로 보여 줄 때). 셰이더가 없으면 null.</summary>
        public Material GetGradeMaterial(string diceId)
        {
            ApplyGradeColor(diceId);
            return _gradeMaterial;
        }

        private void ApplyGradeColor(string diceId)
        {
            if (_gradeMaterial == null) return;
            DiceData dice = GameData.GetDice(diceId);
            Grade grade = dice != null ? dice.grade : Grade.Common;
            GradeColors c = grade == Grade.Legend ? _legend
                : grade == Grade.Epic ? _epic
                : grade == Grade.Rare ? _rare
                : _common;

            _gradeMaterial.SetColor(InkId, c.ink);
            _gradeMaterial.SetColor(OutlineId, c.outline);
            _gradeMaterial.SetColor(SideId, c.side);
            _gradeMaterial.SetColor(EdgeId, c.edge);
            _gradeMaterial.SetColor(FrontId, c.front);
            _gradeMaterial.SetColor(RidgeId, c.ridge);
            _gradeMaterial.SetColor(TopId, c.top);
        }

        // 보여 줄 결과 그림. 눈이 가려진 턴에는 나온 값과 상관없이 ? 주사위
        private bool TryGetFace(int value, bool hidden, out Sprite sprite)
        {
            if (hidden)
            {
                sprite = _hiddenFace;
                return sprite != null;
            }
            sprite = null;
            return _faces != null && _faces.TryGet(value, out sprite);
        }
    }
}
