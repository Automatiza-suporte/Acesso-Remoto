using RemoteAccess.Common;

namespace RemoteAccess.Host.Capture;

/// <summary>A captured screen tile: its position/size and raw 32bpp BGRA pixels (row-major).</summary>
public sealed record CapturedTile(PixelRect Region, byte[] Bgra);
