using System;
using Core;
using Cysharp.Text;
using DiceHero.Core.Events;
using DiceHero.GameSystem.Events;
using UnityEngine;

namespace DiceHero.GameSystem.Settings
{
    /// <summary>
    /// 설정창 로직. 값은 바꾸는 즉시 적용되고(슬라이더를 움직이면 바로 소리가 바뀜), 저장은 "나가기 / 종료 / 앱 종료" 때 한 번만 한다.
    /// 첫 접근 때 자동으로 불러오고, 씬이 열리기 전에 화면 / 배속을 적용한다 (따로 부팅 코드를 부를 필요 없음).
    ///
    ///   GameSettings.SetVolume(AudioChannel.Bgm, 0.5f);
    ///   GameSettings.SetResolution(2);  GameSettings.SetFullscreen(false);
    ///   GameSettings.SetGameSpeedIndex(3);
    ///   GameSettings.RequestClose();    // 저장 + SettingsCloseRequestedEvent
    ///
    /// 소리 재생 쪽은 VolumeChangedEvent를 받거나 AudioMixerApplier를 쓰고, AudioSource를 직접 쓰면 GetEffectiveVolume(채널)을 곱한다.
    /// </summary>
    public static class GameSettings
    {
        private static SettingsData _data;
        private static bool _dirty;

        private static SettingsData Data => _data ?? (_data = SettingsStore.Load());

        // ───────────────────────── 부팅 ─────────────────────────

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _data = null;
            _dirty = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            SettingsData d = Data;
            if (d.resolutionIndex == SettingsOptions.UnsetResolution)
            {
                d.resolutionIndex = LargestAvailableResolution();   // 첫 실행
                _dirty = true;
            }
            ApplyDisplay();
            GameSpeed.Set(SettingsOptions.GameSpeeds[d.gameSpeedIndex]);

            Application.quitting -= Save;   // 중복 등록 방지
            Application.quitting += Save;
        }

        // ───────────────────────── 소리 ─────────────────────────

        public static float GetVolume(AudioChannel channel)
        {
            switch (channel)
            {
                case AudioChannel.Master: return Data.master;
                case AudioChannel.Bgm: return Data.bgm;
                default: return Data.vfx;
            }
        }

        /// <summary>마스터를 곱한 실제 음량. AudioSource.volume에 직접 넣을 때 쓴다 (마스터 자신은 마스터 값 그대로).</summary>
        public static float GetEffectiveVolume(AudioChannel channel)
            => channel == AudioChannel.Master ? Data.master : Data.master * GetVolume(channel);

        public static void SetVolume(AudioChannel channel, float value)
        {
            value = Mathf.Clamp01(value);
            if (Mathf.Approximately(GetVolume(channel), value)) return;

            switch (channel)
            {
                case AudioChannel.Master: Data.master = value; break;
                case AudioChannel.Bgm: Data.bgm = value; break;
                default: Data.vfx = value; break;
            }
            _dirty = true;
            SystemEventBus.Publish(new VolumeChangedEvent(channel, value));
        }

        // ───────────────────────── 화면 ─────────────────────────

        public static int ResolutionIndex => Data.resolutionIndex;
        public static bool IsFullscreen => Data.fullscreen;
        public static int ResolutionCount => SettingsOptions.Resolutions.Length;

        /// <summary>
        /// 전체화면에서는 모니터 해상도를 그대로 쓰므로 해상도 단계가 적용되지 않는다 (UI는 단계 선택을 비활성화).
        /// 기준 화면(640x360)은 IntegerCanvasScaler가 정수 배율로 맞춘다.
        /// </summary>
        public static bool CanChangeResolution => !Data.fullscreen;

        public static Vector2Int GetResolution(int index) => SettingsOptions.Resolutions[index];

        /// <summary>그 단계가 이 모니터에 들어가는가 (모니터보다 큰 창은 만들지 않는다).</summary>
        public static bool IsResolutionAvailable(int index)
        {
            if ((uint)index >= (uint)SettingsOptions.Resolutions.Length) return false;
            Vector2Int r = SettingsOptions.Resolutions[index];
            return r.x <= Display.main.systemWidth && r.y <= Display.main.systemHeight;
        }

        public static bool SetResolution(int index)
        {
            if (!IsResolutionAvailable(index) || Data.resolutionIndex == index) return false;
            Data.resolutionIndex = index;
            _dirty = true;
            ApplyDisplay();
            PublishDisplay();
            return true;
        }

        public static void SetFullscreen(bool fullscreen)
        {
            if (Data.fullscreen == fullscreen) return;
            Data.fullscreen = fullscreen;
            _dirty = true;
            ApplyDisplay();
            PublishDisplay();
        }

        private static void ApplyDisplay()
        {
            if (Data.fullscreen)
            {
                // 테두리 없는 전체화면: 모니터 해상도 그대로
                Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
                return;
            }
            Vector2Int r = SettingsOptions.Resolutions[Data.resolutionIndex];
            Screen.SetResolution(r.x, r.y, FullScreenMode.Windowed);
        }

        private static void PublishDisplay()
        {
            Vector2Int r = SettingsOptions.Resolutions[Data.resolutionIndex];
            SystemEventBus.Publish(new DisplayChangedEvent(Data.resolutionIndex, r.x, r.y, Data.fullscreen));
        }

        private static int LargestAvailableResolution()
        {
            for (int i = SettingsOptions.Resolutions.Length - 1; i > 0; i--)
                if (IsResolutionAvailable(i)) return i;
            return 0;
        }

        // ───────────────────────── 일반 ─────────────────────────

        public static bool TutorialAutoSkip => Data.tutorialAutoSkip;

        public static void SetTutorialAutoSkip(bool value)
        {
            if (Data.tutorialAutoSkip == value) return;
            Data.tutorialAutoSkip = value;
            _dirty = true;
        }

        public static int GameSpeedIndex => Data.gameSpeedIndex;
        public static float GameSpeedMultiplier => SettingsOptions.GameSpeeds[Data.gameSpeedIndex];

        public static bool SetGameSpeedIndex(int index)
        {
            if ((uint)index >= (uint)SettingsOptions.GameSpeeds.Length) return false;
            if (Data.gameSpeedIndex == index) return true;

            Data.gameSpeedIndex = index;
            _dirty = true;
            float m = SettingsOptions.GameSpeeds[index];
            GameSpeed.Set(m);
            SystemEventBus.Publish(new GameSpeedChangedEvent(index, m));
            return true;
        }

        /// <summary>1 → 1.5 → 2 → 4 → 1 ... 배속 버튼 하나로 돌릴 때.</summary>
        public static int CycleGameSpeed()
        {
            int next = (Data.gameSpeedIndex + 1) % SettingsOptions.GameSpeeds.Length;
            SetGameSpeedIndex(next);
            return next;
        }

        public static void RequestTutorialReplay() => SystemEventBus.Publish(new TutorialReplayRequestedEvent());

        /// <summary>설정 나가기. 저장한 뒤 닫기 요청을 내보낸다.</summary>
        public static void RequestClose()
        {
            Save();
            SystemEventBus.Publish(new SettingsCloseRequestedEvent());
        }

        /// <summary>게임 종료. 설정을 저장하고 닫는다 (에디터에서는 플레이 중지).</summary>
        public static void QuitGame()
        {
            Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ───────────────────────── 저장 ─────────────────────────

        /// <summary>바뀐 게 있을 때만 저장한다.</summary>
        public static void Save()
        {
            if (!_dirty || _data == null) return;
            SettingsStore.Save(_data);
            _dirty = false;
        }
    }
}
