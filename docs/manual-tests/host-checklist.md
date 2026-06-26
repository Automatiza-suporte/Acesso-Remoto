# Host manual test checklist

OS-bound parts that unit tests cannot cover. Run on a real Windows machine.

## Screen capture (GdiScreenCapturer)
- [ ] A throwaway console/test harness constructs `GdiScreenCapturer`, calls `CaptureTiles(256)`,
      and saves a few tiles via `JpegEncoder.Encode` to disk. The saved tiles match the screen.
- [ ] After changing the primary monitor resolution, the next `CaptureTiles` reflects the new size
      (no crash, `ScreenSize` updates).

## Input injection (InputInjector)
- [ ] Mouse move places the cursor at the matching screen location.
- [ ] Left/right/middle click, drag (button held while moving), and wheel scroll all work.
- [ ] Keyboard: typing letters, and modifier combos (Ctrl+C, Alt+Tab, Shift) work.
