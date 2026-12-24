# TwistClock

A Windows desktop clock that folds 24 hours into two loops of glass. The top marker shows the present. Follow the ribbon forward to see upcoming events, or drag along it to reserve time.

<p align="center">
  <img src="docs/twist-clock.png" alt="Glass clock with five color-coded events on a continuous ribbon" width="350">
  <img src="docs/event-hover.png" alt="A hover tooltip showing the name and times of a design review" width="350">
</p>

## Install on Windows x64

1. [Download the latest Windows ZIP](https://github.com/gkoogz/TwistClock/releases/latest).
2. Extract all three files into a folder you plan to keep. Run **FoldClock.exe**. The app and its menu use the name **Fold Clock**.
3. Right-click the ribbon and choose **Launch on startup** to open it when you sign in.

The widget requires .NET Framework 4.8 and a graphics device with Direct3D feature level 11.0. The portable binaries are unsigned. To upgrade, choose **Exit Fold Clock** before replacing all three files.

## Use the ribbon

| Gesture | Action |
| --- | --- |
| Hover | Tilt the glass and reveal the corner controls. Hover over a highlight for its name and time. |
| Hover over the crossover | Tilt the ribbon back to reach the lower strand. |
| Click a time | Create a single-time event with minute precision. |
| Drag either way | Select a range in five-minute steps. Type exact times in the editor if needed. |
| Click a highlight | Edit the event or choose among overlapping events. |
| Click **+** or the timer | Schedule a future event or manage repeating events. |
| **Shift** + drag | Move the clock. |
| **Ctrl** + drag or mouse wheel | Adjust the viewing angle or resize the clock. |
| Right-click | Set window order, daylight coordinates, refraction and motion preferences. |

In the editor, **Tab** moves from the name to comments. **Enter** saves and **Esc** cancels. The reminder button defaults to 15 minutes before the event. Choose **At start** for a single alert or **Off** to mute both alerts.

Highlights begin appearing 23 hours ahead and disappear as their time passes. A time behind the current marker refers to the next day. The gold and violet edges follow local sunrise and sunset. The default coordinates are for Boston. Enter your latitude and longitude under **Daylight** to change them.

## Power and privacy

When idle, the clock refreshes once at each minute boundary. Pointer motion wakes the tilt response. A stationary pointer holds its tilt while animation pauses. The 24-hour preview runs continuously until it finishes or you press **Esc**.

**Live refraction** samples the desktop area behind the clock in memory. While idle, a changed background may take up to a minute to appear. You can turn refraction off in the right-click menu. The app stores its schedule and preferences in `%LOCALAPPDATA%\FoldClock`, including event names and notes in plain-text XML. The clock works offline.

**FoldClockRecovery.exe** waits for the widget to close and restarts it after an unexpected exit. Recovery checks the preceding five minutes for missed alerts. Choose **Exit Fold Clock** to stop both processes. For reminders, keep the computer awake and signed in with the clock running.

## Build and test

Use a Windows x64 desktop with PowerShell 7, Visual Studio 2022 Build Tools, the Desktop development with C++ workload, a Windows SDK and the Roslyn C# compiler. The build locates Visual Studio with `vswhere`. It renders the icon and previews on the local GPU.

```powershell
.\Build.ps1
.\TestAgenda.ps1
.\TestAgenda.ps1 -Idle
.\TestOrder.ps1
.\TestLens.ps1
.\TestRecovery.ps1
```

The build writes `FoldClock-3D-Windows-x64.zip`. The tests open temporary windows with isolated schedules and preferences. The idle test runs until just after the next minute boundary. Leave the pointer outside the test clock. It checks the number of timer wakes, glass renders and background samples and verifies a muted reminder.
