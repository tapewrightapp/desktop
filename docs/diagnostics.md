# What Tapewright measures

The Record screen shows a plain summary. Its **Diagnostics** view shows everything below. All of it
is also meant to be saved beside the recording, so a problem can be investigated later.

| Measurement | Where it comes from |
|---|---|
| Frames received | The recorder |
| Missing frames, longest gap | Gaps in the card's frame times |
| Repeated frames | Comparing each frame with the one before |
| Average rate, typical and worst jitter | The card's frame times |
| Sound offset, clock drift | Sound samples received against frame times |
| Gaps in sound | Sound timestamps and sample counts |
| Peak level, clipping | FFmpeg `astats` |
| Signal lock, lines | Windows' `IAMAnalogVideoDecoder` |
| Field order | FFmpeg `idet` |
| Brightness range | FFmpeg `signalstats` (`YMIN` to `YMAX`) |
| Speckle, repeated lines | FFmpeg `signalstats` (`TOUT`, `VREP`) |
| Write speed, frames waiting, file size | The recorder |

## Notes

- VirtualDub's information panel is the starting point. Its "VT adjust" and "resample" values describe
  corrections it makes to the timing. Tapewright does not correct timing while recording, so it
  reports the drift instead.
- `IAMDroppedFrames` is Windows' standard dropped-frame counter. The GV-USB2 driver does not offer
  it, so frame times are the only evidence of loss. Other cards may offer both.
- The [GV-USB2](cards/gv-usb2.md) driver does answer signal lock and line count. Whether lock
  changes usefully during tape damage has not been tested.
- The recording always has priority. Measurements may skip frames when the computer is busy, except
  for missing frames and sound gaps, which must cover every frame.
