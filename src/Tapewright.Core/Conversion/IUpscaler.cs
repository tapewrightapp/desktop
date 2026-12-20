namespace Tapewright.Core.Conversion;

/// <summary>Makes pictures twice as wide and high.</summary>
public interface IUpscaler : IDisposable
{
    /// <param name="picture">One picture, three bytes a pixel in RGB order.</param>
    /// <param name="larger">Receives the larger one, four times as many bytes.</param>
    void Upscale(byte[] picture, byte[] larger);
}
