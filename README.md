# OpenDFT Pro

Clean, open-source, safety-first **DFT Pro style Android Service & Diagnostics Suite** built with Electron, React, TypeScript, and official Google Android SDK Platform-Tools (`adb` & `fastboot`).

## Why OpenDFT Pro?
- **100% Clean & Auditable**: Zero closed-source binaries, zero shady drivers, zero network telemetry.
- **Safety Guard & Dry-Run Mode**:
  - **Safe Dry-Run Mode** is enabled by default so you can test every workflow without modifying your device.
  - **Critical Partition Lock**: Blocks destructive `erase` or `flash` operations on `efs`, `nvram`, `persist`, `preloader`, `xbl`, `modem`, and other IMEI/bootloader-critical partitions.
  - **Command Preview Modal**: Shows the exact `adb` / `fastboot` command and risk warnings before execution.
  - **Strict Argument Validation**: Uses `execFile` with allowlisted commands (no shell injection).

## Features
- **ADB / General**: Full device telemetry (`getprop`, battery health, RAM/storage, root check, SELinux, bootloader), screenshot capture, APK installer, OTA ZIP sideload, reboot modes (Normal, Recovery, Bootloader, EDL), and read-only diagnostics (`logcat`, `meminfo`, `cpuinfo`, `ip addr`).
- **Xiaomi / Fastboot**: `fastboot getvar all`, Anti-Rollback check, A/B slot switcher, FastbootD/Recovery reboot, safe `.img` flasher.
- **Samsung / MediaTek / Qualcomm EDL / Unisoc**: Live Windows PnP USB/COM port monitor (`VID_05C6` 9008, `VID_0E8D` MTK Preloader/BROM, `VID_04E8` Samsung, `VID_1782` Unisoc).
- **Apps & Bloatware Manager**: Searchable package list, User/System/Disabled filters, reversible Disable/Enable/Uninstall for User 0.
- **Partitions**: Read-only mounted partition viewer with critical partition protection badges.

## Development & Testing

```bash
npm install
npm test        # Run Vitest unit & safety-guard tests
npm run typecheck
npm run build
npm run dev     # Launch Electron + Vite dev environment
```
