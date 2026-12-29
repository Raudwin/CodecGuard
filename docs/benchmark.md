# WinForms dashboard measurements

Local Release build on Windows 11 with .NET 10, 16 logical processors and two paired devices. Each phase settled for four seconds before 20 seconds of idle CPU sampling. Memory is an endpoint snapshot in MiB. The test process includes the harness. See the [benchmark instructions](../README.md#measure-resource-usage) for reproduction.

| Workload | Phase | Private working set | Total working set | Private commit | Process CPU time |
| --- | --- | ---: | ---: | ---: | ---: |
| Device discovery | Tray | 10.9 | 67.6 | 17.6 | 0 ms |
| Device discovery | Window open | 11.6 | 71.3 | 17.7 | 0 ms |
| Device discovery | After closing | 11.7 | 72.9 | 17.8 | 0 ms |
| Discovery and replay | Tray | 22.0 | 83.8 | 28.9 | 0 ms |
| Discovery and replay | Window open | 22.7 | 87.0 | 29.1 | 0 ms |
| Discovery and replay | After closing | 23.2 | 88.3 | 29.6 | 0 ms |

The dashboard added 0.7 MiB to private working set in each run. Shared pages contribute to the larger total working set. The process can keep library code and allocated memory resident after the form is disposed.

Live ETW access was unavailable with the test account's current permissions. The second workload decoded three earlier negotiations before sampling. The differences include the cost of loading the file decoder. Neither run measures live tracing overhead or battery drain. Zero recorded CPU time means activity was below the process timer's resolution during that sample. Opening and closing costs are outside the sampling intervals.

An earlier development run with replay reached 38.4 MiB private working set after closing, with 0.43% total CPU while open and 0.23% after close. The spike did not recur in the final run after filtering duplicate discovery updates. Its cause is unconfirmed. These numbers are short observations, not peak memory or long-term guarantees.
## Installed live tracing comparison

The original single-process build and split build were measured on the same laptop with the dashboard closed. Both ETW sessions were verified with the Bluetooth provider enabled. Process counters were sampled seven times roughly ten seconds apart. No reconnect was requested during the measurements.

| Process | Average private working set | Average total working set | Average private commit | CPU time in interval |
|---|---:|---:|---:|---:|
| Original elevated tray | 14.06 MiB | 72.56 MiB | 20.17 MiB | 0 ms / 61.0 s |
| Standard-user tray | 10.00 MiB | 66.95 MiB | 15.57 MiB | 0 ms / 61.2 s |
| Elevated trace helper | 7.36 MiB | 33.43 MiB | 11.29 MiB | 0 ms / 61.2 s |
| Split build combined | 17.36 MiB | — | 26.87 MiB | 0 ms / 61.2 s |

Running two processes cost about **3.3 MiB extra private resident memory** in this sample. Summing total working sets can count shared pages twice. CPU time comes from the delta of the raw process performance counter and was below measurement resolution in both runs. These are idle samples of different process ages. They do not measure launch, a codec change, long-term use, or battery runtime.

The original build was started by its installed task. The updated tray was launched with its sign-in arguments and started the helper on demand. Terminating the tray for a lifecycle check also stopped the helper with exit code zero. Relaunching the tray started a new helper without opening a window. An actual Windows sign-out was not part of this test.

## Microphone buffer comparison

Two matched 60-second trials compared the saved pre-buffer Release binaries (7255f68) with the installed buffer build (7e3e4ea). Both ran side by side in separate test processes, reversing the launch order in trial 2. Each used real discovery, two paired devices and one connected headset with automatic recovery enabled. The current build's capture watcher was ready at both ends of each trial. The tests hid the tray icons and did not connect to the trace helper or send Bluetooth commands. Only the installed app continued live tracing.

After six seconds of startup, Windows raw process counters were sampled seven times at ten-second intervals per trial. Each memory value is a sample mean for the tray harness, excluding the helper. CPU time is the change in processor time across the trial.

| Trial | Tray version | Private working set | Private commit | CPU time |
|---|---|---:|---:|---:|
| 1 | Previous | 11.80 MiB | 17.33 MiB | 0 ms |
| 1 | With buffer | 12.26 MiB | 17.90 MiB | 0 ms |
| 2 | Previous | 10.43 MiB | 16.09 MiB | 0 ms |
| 2 | With buffer | 10.53 MiB | 16.10 MiB | 31.25 ms |

Across both trials the average differences were **+0.27 MiB private working set** and **+0.29 MiB private commit**. The second trial included bursts of activity. Over a 53-second subinterval, threads present at both snapshots accumulated 482 context switches in the new tray harness, 3 in the old one and 490 in the live tray. A 33-second subinterval of trial 1 showed one switch per harness. Context switches do not measure hardware wakeups. The source of those bursts was not isolated.

### Installed app during the comparison

The existing tray and trace helper ran throughout, with the dashboard closed. Together they consumed 46.875 ms of processor time over 247.1 seconds, about **0.0012%** of total CPU capacity on 16 logical processors. Combined private commit averaged 30.69 MiB in the initial 61.5-second sample. Combined resident private memory averaged only 1.66 MiB in that sample after several hours of uptime. Residency depends on Windows memory management and process history, so this figure cannot establish a saving against the earlier 17.36 MiB result. The paired trials above give a better indication of the cost of the new feature. These tests do not establish energy use or battery runtime.
