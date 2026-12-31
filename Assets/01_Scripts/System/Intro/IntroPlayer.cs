using System;
using System.Collections.Generic;
using System.Threading;
using Core;
using Cysharp.Text;
using Cysharp.Threading.Tasks;
using Data;
using DiceHero.Core.Events;
using DiceHero.UI.Events;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.GameSystem.Intro
{
    public enum IntroTextMode : byte { Replace = 0, Append = 1 }

    /// <summary>
    /// 인트로 / 엔딩 재생기. 글은 Story 시트(GameData.GetStories(type))에서, 배경은 StoryVisualSet에서 가져와 자동 재생한다.
    /// - 글은 한 글자씩 자동 출력 → 잠시 머묾 → 다음 줄 / 다음 장면으로 자동 진행
    /// - 모든 시간은 unscaledTime 기준 → 게임 배속 / timeScale과 무관하게 1배속
    /// - 스킵 버튼을 누르면 즉시 종료 (StoryVisualSet.allowSkip이 꺼져 있으면 버튼이 숨겨진다)
    /// - 배경은 이미지 2장을 교차 페이드, 글은 TMP maxVisibleCharacters로 공개 (글자마다 문자열 생성 없음)
    ///
    /// 화면 배치(배경 Image 2장, 글, 스킵 버튼)는 UI 담당이 만들고 여기서는 연결만 한다.
    /// </summary>
    public sealed class IntroPlayer : MonoBehaviour
    {
        private const string SeenKey = "dicehero.introSeen";
        private const float SkipCoverSeconds = 0.2f;   // 스킵했을 때 검은 화면으로 바뀌는 시간

        [Header("루트 (평소엔 꺼 둔다)")]
        [SerializeField] private GameObject _root;
        [SerializeField] private CanvasGroup _rootGroup;

        [Header("배경 (같은 위치·크기의 Image 2장, 아래 → 위 순서)")]
        [SerializeField] private Image _backgroundA;
        [SerializeField] private Image _backgroundB;

        [Header("글 / 버튼")]
        [SerializeField] private TMP_Text _text;
        [SerializeField] private Button _skipButton;

        private Image _front;   // 지금 보이는 배경
        private Image _back;    // 다음 배경이 올라올 쪽
        private CancellationTokenSource _skipCts;
        private bool _playing;

        public bool IsPlaying => _playing;

        /// <summary>끝까지 봤거나 스킵했을 때 (skipped). 이벤트 버스 IntroFinishedEvent와 같은 시점.</summary>
        public event Action<bool> Finished;

        // ───────────────────────── "한 번 본 적 있음" 기록 (선택 사용) ─────────────────────────

        public static bool HasSeen => PlayerPrefs.GetInt(SeenKey, 0) == 1;

        public static void ClearSeen()
        {
            PlayerPrefs.DeleteKey(SeenKey);
            PlayerPrefs.Save();
        }

        public static void MarkSeen()
        {
            PlayerPrefs.SetInt(SeenKey, 1);
            PlayerPrefs.Save();
        }

        // ───────────────────────── 생명 주기 ─────────────────────────

        private void Awake()
        {
            if (_root == null || _rootGroup == null || _backgroundA == null || _backgroundB == null || _text == null)
            {
                Utils.LogError("[Intro] 루트 / CanvasGroup / 배경 2장 / 글 텍스트를 모두 연결해 주세요.");
                enabled = false;
                return;
            }
            _root.SetActive(false);
        }

        private void OnEnable()
        {
            if (_skipButton != null) _skipButton.onClick.AddListener(Skip);
        }

        private void OnDisable()
        {
            if (_skipButton != null) _skipButton.onClick.RemoveListener(Skip);
        }

        private void OnDestroy()
        {
            _skipCts?.Dispose();
            _skipCts = null;
        }

        /// <summary>인트로 즉시 종료 (스킵 버튼이 부른다). 재생 중이 아니면 무시.</summary>
        public void Skip()
        {
            if (_skipCts != null && !_skipCts.IsCancellationRequested) _skipCts.Cancel();
        }

        // ───────────────────────── 재생 ─────────────────────────

        /// <summary>
        /// 스토리 시트의 type 줄들(order 순)을 자동 재생한다. 끝까지 보면 true, 스킵하면 false.
        /// 줄이 없으면 바로 true. visuals가 null이면 배경 없이 기본 속도로 재생.
        /// ct는 호출한 쪽(오브젝트 파괴 등) 취소용이며 스킵과는 구분된다 (ct 취소는 예외로 전달).
        /// keepCovered를 켜면 끝나도 화면을 치우지 않고 검은 바탕만 남긴다 (다음 씬이 열릴 때까지 뒤 화면을 가릴 때). 치우려면 Hide().
        /// </summary>
        public async UniTask<bool> PlayAsync(StoryType type, StoryVisualSet visuals, CancellationToken ct = default, bool keepCovered = false)
        {
            if (!enabled || _playing) return false;

            if (!GameData.IsReady)
            {
                Utils.LogWarning("[Intro] GameData가 준비되지 않아 건너뜁니다.");
                return true;
            }

            List<StoryData> rows = GameData.GetStories(type);
            if (rows.Count == 0) return true;

            bool tempSet = visuals == null;
            if (tempSet) visuals = ScriptableObject.CreateInstance<StoryVisualSet>();
            visuals.WarnUnknownIds(rows);
            float endFadeSeconds = visuals.endFadeSeconds;

            _playing = true;
            _skipCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            CancellationToken token = _skipCts.Token;
            bool completed = true;
            bool hostCancelled = false;

            Prepare(visuals);
            try
            {
                await RunAsync(rows, visuals, keepCovered, token);
            }
            catch (OperationCanceledException)
            {
                if (ct.IsCancellationRequested) hostCancelled = true;
                else completed = false;   // 스킵
            }
            finally
            {
                _playing = false;
                var cts = _skipCts;
                _skipCts = null;
                cts?.Dispose();
                if (tempSet) Destroy(visuals);
            }

            if (hostCancelled) throw new OperationCanceledException(ct);

            if (keepCovered) await CoverAsync(completed ? endFadeSeconds : SkipCoverSeconds, ct);
            else if (this != null) Hide();

            Finished?.Invoke(!completed);
            UIEventBus.Publish(new IntroFinishedEvent(type, !completed));
            return completed;
        }

        /// <summary>인트로 화면을 치운다. keepCovered로 남겨 둔 검은 바탕을 없앨 때도 쓴다.</summary>
        public void Hide()
        {
            _root.SetActive(false);
            _text.text = string.Empty;
        }

        // 글과 그림을 서서히 지워 루트의 검은 바탕만 남긴다 (시작 페이드 도중에 스킵했으면 루트도 마저 채운다)
        private async UniTask CoverAsync(float seconds, CancellationToken ct)
        {
            if (_skipButton != null) _skipButton.gameObject.SetActive(false);

            float group = _rootGroup.alpha, text = _text.alpha;
            float a = _backgroundA.color.a, b = _backgroundB.color.a;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float k = t / seconds;
                _rootGroup.alpha = Mathf.Lerp(group, 1f, k);
                _text.alpha = Mathf.Lerp(text, 0f, k);
                _backgroundA.color = new Color(1f, 1f, 1f, Mathf.Lerp(a, 0f, k));
                _backgroundB.color = new Color(1f, 1f, 1f, Mathf.Lerp(b, 0f, k));
                await UniTask.Yield(PlayerLoopTiming.Update, ct);
            }

            _rootGroup.alpha = 1f;
            ResetImage(_backgroundA);
            ResetImage(_backgroundB);
            _text.text = string.Empty;
            _text.alpha = text;   // 다음 재생을 위해 되돌린다
        }

        private void Prepare(StoryVisualSet visuals)
        {
            _front = _backgroundA;
            _back = _backgroundB;
            ResetImage(_backgroundA);
            ResetImage(_backgroundB);

            _text.text = string.Empty;
            _text.maxVisibleCharacters = 0;

            _rootGroup.alpha = 0f;
            _root.SetActive(true);

            if (_skipButton != null) _skipButton.gameObject.SetActive(visuals.allowSkip);
        }

        private static void ResetImage(Image img)
        {
            img.sprite = null;
            img.color = new Color(1f, 1f, 1f, 0f);
        }

        private async UniTask RunAsync(List<StoryData> rows, StoryVisualSet visuals, bool keepCovered, CancellationToken ct)
        {
            await FadeGroup(_rootGroup, 0f, 1f, visuals.startFadeSeconds, ct);

            for (int i = 0; i < rows.Count; i++)
            {
                StoryData row = rows[i];
                visuals.TryGet(row.id, out StoryVisualEntry entry);   // 없으면 null → 이전 배경 유지, 기본 속도

                if (entry != null && entry.background != null && entry.background != _front.sprite)
                    await CrossFadeBackground(entry.background, entry.backgroundFadeSeconds, ct);

                if (string.IsNullOrEmpty(row.text)) continue;

                var mode = entry != null && entry.appendToPrevious ? IntroTextMode.Append : IntroTextMode.Replace;
                await TypeLine(row.text, mode, visuals.GetCharsPerSecond(entry), ct);
                await Wait(visuals.GetHold(entry), ct);
            }

            await Wait(visuals.endHoldSeconds, ct);
            if (!keepCovered) await FadeGroup(_rootGroup, 1f, 0f, visuals.endFadeSeconds, ct);   // 남겨 둘 때는 CoverAsync가 검은 화면으로 마무리
        }

        // ───────────────────────── 글 ─────────────────────────

        private async UniTask TypeLine(string line, IntroTextMode mode, float cps, CancellationToken ct)
        {
            int start = 0;
            if (mode == IntroTextMode.Append && _text.text.Length > 0)
            {
                start = _text.textInfo.characterCount;   // 앞 줄은 이미 전부 보이는 상태
                _text.text = ZString.Concat(_text.text, "\n", line);
            }
            else
            {
                _text.text = line;
            }

            _text.maxVisibleCharacters = start;
            _text.ForceMeshUpdate();
            int total = _text.textInfo.characterCount;

            float shown = start;
            while (shown < total)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, ct);
                shown += cps * Time.unscaledDeltaTime;   // 배속 / timeScale 무관
                int visible = Mathf.Min(total, (int)shown);
                if (visible != _text.maxVisibleCharacters) _text.maxVisibleCharacters = visible;
            }
            _text.maxVisibleCharacters = total;
        }

        private static UniTask Wait(float seconds, CancellationToken ct)
        {
            if (seconds <= 0f) return UniTask.CompletedTask;
            return UniTask.Delay(TimeSpan.FromSeconds(seconds), DelayType.UnscaledDeltaTime, cancellationToken: ct);
        }

        // ───────────────────────── 배경 / 페이드 ─────────────────────────

        private async UniTask CrossFadeBackground(Sprite next, float seconds, CancellationToken ct)
        {
            _back.sprite = next;
            _back.color = new Color(1f, 1f, 1f, 0f);
            _back.transform.SetAsLastSibling();   // 새 배경이 위에서 서서히 올라온다

            Image oldFront = _front;
            Image newFront = _back;

            if (seconds <= 0f)
            {
                newFront.color = Color.white;
                oldFront.color = new Color(1f, 1f, 1f, 0f);
            }
            else
            {
                for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
                {
                    newFront.color = new Color(1f, 1f, 1f, t / seconds);
                    await UniTask.Yield(PlayerLoopTiming.Update, ct);
                }
                newFront.color = Color.white;
                oldFront.color = new Color(1f, 1f, 1f, 0f);
            }

            _front = newFront;
            _back = oldFront;
        }

        private static async UniTask FadeGroup(CanvasGroup group, float from, float to, float seconds, CancellationToken ct)
        {
            if (seconds <= 0f) { group.alpha = to; return; }

            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                group.alpha = Mathf.Lerp(from, to, t / seconds);
                await UniTask.Yield(PlayerLoopTiming.Update, ct);
            }
            group.alpha = to;
        }
    }
}
