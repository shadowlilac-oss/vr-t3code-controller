using VrT3Code.Domain.Models;

namespace VrT3Code.Domain.Ports;

public interface IMicrophoneCapture : IDisposable
{
    event Action<ReadOnlyMemory<byte>>? Pcm16ChunkCaptured;

    event Action<float>? InputLevelChanged;

    bool IsCapturing { get; }

    string? SelectedDeviceId { get; }

    IReadOnlyList<AudioInputDeviceInfo> ListInputDevices();

    void SelectDevice(string? deviceId);

    void Start(int targetSampleRateHz = 16000);

    void Stop();
}
