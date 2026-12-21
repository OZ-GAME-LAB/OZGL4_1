using System.Collections.Generic;
using System.Threading;
using Core;
using Cysharp.Text;
using Cysharp.Threading.Tasks;
using Data;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DiceHero.UI.Title
{
    /// <summary>
    /// 캐릭터 선택 패널 (타이틀 "새로 하기" 다음 화면).
    /// - 좌우 화살표로 캐릭터를 돌리고, 가운데에 오면 팔짝 뛴다. 아래 칸에 체력 / 공격력 / DP.
    /// - 잠긴 캐릭터: 검은 실루엣 + 빨간 해금 조건. 선택하기는 눌러지지 않는다.
    /// - 새로 해금된 캐릭터가 있으면 패널이 열릴 때 연출: 그쪽으로 돌아가며 → 흰색으로 → 조건 글자가 한 글자씩 지워지고
    ///   능력치가 나타남 → 팔짝. 여러 명이면 가까운 순서대로. 위쪽 스킵 버튼을 누르면 결과만 보여 준다.
    /// - 선택하기: 캐릭터 반짝 연출 뒤에 결과(CharacterStartStats)를 돌려준다. 돌아가기는 null.
    /// 이 스크립트는 "항상 켜져 있는" 오브젝트에 붙이고, 화면 전체는 _content(자식)에 둔다.
    /// </summary>
    public sealed class CharacterSelectPanel : MonoBehaviour
    {
        [Header("데이터")]
        [SerializeField] private CharacterCatalog _catalog;

        [Header("화면")]
        [Tooltip("패널 전체 루트(자식). 열릴 때 켜지고 닫힐 때 꺼진다. 이 스크립트가 붙은 오브젝트와 달라야 한다.")]
        [SerializeField] private GameObject _content;
        [SerializeField] private CharacterCarousel _carousel;
        [SerializeField] private TMP_Text _nameLabel;      // 선택 항목: 이름 (잠겨 있으면 ???)
        [SerializeField] private TMP_Text _statsLabel;     // 능력치 / 해금 조건

        [Header("버튼")]
        [SerializeField] private Button _leftButton;
        [SerializeField] private Button _rightButton;
        [SerializeField] private Button _selectButton;     // 선택하기 (오른쪽 아래)
        [SerializeField] private Button _backButton;       // 돌아가기 (왼쪽 아래)
        [SerializeField] private Button _skipButton;       // 해금 연출 스킵 (위쪽, 연출 중에만 보임)

        [Header("색")]
        [SerializeField] private Color _lockedTint = Color.black;                    // 잠긴 캐릭터 (윤곽만 보임)
        [SerializeField] private Color _lockedTextColor = new Color(1f, 0.25f, 0.25f, 1f);
        [SerializeField] private Color _statsTextColor = Color.white;

        [Header("해금 연출 속도")]
        [SerializeField, Min(0.1f)] private float _unlockTintSeconds = 0.7f;
        [SerializeField, Min(0.01f)] private float _secondsPerChar = 0.06f;
        [SerializeField, Min(0f)] private float _pauseSeconds = 0.3f;

        private readonly List<int> _targets = new List<int>(4);       // 해금 연출 대상 (캐릭터 번호)
        private readonly List<int> _order = new List<int>(4);         // 연출 순서
        private readonly List<string> _pendingIds = new List<string>(4);

        private string[] _diceTexts;      // 캐릭터별 "시작 주사위" 줄 (열 때 한 번만 만든다)
        private bool[] _shown;            // 지금 화면에서 "열린 모습"인지 (연출 전에는 해금돼 있어도 false)
        private int _center;
        private bool _busy;
        private bool _revealing;
        private bool _skipRequested;
        private Tween _active;
        private UniTaskCompletionSource<CharacterStartStats?> _result;

        /// <summary>캐릭터 목록이 있어 패널을 쓸 수 있는지. 없으면 타이틀이 패널 없이 바로 시작한다.</summary>
        public bool HasCharacters => _catalog != null && _catalog.Count > 0;

        // ───────────────────────── 준비 ─────────────────────────

        private void Awake()
        {
            if (_catalog == null || _content == null || _carousel == null || _statsLabel == null
                || _leftButton == null || _rightButton == null || _selectButton == null || _backButton == null)
            {
                Utils.LogError("[CharacterSelect] Catalog / Content / Carousel / Stats Label / 버튼 4개(좌·우·선택·돌아가기)를 연결해 주세요.");
                enabled = false;
                return;
            }
            if (_content == gameObject)
            {
                Utils.LogError("[CharacterSelect] Content는 이 스크립트가 붙은 오브젝트가 아닌 자식이어야 합니다.");
                enabled = false;
                return;
            }

            _leftButton.onClick.AddListener(OnLeftClicked);
            _rightButton.onClick.AddListener(OnRightClicked);
            _selectButton.onClick.AddListener(OnSelectClicked);
            _backButton.onClick.AddListener(OnBackClicked);
            if (_skipButton != null)
            {
                _skipButton.onClick.AddListener(OnSkipClicked);
                _skipButton.gameObject.SetActive(false);
            }
            _content.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_leftButton != null) _leftButton.onClick.RemoveListener(OnLeftClicked);
            if (_rightButton != null) _rightButton.onClick.RemoveListener(OnRightClicked);
            if (_selectButton != null) _selectButton.onClick.RemoveListener(OnSelectClicked);
            if (_backButton != null) _backButton.onClick.RemoveListener(OnBackClicked);
            if (_skipButton != null) _skipButton.onClick.RemoveListener(OnSkipClicked);
        }

        // ───────────────────────── 열기 / 닫기 ─────────────────────────

        /// <summary>패널을 열고 사용자가 고를 때까지 기다린다. 고르면 그 캐릭터의 시작 능력치, 돌아가기면 null.</summary>
        public async UniTask<CharacterStartStats?> OpenAsync(CancellationToken ct)
        {
            if (!enabled || !HasCharacters) return null;

            _result = new UniTaskCompletionSource<CharacterStartStats?>();
            using CancellationTokenRegistration registration = ct.Register(() => _result.TrySetResult(null));

            _busy = true;
            _revealing = false;
            _skipRequested = false;
            _content.SetActive(true);

            CharacterUnlocks.Refresh(_catalog);                 // 점수 조건으로 새로 열린 캐릭터 확인
            CharacterUnlocks.GetUnrevealed(_pendingIds);        // 아직 연출을 안 본 해금

            int count = _catalog.Count;
            _shown = new bool[count];
            _diceTexts = new string[count];
            var sprites = new List<Sprite>(count);
            _targets.Clear();
            for (int i = 0; i < count; i++)
            {
                CharacterDefinition d = _catalog[i];
                sprites.Add(d != null ? d.Portrait : null);
                _diceTexts[i] = BuildDiceText(d);

                bool unlocked = CharacterUnlocks.IsUnlocked(d);
                bool waiting = unlocked && _pendingIds.Contains(d.Id);   // 해금됐지만 연출 전
                _shown[i] = unlocked && !waiting;
                if (waiting) _targets.Add(i);
            }

            _carousel.Build(sprites);
            for (int i = 0; i < count; i++)
                _carousel.SetTint(i, _shown[i] ? Color.white : _lockedTint);

            int start = _catalog.IndexOf(CharacterUnlocks.LastSelectedId);
            _center = start >= 0 && _shown[start] ? start : FirstShownOrZero();
            _carousel.SnapTo(_center);
            ShowInfo(_center);
            UpdateButtons();

            if (_targets.Count > 0)
                await PlayRevealAsync();

            _busy = false;
            UpdateButtons();
            Focus(_selectButton.interactable ? _selectButton : _rightButton);

            return await _result.Task;
        }

        /// <summary>패널을 닫는다. (선택하기 뒤에는 인트로 · 씬 이동이 이어지므로 타이틀이 필요할 때만 부른다.)</summary>
        public void Close()
        {
            if (!enabled) return;
            _carousel.Clear();
            _content.SetActive(false);
            _busy = false;
            _revealing = false;
            _result?.TrySetResult(null);
        }

        /// <summary>Esc용 (HotkeyFocusScope의 On Cancel에 연결). 연출 중이면 스킵, 아니면 돌아가기.</summary>
        public void OnCancelPressed()
        {
            if (_revealing) OnSkipClicked();
            else OnBackClicked();
        }

        // ───────────────────────── 버튼 ─────────────────────────

        private void OnLeftClicked() => StepAsync(-1).Forget();
        private void OnRightClicked() => StepAsync(+1).Forget();

        private async UniTaskVoid StepAsync(int dir)
        {
            if (_busy || _revealing) return;
            _busy = true;
            UpdateButtons();

            await _carousel.RotateByAsync(dir);
            if (this == null) return;

            _center = _carousel.CurrentIndex;
            ShowInfo(_center);
            _busy = false;
            UpdateButtons();
            Focus(dir < 0 ? _leftButton : _rightButton);

            _carousel.HopAsync(_center).Forget();   // 가운데에 오면 살짝 튀어 오른다
        }

        private void OnSelectClicked() => SelectAsync().Forget();

        private async UniTaskVoid SelectAsync()
        {
            if (_busy || _revealing || _shown == null || !_shown[_center]) return;
            _busy = true;
            UpdateButtons();

            CharacterDefinition d = _catalog[_center];
            await _carousel.FlashAsync(_center);   // 반짝
            if (this == null) return;

            CharacterUnlocks.LastSelectedId = d.Id;
            _result?.TrySetResult(d.ToStartStats());   // 이후(인트로·씬 이동)는 타이틀이 한다. 그때까지 버튼은 잠긴 채로 둔다.
        }

        private void OnBackClicked()
        {
            if (_busy || _revealing) return;
            _result?.TrySetResult(null);
            Close();
        }

        private void OnSkipClicked()
        {
            if (!_revealing) return;
            _skipRequested = true;
            if (_active != null && _active.IsActive()) _active.Complete(true);
            _carousel.CompleteMotion();   // 돌아가는 중이면 목적지로
            _carousel.StopMotion();       // 뛰는 중이면 멈춤 (기다리던 연출 단계가 바로 풀린다)
        }

        // ───────────────────────── 해금 연출 ─────────────────────────

        private async UniTask PlayRevealAsync()
        {
            _revealing = true;
            UpdateButtons();
            Focus(_skipButton);

            BuildRevealOrder(_center);

            for (int k = 0; k < _order.Count && !_skipRequested; k++)
            {
                int idx = _order[k];

                await Wait(null, _carousel.RotateToAsync(idx));          // 그 캐릭터 쪽으로 이동
                if (this == null) return;
                _center = idx;
                ShowInfo(idx);                                           // 아직 검은 실루엣 + 빨간 조건
                if (_skipRequested) break;

                await Wait(DOVirtual.DelayedCall(_pauseSeconds, () => { }, true), default);
                if (_skipRequested) break;

                await RevealOneAsync(idx);
                if (this == null) return;
            }

            FinishReveal();
        }

        private async UniTask RevealOneAsync(int idx)
        {
            CharacterDefinition d = _catalog[idx];

            // 1) 검정 → 흰색
            if (_nameLabel != null) _nameLabel.SetText(d.DisplayName);
            await Wait(_carousel.TintTo(idx, Color.white, _unlockTintSeconds), default);
            if (_skipRequested) return;

            // 2) 해금 조건이 한 글자씩 지워진다
            await Wait(TypeTween(appear: false), default);
            if (_skipRequested) return;

            // 3) 능력치로 바뀌며 한 글자씩 나타난다
            _shown[idx] = true;
            SetStatsText(idx);
            _statsLabel.maxVisibleCharacters = 0;
            await Wait(TypeTween(appear: true), default);
            if (_skipRequested) return;

            // 4) 팔짝
            await _carousel.HopAsync(idx);
        }

        private void FinishReveal()
        {
            // 연출을 끝까지 봤든 스킵했든 결과 상태는 같다: 대상은 모두 열린 모습, 마지막 대상이 정면.
            for (int i = 0; i < _order.Count; i++)
            {
                _shown[_order[i]] = true;
                _carousel.SetTint(_order[i], Color.white);
            }

            if (_order.Count > 0)
            {
                int last = _order[_order.Count - 1];
                _carousel.SnapTo(last);
                _center = last;
            }

            CharacterUnlocks.MarkRevealed(_pendingIds);
            _revealing = false;
            _active = null;
            ShowInfo(_center);
            if (_skipButton != null) _skipButton.gameObject.SetActive(false);
        }

        // 지금 자리에서 가장 가까운 대상부터 차례로 (가까운 대상이 여럿이면 오른쪽 방향 먼저)
        private void BuildRevealOrder(int from)
        {
            int n = _catalog.Count;
            _order.Clear();
            var remaining = new List<int>(_targets);

            int cur = from;
            while (remaining.Count > 0)
            {
                int bestAt = 0, bestDist = int.MaxValue, bestFwd = int.MaxValue;
                for (int k = 0; k < remaining.Count; k++)
                {
                    int fwd = ((remaining[k] - cur) % n + n) % n;
                    int dist = Mathf.Min(fwd, n - fwd);
                    if (dist < bestDist || (dist == bestDist && fwd < bestFwd))
                    {
                        bestAt = k; bestDist = dist; bestFwd = fwd;
                    }
                }
                cur = remaining[bestAt];
                _order.Add(cur);
                remaining.RemoveAt(bestAt);
            }
        }

        // 글자 수만큼 maxVisibleCharacters를 줄이거나(지움) 늘린다(나타남)
        private Tween TypeTween(bool appear)
        {
            _statsLabel.ForceMeshUpdate();
            int total = _statsLabel.textInfo.characterCount;
            if (total <= 0) return null;

            float t = 0f;
            return DOTween.To(() => t, v =>
                {
                    t = v;
                    _statsLabel.maxVisibleCharacters = Mathf.RoundToInt(appear ? total * v : total * (1f - v));
                }, 1f, total * _secondsPerChar)
                .SetEase(Ease.Linear).SetUpdate(true).SetLink(gameObject);
        }

        // 트윈 하나(또는 이미 만들어진 UniTask)를 기다린다. 스킵이 Complete할 수 있도록 현재 트윈을 기억해 둔다.
        private async UniTask Wait(Tween tween, UniTask task)
        {
            _active = tween;
            if (tween != null) await tween.Completed();
            else await task;
            _active = null;
        }

        // ───────────────────────── 표시 ─────────────────────────

        private void ShowInfo(int idx)
        {
            CharacterDefinition d = _catalog[idx];
            bool open = _shown[idx];

            if (_nameLabel != null) _nameLabel.SetText(open ? d.DisplayName : "???");

            if (open) SetStatsText(idx);
            else
            {
                _statsLabel.color = _lockedTextColor;
                _statsLabel.SetText(d.UnlockHint ?? "");
                _statsLabel.maxVisibleCharacters = int.MaxValue;
            }
            UpdateButtons();
        }

        private void SetStatsText(int idx)
        {
            CharacterDefinition d = _catalog[idx];
            _statsLabel.color = _statsTextColor;
            _statsLabel.SetTextFormat("체력 : {0}\n공격력 : {1}\nDP : {2}\n시작 주사위 : {3}", d.Hp, d.Atk, d.Dp, _diceTexts[idx]);
            _statsLabel.maxVisibleCharacters = int.MaxValue;
        }

        private void UpdateButtons()
        {
            bool free = !_busy && !_revealing;
            bool many = _carousel != null && _carousel.Count > 1;
            _leftButton.interactable = free && many;
            _rightButton.interactable = free && many;
            _selectButton.interactable = free && _shown != null && _center < _shown.Length && _shown[_center];
            _backButton.interactable = free;
            if (_skipButton != null) _skipButton.gameObject.SetActive(_revealing);
        }

        // "일반 주사위 ×2, 황금 주사위" 형태. 이름은 Dice 시트의 name, 없으면 ID 그대로.
        // 비어 있으면 Config의 기본 시작 주사위를 보여 준다 (실제로 그걸 들고 시작하므로).
        private static string BuildDiceText(CharacterDefinition d)
        {
            if (d == null) return "";

            string[] ids = d.StartDice != null && d.StartDice.Length > 0 ? d.StartDice : GameData.Config.startDice;
            if (ids == null || ids.Length == 0) return "없음";

            using (Utf16ValueStringBuilder sb = ZString.CreateStringBuilder())
            {
                int i = 0;
                while (i < ids.Length)
                {
                    int run = 1;
                    while (i + run < ids.Length && ids[i + run] == ids[i]) run++;

                    DiceData dice = GameData.GetDice(ids[i]);
                    if (i > 0) sb.Append(", ");
                    sb.Append(dice != null && !string.IsNullOrEmpty(dice.name) ? dice.name : ids[i]);
                    if (run > 1) { sb.Append(" ×"); sb.Append(run); }
                    i += run;
                }
                return sb.ToString();
            }
        }

        private int FirstShownOrZero()
        {
            for (int i = 0; i < _shown.Length; i++)
                if (_shown[i]) return i;
            return 0;
        }

        private static void Focus(Selectable target)
        {
            if (target == null || !target.interactable || EventSystem.current == null) return;
            EventSystem.current.SetSelectedGameObject(target.gameObject);
        }
    }
}
