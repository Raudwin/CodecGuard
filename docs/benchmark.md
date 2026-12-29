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
