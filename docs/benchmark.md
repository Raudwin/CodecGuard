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
