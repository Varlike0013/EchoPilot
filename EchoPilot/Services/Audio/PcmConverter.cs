namespace EchoPilot.Services.Audio;

/// <summary>
/// 把任意采样率的 16bit PCM 转换为 16kHz/16bit/mono，供 Whisper 使用。
/// 采用简单的线性插值抽取/插值，语音场景足够。
/// </summary>
public static class PcmConverter
{
    public const int TargetSampleRate = 16000;

    /// <summary>
    /// 将交错 PCM（16bit）按指定通道数取平均转成单声道，并重采样到 16kHz。
    /// </summary>
    public static byte[] To16KMono(byte[] input, int sourceSampleRate, int channels, int bitsPerSample = 16)
    {
        if (bitsPerSample != 16)
            throw new NotSupportedException($"仅支持 16bit PCM，当前 {bitsPerSample}bit");
        if (input.Length < 2) return Array.Empty<byte>();

        int bytesPerSample = 2;
        int totalFrames = input.Length / (bytesPerSample * Math.Max(1, channels));
        if (totalFrames == 0) return Array.Empty<byte>();

        // 1) 转单声道（平均各通道）
        var mono = new float[totalFrames];
        for (int i = 0; i < totalFrames; i++)
        {
            double sum = 0;
            for (int c = 0; c < channels; c++)
            {
                int idx = (i * channels + c) * bytesPerSample;
                short s = BitConverter.ToInt16(input, idx);
                sum += s;
            }
            mono[i] = (float)(sum / channels);
        }

        // 2) 重采样到 16kHz
        float[] resampled = Resample(mono, sourceSampleRate, TargetSampleRate);
        var output = new byte[resampled.Length * 2];
        for (int i = 0; i < resampled.Length; i++)
        {
            short v = (short)Math.Clamp(resampled[i], short.MinValue, short.MaxValue);
            BitConverter.GetBytes(v).CopyTo(output, i * 2);
        }
        return output;
    }

    private static float[] Resample(float[] input, int sourceRate, int targetRate)
    {
        if (sourceRate == targetRate) return input;
        double ratio = (double)targetRate / sourceRate;
        int outLength = Math.Max(1, (int)Math.Ceiling(input.Length * ratio));
        var output = new float[outLength];

        for (int i = 0; i < outLength; i++)
        {
            double srcPos = i / ratio;
            int i0 = (int)Math.Floor(srcPos);
            int i1 = Math.Min(i0 + 1, input.Length - 1);
            double frac = srcPos - i0;
            output[i] = (float)(input[i0] * (1 - frac) + input[i1] * frac);
        }
        return output;
    }
}
