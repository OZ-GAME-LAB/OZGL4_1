using DiceHero.Core.Events;
using DiceHero.GameSystem.Settings;

namespace DiceHero.GameSystem.Events
{
    public readonly struct VolumeChangedEvent : ISystemEvent
    {
        public readonly AudioChannel Channel;
        public readonly float Value;   // 0~1
        public VolumeChangedEvent(AudioChannel channel, float value) { Channel = channel; Value = value; }
    }

    /// <summary>해상도 단계나 화면 모드가 바뀌었다.</summary>
    public readonly struct DisplayChangedEvent : ISystemEvent
    {
        public readonly int ResolutionIndex;
        public readonly int Width;
        public readonly int Height;
        public readonly bool Fullscreen;
        public DisplayChangedEvent(int resolutionIndex, int width, int height, bool fullscreen)
        { ResolutionIndex = resolutionIndex; Width = width; Height = height; Fullscreen = fullscreen; }
    }

    public readonly struct GameSpeedChangedEvent : ISystemEvent
    {
        public readonly int Index;
        public readonly float Multiplier;
        public GameSpeedChangedEvent(int index, float multiplier) { Index = index; Multiplier = multiplier; }
    }

    /// <summary>"튜토리얼 다시보기". 튜토리얼 시스템이 받아서 시작한다.</summary>
    public readonly struct TutorialReplayRequestedEvent : ISystemEvent { }

    /// <summary>"설정 나가기". 설정은 이미 저장된 상태다. 화면 담당이 설정창을 닫는다.</summary>
    public readonly struct SettingsCloseRequestedEvent : ISystemEvent { }
}
