#pragma warning disable CS0618
using System.IO;
using EchoPilot.Abstractions;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using WPF_MES.Shared;

namespace EchoPilot.Services.Audio;

/// <summary>
/// 麦克风捕获。
/// </summary>
public sealed class MicrophoneCapture : IAudioCapture
{
    private readonly int _deviceIndex;
    private WasapiCapture? _capture;
    private MemoryStream? _buffer;
    private int _sourceRate;
    private int _channels;
    private int _bits;
    private readonly object _sync = new();

    public CaptureSource Source => CaptureSource.Microphone;

    public event EventHandler<byte[]>? DataCaptured;

    public MicrophoneCapture(int deviceIndex = -1)
    {
        _deviceIndex = deviceIndex;
    }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        MMDevice? device = null;
        if (_deviceIndex >= 0)
        {
            var devices = new MMDeviceEnumerator().EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active);
            if (_deviceIndex < devices.Count) device = devices[_deviceIndex];
        }
        device ??= WasapiCapture.GetDefaultCaptureDevice();
        if (device is null)
            throw new InvalidOperationException("未找到可用的麦克风设备。");

        _capture = new WasapiCapture(device);
        var fmt = _capture.WaveFormat;
        _sourceRate = fmt.SampleRate;
        _channels = fmt.Channels;
        _bits = fmt.BitsPerSample;

        lock (_sync)
        {
            _buffer = new MemoryStream();
        }

        _capture.DataAvailable += OnDataAvailable;
        _capture.RecordingStopped += OnRecordingStopped;
        _capture.StartRecording();
        Logger.Info($"[Audio] 麦克风开始，格式 {_sourceRate}Hz/{_bits}bit/{_channels}ch, 设备={device.FriendlyName}");
        return Task.CompletedTask;
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 0) return;
        byte[] chunk = new byte[e.BytesRecorded];
        Buffer.BlockCopy(e.Buffer, 0, chunk, 0, e.BytesRecorded);

        byte[] pcm16k = PcmConverter.To16KMono(chunk, _sourceRate, _channels, _bits);
        if (pcm16k.Length == 0) return;

        lock (_sync)
        {
            _buffer?.Write(pcm16k, 0, pcm16k.Length);
        }
        DataCaptured?.Invoke(this, pcm16k);
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        if (e.Exception is not null)
            Logger.Error($"[Audio] 麦克风停止异常: {e.Exception.Message}");
    }

    public byte[] Stop()
    {
        if (_capture is null) return Array.Empty<byte>();
        try
        {
            _capture.StopRecording();
        }
        catch (Exception ex)
        {
            Logger.Warn($"[Audio] 麦克风 StopRecording: {ex.Message}");
        }
        _capture.DataAvailable -= OnDataAvailable;
        _capture.RecordingStopped -= OnRecordingStopped;
        _capture.Dispose();
        _capture = null;

        lock (_sync)
        {
            var data = _buffer?.ToArray() ?? Array.Empty<byte>();
            _buffer?.Dispose();
            _buffer = null;
            Logger.Info($"[Audio] 麦克风停止，采集 {data.Length / 2} 采样");
            return data;
        }
    }

    public void Dispose()
    {
        if (_capture is not null) Stop();
    }
}
