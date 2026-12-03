# Performance: virtual refresh, USB throughput and physical refresh

## v0.1.2: steadier output instead of maximum send rate

The default USB limit is now 50 FPS. A monotonic sender deadline spaces successful write starts, waits before selecting the newest pending JPEG, and never catches up with a burst after a delay. WGC captures at `min(120, max(USB limit, 60))` so a 50-FPS sender can choose recent frames from a separate 60-FPS source. Obsolete pending pictures are replaced; the app does not build a FIFO of old frames or repeat pictures to inflate FPS.

The operator reported tearing, pixel trails and whole-image delay. Lowering only the old capture limit to 50 FPS did not visibly help. After the pacing change, the operator reported **less tearing and less perceived delay**. This is a visual observation on one panel, not an instrumented capture-to-glass latency measurement or proof that pixel trails were eliminated.

With the same moving test pattern, 12-second measurements were:

| Profile | Sent FPS over run | Minimum write gap | 95th-percentile gap | Maximum gap |
| --- | ---: | ---: | ---: | ---: |
| Previous 120-FPS capture target, immediate sends | 59.52 | 6.99 ms | 29.22 ms | 37.44 ms |
| Previous capture limit reduced to 50 | 42.90 | 19.08 ms | 26.16 ms | 46.50 ms |
| New paced USB limit 50, WGC capture target 60 | 46.00 | 20.16 ms | 21.54 ms | 34.30 ms |

The last run replaced 92 obsolete pending pictures and completed 556 USB frames without a write error. Completed-JPEG-arrival-to-write age averaged about 8.09 ms; that waiting is part of selecting a recent frame for a scheduled write. The earlier immediate sender averaged about 0.047 ms at this measurement point, so these measurements did not establish a substantial application-slot backlog as the original cause of perceived lag. They do not measure prior WGC/encoding time or the panel's internal queue.

The new fields are `rollingUsbFps` (successful writes in the last two seconds, divided by two), write-gap statistics over up to the latest 4,096 intervals, cumulative WGC JPEG-arrival age, and an adaptive re-encode count. Idle periods legitimately affect gap and lifetime statistics; compare them using a moving scene. Source capture, USB write rate, and panel refresh remain distinct. No firmware or display-controller setting was changed.

## Earlier throughput measurements

These three values describe different stages of the display path:

| Value | Meaning | Evidence for the tested device |
| --- | --- | --- |
| Virtual refresh rate | The mode Windows uses for the software-created monitor | 1920 × 462 at 120 Hz, read back from Windows |
| USB JPEG write rate | Complete JPEG envelopes written by the host application | 6,293 frames / 73.3303381 s = 85.82 frames/s |
| Physical panel refresh / presentation rate | What the actual LCD scans or visibly presents | Not measured; 120 Hz is not established |

## Test context

The December 3, 2026 run used Windows 11 25H2, a Jungle Leopard `D215-NOR-FL7707N-9.16inch-hor` with firmware 3.2, WGC through FFmpeg 8.1.2, 270° rotation and a 120 FPS capture target. A moving test window was displayed. The application reported no USB write error and no discarded pending frame during this run. This is one workstation's observed result, not a guaranteed minimum or a panel specification.

The host transfers independent baseline 4:2:0 JPEG frames, constrained to a 90 KiB budget. A successful OS write does not prove that the panel decoded and displayed every image. Internal firmware buffering, decoding and scan-out were not instrumented.

Earlier implementations on this workstation measured 48.99 USB frames/s with sequential GDI capture and 55.84 with a bounded GDI pipeline. WGC reached 86.37 in a shorter 15-second run and 85.82 in the longer run above. The capture methods and encoding differ; these figures document development measurements rather than a universal benchmark ranking.

## Interpreting the status

`measuredFps` is completed USB JPEG writes divided by elapsed streaming time. The GUI now uses `rollingUsbFps` for a current two-second rate. `sourceFps` counts parsed source frames. `dropped` counts application-side pending frames replaced by newer frames; it does not count unobservable losses inside the display.

WGC can stop producing new frames when the desktop is unchanged. The application sends keepalives while waiting. A falling average or a zero rolling rate on an idle desktop is therefore not a failed USB link. JSON preserves the average since streaming began alongside the rolling rate.

For WGC, capture and original JPEG encoding happen together inside FFmpeg. `encodeMs` measures only additional adaptive recompression when needed. Zero capture/rotation timings in this mode do not mean those operations are free.

## Is the physical display really 120 Hz?

We have not established that. The [FL7707N controller datasheet](https://www.saefdisplay.com/photo/saefdisplay/document/75950/FL7707N_DS_V0.2_20230324_Customer.pdf) describes controller capabilities and configurable timing, not the tested product's configured scan rate. A [first-hand report with the same model identifier](https://github.com/syntensa/libre-panel/issues/81) documents firmware 3.1 protocol behavior, not physical refresh timing. Specifications for other products sharing a 9.16-inch label cannot establish this unit's rate.

To verify effective presentation rate, show distinct time-coded frames and record the real panel using a sufficiently fast camera or a photodiode and oscilloscope. Count visible unique transitions and repeated/missing frames. Separate backlight PWM from pixel changes. A transport-limited result gives a lower bound on effective presentation, not necessarily the LCD's scan-rate ceiling.

JungleDesktop configures a virtual Windows display. It does not flash, overclock or change the panel's firmware timing.
