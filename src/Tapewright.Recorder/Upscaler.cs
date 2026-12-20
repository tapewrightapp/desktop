using Microsoft.ML.OnnxRuntime;
using Tapewright.Core.Conversion;

namespace Tapewright.Recorder;

/// <summary>Upscales on any graphics card, with the model made by tools/build-ai-model.py.</summary>
/// <remarks>The model itself limits how far a pixel may move from a plain enlargement, so it cannot draw anything new.</remarks>
internal sealed class Upscaler : IUpscaler
{
    private readonly long[] _size, _largeSize;
    private readonly InferenceSession _session;
    private readonly RunOptions _options = new();

    public Upscaler(int width, int height)
    {
        (_size, _largeSize) = ([1, height, width, 3], [1, height * 2, width * 2, 3]);
        using var settings = new SessionOptions { EnableMemoryPattern = false, ExecutionMode = ExecutionMode.ORT_SEQUENTIAL };
        settings.AppendExecutionProvider_DML(0);
        settings.AddFreeDimensionOverrideByName("count", 1);
        settings.AddFreeDimensionOverrideByName("height", height);
        settings.AddFreeDimensionOverrideByName("width", width);
        _session = new InferenceSession(Model, settings);
    }

    /// <summary>Gets a value indicating whether this copy of Tapewright came with the upscaler.</summary>
    public static bool IsIncluded => File.Exists(Model) && File.Exists(Path.Combine(AppContext.BaseDirectory, "onnxruntime.dll"));

    private static string Model => Path.Combine(AppContext.BaseDirectory, "upscaler.onnx");

    public void Upscale(byte[] picture, byte[] larger)
    {
        using OrtValue from = OrtValue.CreateTensorValueFromMemory(picture, _size);
        using OrtValue to = OrtValue.CreateTensorValueFromMemory(larger, _largeSize);
        _session.Run(_options, ["picture"], [from], ["better"], [to]);
    }

    public void Dispose()
    {
        _session.Dispose();
        _options.Dispose();
    }
}
