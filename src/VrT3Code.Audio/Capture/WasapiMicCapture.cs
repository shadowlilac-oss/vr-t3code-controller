using NAudio.CoreAudioApi;
using NAudio.Wave;
using VrT3Code.Domain.Ports;

namespace VrT3Code.Audio.Capture;

/// <summary>
/// Captures default Windows communication/headset microphone audio via WASAPI
/// and emits 16kHz mono PCM16 frames suitable for T3 Code's /ws/voice stream.
/// </summary>
public sealed class WasapiMicCapture : IMicrophoneCapture
{
    private readonly object _sync = new();
    private WasapiCapture? _capture;
    private int _targetSampleRateHz = 16000;

    public event Action<ReadOnlyMemory<byte>>? Pcm16ChunkCaptured;

    public event Action<float>? InputLevelChanged;

    public bool IsCapturing
    {
        get
        {
            lock (_sync)
            {
                return _capture is not null;
            }
        }
    }

    public void Start(int targetSampleRateHz = 16000)
    {
        lock (_sync)
        {
            if (_capture is not null)
            {
                return;
            }

            _targetSampleRateHz = targetSampleRateHz;
            var enumerator = new MMDeviceEnumerator();
            MMDevice device = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
            var capture = new WasapiCapture(device, useEventSync: true, audioBufferMillisecondsLength: 40);
            capture.DataAvailable += OnDataAvailable;
            capture.RecordingStopped += OnRecordingStopped;
            _capture = capture;
            capture.StartRecording();
        }
    }

    public void Stop()
    {
        WasapiCapture? toStop;
        lock (_sync)
        {
            toStop = _capture;
            _capture = null;
        }

        if (toStop is not null)
        {
            toStop.DataAvailable -= OnDataAvailable;
            toStop.RecordingStopped -= OnRecordingStopped;
            try
            {
                toStop.StopRecording();
            }
            catch
            {
                // Ignore stop errors if device was unplugged.
            }

            toStop.Dispose();
        }
    }

    public void Dispose()
    {
        Stop();
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0 || sender is not WasapiCapture capture)
        {
            return;
        }

        WaveFormat fmt = capture.WaveFormat;
        ReadOnlySpan<byte> raw = e.Buffer.AsSpan(0, e.BytesRecorded);

        byte[] pcm16;
        float level;
        if (fmt.Encoding == WaveFormatEncoding.IeeeFloat)
        {
            pcm16 = Pcm16Resampler.ConvertFloat32ToMonoPcm16(raw, fmt.SampleRate, fmt.Channels, _targetSampleRateHz, out level);
        }
        else if (fmt.Encoding == WaveFormatEncoding.Pcm && fmt.BitsPerSample == 16)
        {
            pcm16 = Pcm16Resampler.ConvertInt16ToMonoPcm16(raw, fmt.SampleRate, fmt.Channels, _targetSampleRateHz, out level);
        }
        else
        {
            return;
        }

        InputLevelChanged?.Invoke(level);
        if (pcm16.Length > 0)
        {
            Pcm16ChunkCaptured?.Invoke(pcm16);
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        InputLevelChanged?.Invoke(0f);
    }
}
