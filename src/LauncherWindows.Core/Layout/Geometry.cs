namespace LauncherWindows.Core.Layout;

/// <summary>Integer point in physical screen pixels.</summary>
public readonly record struct PointI(int X, int Y);

/// <summary>Integer size in physical pixels.</summary>
public readonly record struct SizeI(int Width, int Height);

/// <summary>Size in device-independent pixels (DIPs).</summary>
public readonly record struct SizeD(double Width, double Height)
{
    /// <summary>Converts to physical pixels, rounding up so content never gets clipped.</summary>
    public SizeI ToPixels(double rasterizationScale) =>
        new((int)Math.Ceiling(Width * rasterizationScale - 0.001), (int)Math.Ceiling(Height * rasterizationScale - 0.001));
}

/// <summary>Integer rectangle in physical screen pixels.</summary>
public readonly record struct RectI(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;

    public int Bottom => Y + Height;

    public PointI Center => new(X + (Width / 2), Y + (Height / 2));

    public SizeI Size => new(Width, Height);

    public bool Contains(PointI p) => p.X >= X && p.X < Right && p.Y >= Y && p.Y < Bottom;

    public static RectI From(PointI origin, SizeI size) => new(origin.X, origin.Y, size.Width, size.Height);
}
