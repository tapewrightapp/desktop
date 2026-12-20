# 9. Upscaling without inventing anything

Status: accepted, 2026-12-19

## Decision

The upscaled copy shows what is on the tape, larger and cleaner, as a careful restoration would. **Tapewright
uses no generative AI.** An experimental feature could come later, but only if people ask for it and switch it on.

It uses `realesr-general-x4v3` from [Real-ESRGAN](https://github.com/xinntao/Real-ESRGAN) (BSD 3-Clause, 5 MB),
run by [ONNX Runtime](https://onnxruntime.ai) (MIT) through DirectML, which works with any recent graphics card.

## Keeping it faithful

A network like this is trained partly to make pictures look plausible, so it can invent texture. The model file
therefore ends with a limit: **no colour of any pixel may differ from a plain enlargement by more than 24 of 255
levels.** That is enough to remove noise and sharpen lines, but not to draw something new. We compared limits of
12, 24 and none on real frames. 12 and 24 looked nearly the same, with slightly cleaner lines at 24.

The regular copy and the master never go through it.

## Widescreen

A 4:3 picture fills a 16:9 screen only if it is stretched or cut. Stretching distorts it, so Tapewright can cut
it, losing a quarter of the height. This is off by default and changes only the upscaled copy.

## Alternatives

- **SeedVR2** and other diffusion models draw new detail. That is what this decision rules out.
- **Windows ML** is what Microsoft recommends for new apps, and **ncnn** runs on Vulkan. Neither has been tried.

## Details

- It takes about as long as the tape on an RTX 2080 Ti, so it comes last, when every other file is finished.
- It waits while a tape is being recorded.
- It gets the same timing check as the other copies. If it fails, the other files are kept.
- `tools/get-upscaler.ps1` fetches the parts, checks them, and builds the model file without running anything
  inside the downloaded weights.
