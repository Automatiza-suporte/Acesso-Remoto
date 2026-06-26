namespace RemoteAccess.Common;

/// <summary>OS-independent rectangle in pixels. Used for screen regions and tiles.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height);
