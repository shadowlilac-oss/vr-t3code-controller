using NAudio.CoreAudioApi;
using NAudio.Wave;
using VrT3Code.Domain.Models;
using VrT3Code.Domain.Ports;

namespace VrT3Code.Audio.Capture;

/// <summary>
/// Enumerates active Windows WASAPI microphones and captures 16kHz mono PCM16 frames
/// for T3 Code's integrated voice endpoints.
/// </summary>
public sealed class WasapiMicCapture : IMicrophoneCapture
{
    private readonly object _sync = new();
    private WasapiCapture? _capture;
    private string? _selectedDeviceId;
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

    public string? SelectedDeviceId
    {
        get
        {
            lock (_sync)
            {
                return _selectedDeviceId;
            }
        }
    }

    public IReadOnlyList<AudioInputDeviceInfo> ListInputDevices()
    {
        var result = new List<AudioInputDeviceInfo>
        {
            new(string.Empty, "Windows Default Microphone", IsDefault: true),
        };

        try
        {
            using var enumerator = new MMDeviceEnumerator();
            string? defaultId = null;
            try
            {
                using MMDevice def = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
                defaultId = def.ID;
            }
            catch
            {
                // No default capture device configured.
            }

            foreach (MMDevice dev in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            {
                using (dev)
                {
                    bool isDef = string.Equals(dev.ID, defaultId, StringComparison.Ordinal);
                    result.Add(new AudioInputDeviceInfo(dev.ID, dev.FriendlyName, isDef));
                }
            }
        }
        catch
        {
            // Audio subsystem unavailable on headless machine; default entry remains.
        }

        return result;
    }

    public void SelectDevice(string? deviceId)
    {
        bool restart;
        int rate;
        lock (_sync)
        {
            _selectedDeviceId = string.IsNullOrWhiteSpace(deviceId) ? null : deviceId.Trim();
            restart = _capture is not null;
            rate = _targetSampleRateHz;
        }

        if (restart)
        {
            Stop();
            Start(rate);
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
            using var enumerator = new MMDeviceEnumerator();
            MMDevice device = ResolveCaptureDevice(enumerator, _selectedDeviceId);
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

    private static MMDevice ResolveCaptureDevice(MMDeviceEnumerator enumerator, string? preferredId)
    {
        if (!string.IsNullOrWhiteSpace(preferredId))
        {
            try
            {
                MMDevice chosen = enumerator.GetDevice(preferredId);
                if (chosen.State == DeviceState.Active)
                {
                    return chosen;
                }

                chosen.Dispose();
            }
            catch
            {
                // Fall back to default communications device if saved mic was unplugged.
            }
        }

        return enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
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
