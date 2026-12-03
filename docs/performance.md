# Performance and measurement methodology

JungleDesktop's Windows profile separates three different rates: the virtual monitor mode, JPEG transfers over USB, and the physical panel's presentation rate. A number measured at one stage does not establish the rate at another.

| Stage | What was observed on the tested Windows setup | What it does not prove |
| --- | --- | --- |
| Virtual monitor | Windows reported 1920 × 462 at 120 Hz. | The panel itself runs at 120 Hz. |
| USB transfer | A moving-scene test completed 6,293 JPEG writes in 73.330 seconds: 85.82 writes/s. | Every frame was decoded or displayed by the panel. |
| Physical presentation | Not instrumentally measured. | Neither the scan rate nor the number of distinct visible frames per second is established. |

The tested device was a Jungle Leopard `D215-NOR-FL7707N-9.16inch-hor`, firmware 3.2, on one Windows 11 25H2 workstation. Performance depends on capture content, hardware, scheduling, encoding and USB traffic; these are observations, not guaranteed rates. Linux and macOS use different capture implementations, so the Windows results should not be extrapolated to them.

## Windows capture and sending profile

The Windows app defaults to a **50 FPS USB limit**, with a separate **60 FPS WGC capture target** at that limit and one MJPEG encoder thread. It waits until the next send deadline before selecting the newest pending frame; older pending frames are replaced instead of queued. A high-resolution Windows waitable timer is used when available, with an observable fallback to sleep. WGC can produce fewer new frames for an unchanged desktop; keepalives maintain the connection.

The WGC reader processes input in 64 KiB blocks and reuses an output buffer capped at 2 MiB. FFmpeg uses the capture filter's time base to preserve timestamp precision. The application sends independent baseline 4:2:0 JPEG frames subject to a 90 KiB transfer budget. The physical display's internal buffering, decoding and scan-out were not instrumented.

## Capture-to-JPEG measurement

A controlled moving test window encoded QPC timestamps into its content. The test measured from the window paint timestamp to completed JPEG arrival, **before USB transmission or panel presentation**. Both encoder configurations used the filter time base:

| Encoder threads | Valid frames | Median | 95th percentile |
| --- | ---: | ---: | ---: |
| 2 | 500 | 35 ms | 46 ms |
| 1 | 489 | 17 ms | 25 ms |
| 2, repeat | 522 | 35 ms | 44 ms |

All three runs had zero invalid samples and empty FFmpeg stderr. A 120-FPS capture target was also tested; it used more CPU with barely different frame age, so the 60-FPS target was retained for the 50-FPS sender. These results do not measure USB transfer, panel buffering, scan-out, or end-to-end delay.

In an isolated in-memory JPEG parser test, the block reader's median processing times were 0.0214 ms and 0.0369 ms for 46,574-byte and 80,845-byte fixtures. The comparison reader measured 0.3275 ms and 0.6534 ms; generation 2 garbage collections observed with that reader were absent in the block-reader test. This is a parser microbenchmark, not an overall application speedup.

## USB pacing comparison

A 15-second before/after/before test used the same moving pattern. The comparison profile combined sleep timing, two encoder threads and a different parser; the current profile combined the current timer, one thread and block reader. The test cannot isolate any one change.

| Run | USB frames/s | Mean write gap | 95th-percentile gap | Maximum gap |
| --- | ---: | ---: | ---: | ---: |
| Comparison | 45.89 | 21.30 ms | 22.73 ms | 37.55 ms |
| Current profile | 47.08 | 20.80 ms | 23.55 ms | 42.76 ms |
| Comparison repeat | 45.79 | 21.32 ms | 23.18 ms | 37.73 ms |

The current profile improved the mean rate and gap but **did not improve tail jitter in this comparison**. Sampled application-process CPU time was 625–906 ms in comparison runs and 344 ms with the current profile; FFmpeg was approximately 5.2 seconds in each. Sampling at 100 ms undercounts the final interval, and this shared-machine comparison is not a general CPU guarantee.

For controlled Windows `--stream-test` experiments, `--timer sleep|precise`, `--capture-fps 60..120`, and `--encoder-threads 1|2` select the respective settings; the capture and encoder overrides require WGC. They are test overrides, not GUI controls.

## Reading the status

`measuredFps` counts completed USB JPEG writes divided by elapsed streaming time. The GUI uses `rollingUsbFps` for a current two-second rate. `sourceFps` counts parsed source frames. `dropped` counts application-side pending frames replaced by newer frames; it does not count unobservable losses inside the display. Idle periods legitimately affect rates and gap statistics, so compare a moving scene.

For WGC, capture and original JPEG encoding happen together inside FFmpeg. `encodeMs` measures only additional adaptive recompression when needed. Zero capture or rotation timings in this mode do not mean those operations are free.

## Measuring the physical panel

A successful host write does not prove that the panel decoded and displayed the image. To measure effective presentation, show distinct time-coded frames and record the actual panel with a sufficiently fast camera, or use a photodiode and oscilloscope. Count visible unique transitions and repeated or missing frames, and separate backlight PWM from pixel changes. A transport-limited result does not establish the LCD's scan-rate ceiling.

The [FL7707N controller datasheet](https://www.saefdisplay.com/photo/saefdisplay/document/75950/FL7707N_DS_V0.2_20230324_Customer.pdf) describes controller capabilities and configurable timing, not the tested product's measured scan rate. JungleDesktop does not flash, overclock, or change panel firmware timing.
