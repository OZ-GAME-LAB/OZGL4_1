using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Core;
using Cysharp.Text;
using Cysharp.Threading.Tasks;
using DiceHero.Core.Events;
using DiceHero.UI.Events;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DiceHero.GameSystem.Intro
{
    /// <summary>
    /// 인트로 재생기. IntroData(배경 + 글 목록)를 순서대로 자동 재생한다.
    /// - 글은 한 글자씩 자동 출력 → 잠시 머묾 → 다음 줄 / 다음 장면으로 자동 진행
    /// - 모든 시간은 unscaledTime 기준 → 게임 배속 / timeScale과 무관하게 1배속
    /// - 스킵 버튼을 누르면 즉시 종료 (IntroData.allowSkip가 꺼져 있으면 버튼이 숨겨진다)
    /// - 배경은 이미지 2장을 교차 페이드, 글은 TMP maxVisibleCharacters로 공개 (글자마다 문자열 생성 없음)
    /// </summary>
    public sealed class IntroPlayer : MonoBehaviour
    {
        private const string SeenKey = "dicehero.introSeen";

        private struct StoryEntry
        {
            public string Id;
            public string Type;
            public int Order;
            public string Text;
        }

        [Header("루트 (평소엔 꺼 둔다)")]
        [SerializeField] private GameObject _root;
        [SerializeField] private CanvasGroup _rootGroup;

        [Header("배경 (같은 위치·크기의 Image 2장, 아래 → 위 순서)")]
        [SerializeField] private Image _backgroundA;
        [SerializeField] private Image _backgroundB;

        [Header("글 / 버튼")]
        [SerializeField] private TMP_Text _text;
        [SerializeField] private Button _skipButton;

        [Header("스토리 테이블 (비워 두면 로드된 ScriptableObject에서 자동 탐색)")]
        [SerializeField] private ScriptableObject _storyTable;

        private readonly List<string> _activeLines = new List<string>(16);
        private readonly List<StoryEntry> _storyEntries = new List<StoryEntry>(32);

        private Image _front;
        private Image _back;
        private CancellationTokenSource _skipCts;
        private bool _playing;

        public bool IsPlaying => _playing;

        /// <summary>끝까지 봤거나 스킵했을 때 (skipped). 이벤트 버스 IntroFinishedEvent와 같은 시점.</summary>
        public event Action<bool> Finished;

        public static bool HasSeen => PlayerPrefs.GetInt(SeenKey, 0) == 1;

        public static void MarkSeen()
        {
            PlayerPrefs.SetInt(SeenKey, 1);
            PlayerPrefs.Save();
        }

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

        /// <summary>
        /// 인트로 재생. 끝까지 보면 true, 스킵하면 false. 장면이 없으면 바로 true.
        /// ct는 호출한 쪽(예: 오브젝트 파괴) 취소용이며 스킵과는 구분된다 (ct 취소는 예외로 전달).
        /// </summary>
        public async UniTask<bool> PlayAsync(IntroData data, CancellationToken ct = default)
        {
            if (!enabled || _playing) return false;
            if (data == null || data.SlideCount == 0) return true;

            _playing = true;
            _skipCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            CancellationToken token = _skipCts.Token;
            bool completed = true;
            bool hostCancelled = false;

            Prepare(data);
            try
            {
                await RunAsync(data, token);
            }
            catch (OperationCanceledException)
            {
                if (ct.IsCancellationRequested) hostCancelled = true;
                else completed = false;
            }
            finally
            {
                _playing = false;
                var cts = _skipCts;
                _skipCts = null;
                cts?.Dispose();
            }

            if (hostCancelled) throw new OperationCanceledException(ct);

            if (this != null)
            {
                _root.SetActive(false);
                _text.text = string.Empty;
            }

            Finished?.Invoke(!completed);
            UIEventBus.Publish(new IntroFinishedEvent(!completed));
            return completed;
        }

        private void Prepare(IntroData data)
        {
            _front = _backgroundA;
            _back = _backgroundB;
            ResetImage(_backgroundA);
            ResetImage(_backgroundB);

            _text.text = string.Empty;
            _text.maxVisibleCharacters = 0;

            _rootGroup.alpha = 0f;
            _root.SetActive(true);

            if (_skipButton != null) _skipButton.gameObject.SetActive(data.allowSkip);
        }

        private static void ResetImage(Image img)
        {
            img.sprite = null;
            img.color = new Color(1f, 1f, 1f, 0f);
        }

        private async UniTask RunAsync(IntroData data, CancellationToken ct)
        {
            await FadeGroup(_rootGroup, 0f, 1f, data.startFadeSeconds, ct);

            for (int i = 0; i < data.slides.Length; i++)
            {
                IntroSlide slide = data.slides[i];
                if (slide == null) continue;
                await PlaySlide(data, slide, ct);
            }

            await FadeGroup(_rootGroup, 1f, 0f, data.endFadeSeconds, ct);
        }

        private async UniTask PlaySlide(IntroData data, IntroSlide slide, CancellationToken ct)
        {
            if (slide.background != null && slide.background != _front.sprite)
                await CrossFadeBackground(slide.background, slide.backgroundFadeSeconds, ct);

            BuildSlideLines(slide);
            bool hasLines = _activeLines.Count > 0;
            if (!hasLines)
            {
                await Wait(data.GetSlideHold(slide), ct);
                return;
            }

            if (slide.textMode == IntroTextMode.Replace || _text.text.Length == 0)
            {
                _text.text = string.Empty;
                _text.maxVisibleCharacters = 0;
            }

            float cps = data.GetCharsPerSecond(slide);
            float lineHold = data.GetLineHold(slide);

            for (int i = 0; i < _activeLines.Count; i++)
            {
                string line = _activeLines[i];
                if (string.IsNullOrEmpty(line)) continue;
                await TypeLine(line, slide.textMode, cps, ct);
                await Wait(lineHold, ct);
            }

            await Wait(data.GetSlideHold(slide), ct);
        }

        // ───────────────────────── 스토리 테이블 연동 ─────────────────────────

        private void BuildSlideLines(IntroSlide slide)
        {
            _activeLines.Clear();

            if (slide.useStoryTable && TryPopulateFromStoryTable(slide))
            {
                return;
            }

            if (slide.lines != null)
            {
                for (int i = 0; i < slide.lines.Length; i++)
                {
                    if (!string.IsNullOrEmpty(slide.lines[i]))
                        _activeLines.Add(slide.lines[i]);
                }
            }
        }

        private bool TryPopulateFromStoryTable(IntroSlide slide)
        {
            ScriptableObject table = ResolveStoryTable();
            if (table == null) return false;

            _storyEntries.Clear();
            ExtractEntriesFromObject(table, _storyEntries);
            if (_storyEntries.Count == 0) return false;

            bool filterType = !string.IsNullOrEmpty(slide.storyType);
            bool filterPrefix = !string.IsNullOrEmpty(slide.storyIdPrefix);

            int matchedCount = 0;
            for (int i = 0; i < _storyEntries.Count; i++)
            {
                StoryEntry entry = _storyEntries[i];
                if (string.IsNullOrEmpty(entry.Text)) continue;
                if (filterType && !string.Equals(entry.Type, slide.storyType, StringComparison.OrdinalIgnoreCase)) continue;
                if (filterPrefix && (string.IsNullOrEmpty(entry.Id) || !entry.Id.StartsWith(slide.storyIdPrefix, StringComparison.Ordinal))) continue;

                _storyEntries[matchedCount++] = entry;
            }

            if (matchedCount == 0) return false;

            for (int i = 1; i < matchedCount; i++)
            {
                StoryEntry key = _storyEntries[i];
                int j = i - 1;
                while (j >= 0 && _storyEntries[j].Order > key.Order)
                {
                    _storyEntries[j + 1] = _storyEntries[j];
                    j--;
                }
                _storyEntries[j + 1] = key;
            }

            for (int i = 0; i < matchedCount; i++)
            {
                _activeLines.Add(_storyEntries[i].Text);
            }

            return _activeLines.Count > 0;
        }

        private ScriptableObject ResolveStoryTable()
        {
            if (_storyTable != null) return _storyTable;

            ScriptableObject[] loadedObjects = Resources.FindObjectsOfTypeAll<ScriptableObject>();
            for (int i = 0; i < loadedObjects.Length; i++)
            {
                ScriptableObject obj = loadedObjects[i];
                if (obj == null) continue;
                if (string.Equals(obj.GetType().Name, "DT_Story", StringComparison.Ordinal))
                {
                    _storyTable = obj;
                    return _storyTable;
                }
            }

            return null;
        }

        private static void ExtractEntriesFromObject(object target, List<StoryEntry> output)
        {
            if (target == null) return;

            if (!(target is string) && target is IEnumerable enumerable)
            {
                foreach (object item in enumerable)
                {
                    if (item == null) continue;
                    if (TryReadStoryRow(item, out StoryEntry entry))
                    {
                        output.Add(entry);
                    }
                }
                return;
            }

            Type type = target.GetType();
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

            FieldInfo[] fields = type.GetFields(flags);
            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo field = fields[i];
                if (field.FieldType == typeof(string)) continue;
                if (typeof(IEnumerable).IsAssignableFrom(field.FieldType))
                {
                    if (field.GetValue(target) is IEnumerable list)
                    {
                        foreach (object item in list)
                        {
                            if (item != null && TryReadStoryRow(item, out StoryEntry entry))
                                output.Add(entry);
                        }
                    }
                }
            }

            PropertyInfo[] props = type.GetProperties(flags);
            for (int i = 0; i < props.Length; i++)
            {
                PropertyInfo prop = props[i];
                if (!prop.CanRead || prop.PropertyType == typeof(string) || prop.GetIndexParameters().Length > 0) continue;
                if (typeof(IEnumerable).IsAssignableFrom(prop.PropertyType))
                {
                    if (prop.GetValue(target) is IEnumerable list)
                    {
                        foreach (object item in list)
                        {
                            if (item != null && TryReadStoryRow(item, out StoryEntry entry))
                                output.Add(entry);
                        }
                    }
                }
            }
        }

        private static bool TryReadStoryRow(object row, out StoryEntry entry)
        {
            entry = default;
            if (row == null) return false;

            Type t = row.GetType();
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.IgnoreCase;

            string id = ReadStringMember(row, t, flags, "Id", "ID", "Key");
            string type = ReadStringMember(row, t, flags, "Type", "Category", "Kind");
            string text = ReadStringMember(row, t, flags, "Text", "Dialogue", "Line", "Content", "Message");
            int order = ReadIntMember(row, t, flags, "Order", "Index", "Seq", "Sequence");

            if (text == null && id == null && type == null) return false;

            entry = new StoryEntry
            {
                Id = id ?? string.Empty,
                Type = type ?? string.Empty,
                Order = order,
                Text = text ?? string.Empty
            };
            return true;
        }

        private static string ReadStringMember(object obj, Type t, BindingFlags flags, params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                FieldInfo f = t.GetField(names[i], flags);
                if (f != null && f.FieldType == typeof(string))
                    return f.GetValue(obj) as string;

                PropertyInfo p = t.GetProperty(names[i], flags);
                if (p != null && p.CanRead && p.PropertyType == typeof(string))
                    return p.GetValue(obj) as string;
            }
            return null;
        }

        private static int ReadIntMember(object obj, Type t, BindingFlags flags, params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                FieldInfo f = t.GetField(names[i], flags);
                if (f != null && f.FieldType == typeof(int))
                    return (int)f.GetValue(obj);

                PropertyInfo p = t.GetProperty(names[i], flags);
                if (p != null && p.CanRead && p.PropertyType == typeof(int))
                    return (int)p.GetValue(obj);
            }
            return 0;
        }

        // ───────────────────────── 글 ─────────────────────────

        private async UniTask TypeLine(string line, IntroTextMode mode, float cps, CancellationToken ct)
        {
            int start = 0;
            if (mode == IntroTextMode.Append && _text.text.Length > 0)
            {
                start = _text.textInfo.characterCount;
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
                shown += cps * Time.unscaledDeltaTime;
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
            _back.transform.SetAsLastSibling();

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