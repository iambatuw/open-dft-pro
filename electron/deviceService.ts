import { execFile } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { promisify } from 'node:util';
import type {
  AdbDevice,
  AppPackageInfo,
  CommandExecutionResult,
  CommandPreview,
  ComPortInfo,
  DeviceDetailedInfo,
  FastbootDevice,
  FastbootInfo,
  PartitionInfo,
  ToolAvailability,
} from '../shared/types';
import {
  parseAdbDevices,
  parseComPortsJson,
  parseDfPartitions,
  parseDumpsysBattery,
  parseFastbootDevices,
  parseFastbootGetvarAll,
  parseGetprop,
  parsePackageList,
} from './parsers';
import { evaluateActionSafety, sanitizeSerial, validatePackageName, type SafeActionRequest } from './safety';

const execFileAsync = promisify(execFile);

export type DiagnosticPreset =
  | 'logcat-tail'
  | 'dmesg-summary'
  | 'battery-stats'
  | 'memory-info'
  | 'network-info'
  | 'cpu-info';

const READ_ONLY_DIAGNOSTICS: Record<DiagnosticPreset, string[]> = {
  'logcat-tail': ['shell', 'logcat', '-d', '-t', '150'],
  'dmesg-summary': ['shell', 'uname', '-a'],
  'battery-stats': ['shell', 'dumpsys', 'battery'],
  'memory-info': ['shell', 'cat', '/proc/meminfo'],
  'network-info': ['shell', 'ip', '-brief', 'addr'],
  'cpu-info': ['shell', 'cat', '/proc/cpuinfo'],
};

function resolveBinary(name: 'adb' | 'fastboot'): string | null {
  const exe = process.platform === 'win32' ? `${name}.exe` : name;
  const localAppData = process.env.LOCALAPPDATA;
  const candidates: string[] = [];

  if (localAppData) {
    candidates.push(path.join(localAppData, 'Android', 'Sdk', 'platform-tools', exe));
  }
  if (process.env.ANDROID_HOME) {
    candidates.push(path.join(process.env.ANDROID_HOME, 'platform-tools', exe));
  }
  if (process.env.ANDROID_SDK_ROOT) {
    candidates.push(path.join(process.env.ANDROID_SDK_ROOT, 'platform-tools', exe));
  }

  for (const candidate of candidates) {
    if (fs.existsSync(candidate)) {
      return candidate;
    }
  }

  // Fallback to PATH
  return exe;
}

async function runBinary(
  binaryPath: string,
  args: string[],
  timeoutMs = 15000
): Promise<{ ok: boolean; exitCode: number | null; stdout: string; stderr: string; error?: string }> {
  try {
    const { stdout, stderr } = await execFileAsync(binaryPath, args, {
      timeout: timeoutMs,
      windowsHide: true,
      maxBuffer: 10 * 1024 * 1024,
    });
    return { ok: true, exitCode: 0, stdout: stdout ?? '', stderr: stderr ?? '' };
  } catch (err: unknown) {
    const e = err as { code?: number | string; stdout?: string; stderr?: string; message?: string };
    return {
      ok: false,
      exitCode: typeof e.code === 'number' ? e.code : 1,
      stdout: e.stdout ?? '',
      stderr: e.stderr ?? '',
      error: e.message ?? 'Command failed',
    };
  }
}

export async function getToolsStatus(): Promise<ToolAvailability> {
  const adbCandidate = resolveBinary('adb');
  const fastbootCandidate = resolveBinary('fastboot');

  let adbPath: string | null = null;
  let adbVersion: string | null = null;
  if (adbCandidate) {
    const res = await runBinary(adbCandidate, ['version'], 5000);
    if (res.ok) {
      adbPath = adbCandidate;
      adbVersion = res.stdout.split(/\r?\n/)[0]?.trim() ?? 'Installed';
    }
  }

  let fastbootPath: string | null = null;
  let fastbootVersion: string | null = null;
  if (fastbootCandidate) {
    const res = await runBinary(fastbootCandidate, ['--version'], 5000);
    if (res.ok) {
      fastbootPath = fastbootCandidate;
      fastbootVersion = res.stdout.split(/\r?\n/)[0]?.trim() ?? 'Installed';
    }
  }

  return { adbPath, fastbootPath, adbVersion, fastbootVersion };
}

export async function listAdbDevices(): Promise<AdbDevice[]> {
  const adb = resolveBinary('adb');
  if (!adb) return [];
  const res = await runBinary(adb, ['devices', '-l'], 8000);
  if (!res.ok) return [];
  return parseAdbDevices(res.stdout);
}

export async function listFastbootDevices(): Promise<FastbootDevice[]> {
  const fb = resolveBinary('fastboot');
  if (!fb) return [];
  const res = await runBinary(fb, ['devices'], 8000);
  if (!res.ok) return [];
  return parseFastbootDevices(res.stdout);
}

export async function listComPorts(): Promise<ComPortInfo[]> {
  if (process.platform !== 'win32') return [];
  const psScript = [
    '$items = Get-CimInstance Win32_PnPEntity | Where-Object { $_.Name -match "\\(COM\\d+\\)" -or $_.PNPDeviceID -match "VID_05C6|VID_0E8D|VID_04E8|VID_1782|VID_18D1|VID_2717" } | Select-Object Name, PNPDeviceID, Manufacturer, DeviceID;',
    'if ($items) { $items | ConvertTo-Json -Compress } else { "[]" }',
  ].join(' ');
  const res = await runBinary('powershell.exe', ['-NoProfile', '-NonInteractive', '-Command', psScript], 8000);
  if (!res.ok) return [];
  return parseComPortsJson(res.stdout);
}

export async function readDeviceDetailedInfo(serial: string): Promise<DeviceDetailedInfo> {
  const adb = resolveBinary('adb');
  const safeSerial = sanitizeSerial(serial);
  if (!adb || !safeSerial) {
    throw new Error('ADB not available or invalid serial');
  }

  const [propRes, battRes, dfRes, memRes, suRes] = await Promise.all([
    runBinary(adb, ['-s', safeSerial, 'shell', 'getprop']),
    runBinary(adb, ['-s', safeSerial, 'shell', 'dumpsys', 'battery']),
    runBinary(adb, ['-s', safeSerial, 'shell', 'df', '-h', '/data']),
    runBinary(adb, ['-s', safeSerial, 'shell', 'grep', 'MemTotal', '/proc/meminfo']),
    runBinary(adb, ['-s', safeSerial, 'shell', 'which', 'su']),
  ]);

  const props = parseGetprop(propRes.stdout);
  const batt = parseDumpsysBattery(battRes.stdout);

  const dfLines = dfRes.stdout.trim().split(/\r?\n/);
  let storageSummary = 'Unknown';
  if (dfLines.length >= 2) {
    const cols = dfLines[dfLines.length - 1].trim().split(/\s+/);
    if (cols.length >= 4) {
      storageSummary = `${cols[3]} free / ${cols[1]} total (${cols[4]} used)`;
    }
  }

  let ramTotal = 'Unknown';
  const memMatch = memRes.stdout.match(/MemTotal:\s+(\d+)\s+kB/i);
  if (memMatch) {
    const gb = Number(memMatch[1]) / (1024 * 1024);
    ramTotal = `${gb.toFixed(2)} GB`;
  }

  const rootStatus = suRes.ok && suRes.stdout.trim().length > 0 ? 'Rooted (su binary found)' : 'Not Rooted (Stock)';

  return {
    serial: safeSerial,
    brand: props['ro.product.brand'] ?? 'Unknown',
    manufacturer: props['ro.product.manufacturer'] ?? 'Unknown',
    model: props['ro.product.model'] ?? 'Unknown',
    marketName: props['ro.product.marketname'] || props['ro.config.marketing_name'] || props['ro.product.model'] || 'Unknown',
    codename: props['ro.product.device'] ?? 'Unknown',
    androidVersion: props['ro.build.version.release'] ?? 'Unknown',
    sdkVersion: props['ro.build.version.sdk'] ?? 'Unknown',
    securityPatch: props['ro.build.version.security_patch'] ?? 'Unknown',
    buildId: props['ro.build.display.id'] ?? props['ro.build.id'] ?? 'Unknown',
    abi: props['ro.product.cpu.abi'] ?? 'Unknown',
    bootloader: props['ro.boot.flash.locked'] === '0' ? 'Unlocked' : props['ro.boot.flash.locked'] === '1' ? 'Locked' : props['ro.boot.verifiedbootstate'] ?? 'Unknown',
    verifiedBoot: props['ro.boot.verifiedbootstate'] ?? 'Unknown',
    selinux: props['ro.boot.selinux'] || 'Enforcing (default)',
    encryption: props['ro.crypto.state'] ?? 'Unknown',
    batteryLevel: batt.level,
    batteryTemp: batt.temp,
    batteryHealth: batt.health,
    batteryStatus: batt.status,
    storageSummary,
    ramTotal,
    rootStatus,
    simOperator: props['gsm.operator.alpha'] || 'No SIM / Unknown',
    baseband: props['gsm.version.baseband'] || 'Unknown',
    imeiStatus: props['gsm.version.baseband'] ? 'Baseband Active (IMEI OK)' : 'Baseband Missing / Unknown',
    miuiVersion: props['ro.miui.ui.version.name'] || undefined,
    oneUiVersion: props['ro.build.version.oneui'] || undefined,
  };
}

export async function readFastbootInfo(serial: string): Promise<FastbootInfo> {
  const fb = resolveBinary('fastboot');
  const safeSerial = sanitizeSerial(serial);
  if (!fb || !safeSerial) {
    throw new Error('Fastboot not available or invalid serial');
  }
  const res = await runBinary(fb, ['-s', safeSerial, 'getvar', 'all'], 10000);
  // Fastboot prints getvar output on stderr!
  const combined = `${res.stdout}\n${res.stderr}`;
  return parseFastbootGetvarAll(combined, safeSerial);
}

export async function listPartitions(serial: string): Promise<PartitionInfo[]> {
  const adb = resolveBinary('adb');
  const safeSerial = sanitizeSerial(serial);
  if (!adb || !safeSerial) return [];
  const res = await runBinary(adb, ['-s', safeSerial, 'shell', 'df', '-h'], 10000);
  if (!res.ok) return [];
  return parseDfPartitions(res.stdout);
}

export async function listPackages(serial: string): Promise<AppPackageInfo[]> {
  const adb = resolveBinary('adb');
  const safeSerial = sanitizeSerial(serial);
  if (!adb || !safeSerial) return [];

  const [allRes, disRes, sysRes] = await Promise.all([
    runBinary(adb, ['-s', safeSerial, 'shell', 'pm', 'list', 'packages']),
    runBinary(adb, ['-s', safeSerial, 'shell', 'pm', 'list', 'packages', '-d']),
    runBinary(adb, ['-s', safeSerial, 'shell', 'pm', 'list', 'packages', '-s']),
  ]);
  if (!allRes.ok) return [];
  return parsePackageList(allRes.stdout, disRes.stdout, sysRes.stdout);
}

export async function captureScreenshot(serial: string, outputDir: string): Promise<{ ok: boolean; filePath?: string; error?: string }> {
  const adb = resolveBinary('adb');
  const safeSerial = sanitizeSerial(serial);
  if (!adb || !safeSerial) {
    return { ok: false, error: 'ADB or device serial unavailable' };
  }
  fs.mkdirSync(outputDir, { recursive: true });
  const fileName = `screenshot_${safeSerial.replace(/[^a-zA-Z0-9_-]/g, '_')}_${Date.now()}.png`;
  const localPath = path.join(outputDir, fileName);
  try {
    const { stdout } = await execFileAsync(adb, ['-s', safeSerial, 'exec-out', 'screencap', '-p'], {
      encoding: 'buffer',
      maxBuffer: 25 * 1024 * 1024,
      windowsHide: true,
      timeout: 15000,
    });
    fs.writeFileSync(localPath, stdout);
    return { ok: true, filePath: localPath };
  } catch (err: unknown) {
    return { ok: false, error: (err as Error).message };
  }
}

export async function runReadOnlyDiagnostic(serial: string, preset: DiagnosticPreset): Promise<CommandExecutionResult> {
  const start = Date.now();
  const adb = resolveBinary('adb');
  const safeSerial = sanitizeSerial(serial);
  const args = READ_ONLY_DIAGNOSTICS[preset];
  if (!adb || !safeSerial || !args) {
    return {
      ok: false,
      exitCode: 1,
      stdout: '',
      stderr: '',
      command: `adb ${args?.join(' ') ?? ''}`,
      dryRun: false,
      durationMs: Date.now() - start,
      error: 'ADB or valid serial not available',
    };
  }
  const fullArgs = ['-s', safeSerial, ...args];
  const res = await runBinary(adb, fullArgs, 15000);
  return {
    ...res,
    command: `adb ${fullArgs.join(' ')}`,
    dryRun: false,
    durationMs: Date.now() - start,
  };
}

export function previewAction(req: SafeActionRequest): CommandPreview {
  return evaluateActionSafety(req);
}

export async function executeSafeAction(req: SafeActionRequest, dryRun: boolean): Promise<CommandExecutionResult> {
  const start = Date.now();
  const preview = evaluateActionSafety(req);

  if (preview.blocked) {
    return {
      ok: false,
      exitCode: 1,
      stdout: '',
      stderr: preview.blockReason ?? 'Blocked by Safety Guard',
      command: preview.displayCommand,
      dryRun,
      durationMs: Date.now() - start,
      error: preview.blockReason,
    };
  }

  if (dryRun) {
    return {
      ok: true,
      exitCode: 0,
      stdout: `[DRY-RUN] Simulated execution: ${preview.displayCommand}\nNo changes were made to the device.`,
      stderr: '',
      command: preview.displayCommand,
      dryRun: true,
      durationMs: Date.now() - start,
    };
  }

  const bin = resolveBinary(preview.binary);
  if (!bin) {
    return {
      ok: false,
      exitCode: 1,
      stdout: '',
      stderr: '',
      command: preview.displayCommand,
      dryRun: false,
      durationMs: Date.now() - start,
      error: `${preview.binary} binary not found`,
    };
  }

  if (req.kind === 'adb-pull-apk') {
    const safeSerial = sanitizeSerial(req.serial);
    const pkg = validatePackageName(req.packageName);
    const pathRes = await runBinary(bin, preview.args, 15000);
    if (!pathRes.ok) {
      return {
        ...pathRes,
        command: preview.displayCommand,
        dryRun: false,
        durationMs: Date.now() - start,
      };
    }
    const remoteLine = pathRes.stdout
      .split(/\r?\n/)
      .find((l) => l.startsWith('package:'))
      ?.replace('package:', '')
      .trim();
    if (!remoteLine) {
      return {
        ok: false,
        exitCode: 1,
        stdout: pathRes.stdout,
        stderr: 'Could not resolve APK path on device',
        command: preview.displayCommand,
        dryRun: false,
        durationMs: Date.now() - start,
        error: 'APK path not found',
      };
    }
    fs.mkdirSync(req.destDir, { recursive: true });
    const outApk = path.join(req.destDir, `${pkg}.apk`);
    const pullArgs = safeSerial ? ['-s', safeSerial, 'pull', remoteLine, outApk] : ['pull', remoteLine, outApk];
    const pullRes = await runBinary(bin, pullArgs, 60000);
    return {
      ...pullRes,
      command: `adb ${pullArgs.join(' ')}`,
      dryRun: false,
      durationMs: Date.now() - start,
    };
  }

  const timeout = req.kind === 'adb-sideload' || req.kind === 'fastboot-flash' ? 120000 : 30000;
  const res = await runBinary(bin, preview.args, timeout);
  return {
    ...res,
    command: preview.displayCommand,
    dryRun: false,
    durationMs: Date.now() - start,
  };
}
