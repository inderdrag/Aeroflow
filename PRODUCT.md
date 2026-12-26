# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Stack

C# (.NET 11) + WebView2 Runtime desktop application compiled to a native Windows `.exe` with UAC elevation manifest (`requireAdministrator`). Hardware control uses native Windows WMI ACPI (`root\WMI` → `GB_WMIACPI_Get` / `GB_WMIACPI_Set`) via `System.Management`, plus `nvidia-smi` for NVIDIA GPU metrics and Windows system APIs for CPU load and RAM usage.

## Users

The owner of a GIGABYTE AORUS 17 XE4 Windows 11 laptop who wants to monitor system temperatures, RAM usage, and fan speeds at a glance, manually dial all physical fans up or down with a slider, and toggle automatic temperature-based fan control.

## Product Purpose

**AEROFLOW** is a minimalist, high-impact Windows `.exe` fan-control and thermal telemetry utility featuring live animated fan visualizations whose rotation speed responds directly to the real fan speed and slider position, paired with real-time CPU/GPU temperatures, RAM usage, and an Auto mode toggle. Success means the app launches cleanly as an elevated `.exe`, displays accurate live readings from the laptop, genuinely changes physical fan speeds in Manual and Auto modes, and looks cohesive with its custom icon.

## Positioning

Purpose-built for the GIGABYTE AORUS 17 XE4 laptop using its native `GB_WMIACPI` firmware interface directly — delivering real physical fan control and telemetry without unsigned kernel drivers (no WinRing0) and without running the full Gigabyte Control Center suite.

## Operating Context

- **Device:** GIGABYTE AORUS 17 XE4 (Windows 11 Home 64-bit, build `10.0.26300`)
- **CPU:** 12th Gen Intel Core i7-12700H (14 cores / 20 threads)
- **GPU:** NVIDIA GeForce RTX 3070 Ti Laptop GPU (8 GB VRAM) + Intel Iris Xe Graphics
- **RAM:** 64 GB DDR4-3200 (2 × 32 GB Kingston `KF3200C20S4/32GX`)
- **Storage:** 1 TB GIGABYTE NVMe (`AG470S1TB-SI B10`) + 2 TB Kingston NVMe (`SNV3S2000G`)
- **Runtime prerequisites verified:** .NET 11 SDK (`11.0.100`), Microsoft Edge WebView2 Runtime (`159.0.4402.55`), `nvidia-smi` available
- **Elevation requirement:** Non-elevated access to `root\WMI` `GB_WMIACPI_Get` returns Access Denied; the executable requests standard Windows UAC elevation on launch.
- **Project directory:** `C:\Users\artem\OneDrive\Desktop\действующие проекты\helium_Вент`

## Capabilities and Constraints

- Live telemetry: CPU temperature, GPU temperature, thermal sensors, fan RPMs and duty percentages, RAM usage (used/total GB and %), and GPU VRAM/utilization/power draw.
- Manual fan speed slider that adjusts real physical fan speeds on the laptop and drives the live spinning fan visualization speed.
- Auto mode toggle switch that dynamically adjusts fan speeds based on component temperatures (switching cleanly between manual override and automatic temperature curve / firmware auto mode).
- Real spinning fan visualization whose rotation speed reflects the active slider / fan speed.
- Safe hardware-control guardrails: graceful handling if launched without admin rights, clean reset/restore option to firmware Auto mode on demand and on app exit option, and live error/status reporting rather than silent failure.
- Custom English name (`AEROFLOW`) and bespoke app icon whose visual language aligns with the application UI.
- **To verify at elevated runtime:** exact firmware duty/speed value range for `SetFixedFanSpeed` vs `SetFanSpeed` vs `SetGPUFanDuty` and whether `getRpm3`/`getRpm4` report active fans on this specific AORUS 17 XE4 BIOS/EC revision.

## Brand Commitments

- **Name:** `AEROFLOW`
- **Identity constraint:** Minimalist, striking ("минималистичный и эффектный") aesthetic; the app's UI design must harmonize directly with the bespoke app icon.

## Evidence on Hand

- Verified via read-only inspection on 2026-12-18:
  - `root\WMI` exposes `GB_WMIACPI_Get`, `GB_WMIACPI_Set`, `GB_WMIACPI_Data`, `GB_WMIACPI_Event`
  - Key read methods present: `getCpuTemp`, `getGpuTemp1`, `getGpuTemp2`, `GetThermalData`, `getRpm1`, `getRpm2`, `getRpm3`, `getRpm4`, `GetCPUFanDuty`, `GetGPUFanDuty`, `GetFanSpeed`, `GetFixedFanSpeed`, `GetFixedFanStatus`, `GetAutoFanStatus`, `GetStepFanStatus`, `GetDeepFan`
  - Key write methods present: `SetAutoFanStatus`, `SetFixedFanStatus`, `SetFixedFanSpeed`, `SetFanSpeed`, `SetGPUFanDuty`, `SetStepFanStatus`, `SetDeepFan`, `SetSuperQuiet`, `SetTurboMode`
  - `nvidia-smi` returned: `NVIDIA GeForce RTX 3070 Ti Laptop GPU, 53 °C, [N/A], 0 %, 6963 MiB, 8192 MiB, 10.81 W`
- **Not yet on hand:** custom icon asset, elevated WMI runtime telemetry dump, `.exe` build artifact.

## Product Principles

1. **Real hardware truth over mock animations:** Fan rotation visuals, RPMs, and temperatures must reflect actual hardware readings and slider commands.
2. **Safety by default:** Always offer an instant return to Auto cooling, never silently swallow WMI errors, and elevate cleanly via standard Windows UAC instead of third-party kernel drivers.
3. **One glance, immediate control:** Temperature stats, RAM usage, Auto toggle, and manual speed slider live together in a single uncluttered cockpit window.
4. **Cohesive craft:** Icon, typography, motion, and controls belong to a single unified identity under the name **AEROFLOW**.

## Accessibility & Inclusion

Not formally specified; preserve crisp readable numeric telemetry, clear contrast, full keyboard operation for the slider and Auto toggle, and smooth motion respecting reduced-motion preferences where appropriate.
