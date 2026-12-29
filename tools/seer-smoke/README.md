# Nameless Seer smoke tests

Run the recognition, price-label and visibility checks against the production C# sources on Windows or Linux with the .NET 10 SDK, Python 3 and Pillow.

```sh
python tools/seer-smoke/run.py path/to/shop.webp path/to/dialogue.webp
```

The regression fixtures are the original cropped controller gift shop (940 × 963, 13 unique rewards) and the closed-shop dialogue (1204 × 770). The assertions in this replay are specific to these fixtures; the original captures are not bundled with the patch. Market values in the test are deterministic fixture values, not live prices.

Optional negative fixtures for ordinary merchants:

```sh
python tools/seer-smoke/run.py path/to/shop.webp path/to/dialogue.webp --merchant path/to/multi-page-vendor.webp --merchant path/to/buyback-vendor.webp
```

The original negative fixtures are the multi-page merchant (-1-, -2-, -3-) and the merchant with a Buyback tab. The tests reject both on initial detection and cached scans, including an aligned transition from the Seer and rescaled captures; the positive fixture continues to recognise all 13 unique rewards. A missing gift tab without evidence of a tooltip covering known stock and a grayscale imitation of a unique ornament must fail closed. The recorded-frame checks also cover the case where a tooltip hides the gift tab: only a previously identified Seer with matching visible artwork may retain its cached prices.

Optional recorded-frame checks:

```sh
python tools/seer-smoke/run.py path/to/shop.webp path/to/dialogue.webp --replay path/to/controller-frames --quick-replay path/to/tooltip-frames
```

The controller replay uses PNG frames; the tooltip replay uses JPEG frames sampled at 4 fps starting at 1.5 seconds. The fixture-specific tooltip assertions check that the overlapping labels disappear without clearing other labels; a stale slow follow must not bring them back. Both directories are optional.

For the original 3440 × 1440 desktop recordings, the game occupied only part of the capture. Crop and normalize to the reference game geometry before replaying:

```sh
mkdir -p controller-frames tooltip-frames
ffmpeg -ss 1 -i controller.mp4 -vf "fps=4,crop=1200:1150:750:150,scale=1608:1541" -frames:v 32 controller-frames/%04d.png
ffmpeg -ss 1.5 -i tooltips.mp4 -vf "fps=4,crop=1200:1150:750:150,scale=1608:1541" -frames:v 58 -q:v 2 tooltip-frames/%04d.jpg
```

Those coordinates are specific to the supplied recordings, not a required desktop setup.

The detector currently targets the controller-style 12 × 11 gift grid. The smoke tests exercise captured images and deterministic market data; they do not replace in-game verification on Windows or a test with live market data.
