namespace Tapewright.App.Demo;

/// <summary>One picture and its measurements, as the real recorder will deliver them.</summary>
internal sealed class DemoFrame
{
    public const int Width = 720, Height = 480;
    public const int ScopeWidth = 180, ScopeHeight = 100;
    public const int GlowWidth = 16, GlowHeight = 12;

    public byte[] Picture { get; } = new byte[Width * Height * 4];

    public byte[] Scope { get; } = new byte[ScopeWidth * ScopeHeight * 4];

    public byte[] Glow { get; } = new byte[GlowWidth * GlowHeight * 4];

    public double Left { get; set; }

    public double Right { get; set; }
}
