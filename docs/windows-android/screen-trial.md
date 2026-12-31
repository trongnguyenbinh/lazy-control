# Trial of screen capture: results

- Status: draft
- Date: 2026-12-29
- Answers trials 1 to 4 of the [design for screens](superpowers/specs/2026-12-29-screen-view-design.md), section 11
- Program: `desktop/trials/ScreenTrial`. It is not part of the app and is not installed

Result: option C works inside one PC. At 1920 x 1080, with hardware coding and direct copy, it carried every picture that the test window drew, 53 to 59 per second, and at 2560 x 1600 it held 30 per second. So the next steps of the design use it. At 3840 x 2160 it reached 27.5 of 30 with too much delay.

## How it was measured

The program opens a test window of its own with moving bars, text and, with `content=hard`, moving noise. It captures only this window, compresses the pictures in a hidden WebView2, sends them over a TLS connection inside the same PC, and shows them in a second WebView2 with a separate browser process. Pictures stay in memory.
The test window draws the time as 32 black and white blocks. The viewer reads them from every 15th decoded picture, which gives the whole way from drawing to showing. The end of the way is the moment when the picture is drawn into the canvas, not when the monitor lights up.

PC: Intel Core Ultra 7 265 with its built-in graphics, Windows 11 build 26200, WebView2 159.0.4402.78. The final runs used the second screen, 2560 x 1600, which belongs to a virtual display driver. The user worked on the first screen meanwhile, so the PC was not idle.

## Numbers

All rows: hard content, encoder hidden, hardware coding, direct copy, unless the row says otherwise. Times in ms. "Got to shown" starts when the app gets the picture from Windows, "drawn to shown" when the test window draws. Cores are processor cores in use: the app with capture, copy and TLS, then the WebView2 of the encoder.

| Run | Length | Drawn, shown per second | Mbit/s: asked, real | Got to shown, 50% / 95% | Drawn to shown, 50% / 95% | Cores: app, encoder |
|---|---|---|---|---|---|---|
| 1920 x 1080 at 60 | 40 s | 53.5, 53.5 | 20, 18.6 | 12.9 / 18.4 | 39 / 63 | 0.12, 0.33 |
| The same, encoder visible | 6 s | 58.6, 58.6 | 20, 19.4 | 12.2 / 17.0 | 38 / 42 | 0.16, 0.40 |
| The same, copy through `SoftwareBitmap` | 6 s | 59.0, 58.9 | 20, 19.6 | 18.9 / 23.9 | 44 / 48 | 0.45, 0.34 |
| The same, software coding | 6 s | 50.5, 49.0 | 20, 110.8 | 20.6 / 51.4 | 68 / 110 | 0.18, 1.10 |
| 2560 x 1600 at 60 | 6 s | 52.8, 49.5 | 40, 38.1 | 26.2 / 45.9 | 58 / 74 | 0.21, 0.57 |
| 2560 x 1600 at 30 | 6 s | 54.4, 30.0 | 40, 39.9 | 22.1 / 27.0 | 50 / 55 | 0.18, 0.29 |
| 3840 x 2160 at 30 | 6 s | 44.9, 27.5 | 40, 32.9 | 72.0 / 120.6 | not readable | 0.22, 0.55 |

Where the time goes, 50% in ms:

| Run | Copy from the graphics card | Compress | TLS | Decode and draw |
|---|---|---|---|---|
| 1920 x 1080 at 60 | 2.0 | 9.4 | 0.3 | 1.0 |
| 2560 x 1600 at 30 | 4.0 | 15.9 | 0.5 | 1.4 |
| 3840 x 2160 at 30 | 8.7 | 57.0 | 0.5 | 1.8 |

Limits of these numbers:

- The test window drew at most 59 pictures per second, so 60 could not be reached.
- The runs of 6 s have at most 23 readings of the whole way. Their 95% values are rough. The run of 40 s has 143.
- The 3840 x 2160 window is larger than the screen. The part outside stayed black, so the amount of raw data is real, but the content is easier than in the other rows.

## Answers

| No. | Answer |
|---|---|
| 1 | Capture: yes. `CreateForWindow` captures the chosen window without a picker, from a program without a package. Border: open. The setting `IsBorderRequired` is on, but whether the border can be seen was not checked. A person has to look, with `ScreenTrial border` |
| 2 | 1920 x 1080: yes for the 53 to 59 pictures per second that the window drew, with 0.12 to 0.16 cores in the app. A full 60 was not tried. 3840 x 2160 at 30: no, 27.5 pictures per second with 0.22 cores. Compressing took most of the time |
| 3 | Yes, for 40 s. The WebView2 has a message-only window as parent, and the page counted as visible at the start. Longer runs were not tried |
| 4 | Yes. 95 of 100 pictures needed at most 18.4 ms from the moment the app gets them to the canvas at 1920 x 1080. The limit was 60 ms |

## What this means for the next steps

- Copy from the graphics card with a staging texture of Direct3D 11. The way through `SoftwareBitmap` needs no code of that kind, but takes about four times the processor time in the app.
- *Sharp* sends at most 2560 x 1600 for now. At 3840 x 2160, 5 of 100 pictures needed more than 120 ms inside one PC, which is above the goal of 100 ms before any network. The first thing to try there is to convert the picture to NV12 on the graphics card, which makes it 2.7 times smaller. Whether that helps was not tried.
- Software coding did not keep the bit rate: 110.8 Mbit/s instead of 20 with hard content. The rules for the pace have to measure the real bit rate and drop pictures when it is too high.
- The pictures need real times as time stamps. A first version of the program gave them 1 ms apart, and hardware coding then stayed far below the bit rate that was asked.
- A shared buffer of WebView2 may be asked for its address only on the thread of the window. Writing to that address works from any thread.
- No result covers a real network, a second PC, a whole screen, or another graphics card.

## Run it again

```text
cd desktop/trials/ScreenTrial
dotnet run -c Release -- run content=hard seconds=40 screen=-2560,2560
dotnet run -c Release -- border seconds=15 screen=-2560,2560
```

`screen` is the left edge and the width of the screen that the windows use, in pixels. The example is for a second screen on the left of the first one; `screen=0,2560` uses a first screen of that width. A wrong word or value prints all options.
Let a run end by itself. When it is killed, its temporary folders `ScreenTrial-*` stay in `%TEMP%`.
