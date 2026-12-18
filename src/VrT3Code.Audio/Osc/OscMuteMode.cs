namespace VrT3Code.Audio.Osc;

public enum VrcOscMuteMode
{
    Off = 0,
    AutoMuteWhileRecording = 1,
    RequireAlreadyMuted = 2,
}

public sealed record VrcOscConfig(
    VrcOscMuteMode Mode = VrcOscMuteMode.AutoMuteWhileRecording,
    string Host = "127.0.0.1",
    int SendPort = 9000,
    int ListenPort = 9001);
