# Windows GPU decoder parity

Run from a Windows x64 PowerShell session with the .NET Framework compiler available. The baseline and candidate arguments point at existing source roots containing source/Metrics.cs. Use a trusted checkout for each.

    ./CheckGpuParity.ps1 -Baseline <baseline> -Candidate <candidate> -RequirePdh

The script compiles both production files in separate namespaces, keeping the live Fill path intact. It also extracts each native array loop for independent comparison of totals, engine selection, app mapping and per-app shares on the exact same memory. Only aggregate counts leave the process. No counter instance names, application names, process IDs or driver buffers are persisted. Labels in the synthetic fixture are invented.

The live workload observes available GPU counters without initiating GPU activity. The strict command passes only with at least five usable, matching PDH frames and one or more active attribution comparisons. A quiet desktop may have no positive samples. Running without -RequirePdh allows the synthetic tests to complete while leaving a clear warning for missing PDH coverage. Windows SDK ABI guard VerifyPdh.cpp can be compiled with cl /c /std:c++17 from an x64 developer prompt.

## Observations

- 1,024 deterministic buffers with app grouping and aggregate-only modes matched exactly in both parsers. Coverage includes invalid statuses, negative or nonfinite inputs, zero counters, late active rows, grouping aliases, missing app mappings, case variants and more than 16 engines.
- The x64 Windows SDK ABI compile confirmed the item size of 24 bytes, offsets of 0 / 8 / 16 bytes and data format 0x8200.
- Both production readers returned valid GPU utilization in ten of ten readings through NVML in each run. The native Windows PDH collection returned 0x800007D5 in this test environment for both the GPU query and an independent CPU control query. No identical live PDH buffer could be compared. The strict check correctly returned a failure.
- Leave the live counter gate open for a machine with functioning Windows GPU Engine counters. Do not infer application-specific attribution from NVML totals.
