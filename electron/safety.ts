import path from 'node:path';
import type { CommandPreview, SafetyRiskLevel } from '../shared/types';

const SAFE_SERIAL_RE = /^[a-zA-Z0-9._:-]{1,64}$/;
const SAFE_PACKAGE_RE = /^[a-zA-Z0-9._-]+$/;
const SAFE_PARTITION_RE = /^[a-zA-Z0-9_-]+$/;

/**
 * Critical partitions that must NEVER be erased or blindly overwritten
 * because doing so can permanently wipe IMEI/baseband or hard-brick the device.
 */
export const CRITICAL_PARTITIONS = new Set([
  'preloader',
  'xbl',
  'xbl_a',
  'xbl_b',
  'xbl_config',
  'xbl_config_a',
  'xbl_config_b',
  'abl',
  'abl_a',
  'abl_b',
  'aboot',
  'sbl1',
  'tz',
  'tz_a',
  'tz_b',
  'rpm',
  'rpm_a',
  'rpm_b',
  'efs',
  'nvram',
  'nvdata',
  'nvcfg',
  'persist',
  'modem',
  'modemst1',
  'modemst2',
  'fsg',
  'fsc',
  'proinfo',
  'protect1',
  'protect2',
  'seccfg',
]);

export function sanitizeSerial(serial?: string): string | undefined {
  if (!serial) return undefined;
  const trimmed = serial.trim();
  if (!SAFE_SERIAL_RE.test(trimmed)) {
    throw new Error(`Invalid device serial format: "${trimmed}"`);
  }
  return trimmed;
}

export function validatePackageName(pkg: string): string {
  const trimmed = pkg.trim();
  if (!trimmed || !SAFE_PACKAGE_RE.test(trimmed) || trimmed.includes('..')) {
    throw new Error(`Invalid Android package name: "${pkg}"`);
  }
  return trimmed;
}

export function validatePartitionName(partition: string): string {
  const trimmed = partition.trim().toLowerCase();
  if (!trimmed || !SAFE_PARTITION_RE.test(trimmed)) {
    throw new Error(`Invalid partition name: "${partition}"`);
  }
  return trimmed;
}

export function validateLocalFilePath(filePath: string): string {
  const trimmed = filePath.trim();
  if (!trimmed) {
    throw new Error('File path cannot be empty');
  }
  return path.normalize(trimmed);
}

export function buildCommandPreview(params: {
  binary: 'adb' | 'fastboot';
  serial?: string;
  args: string[];
  description: string;
  risk: SafetyRiskLevel;
  warnings?: string[];
  requiresConfirmation?: boolean;
  blocked?: boolean;
  blockReason?: string;
}): CommandPreview {
  const safeSerial = sanitizeSerial(params.serial);
  const fullArgs = safeSerial ? ['-s', safeSerial, ...params.args] : [...params.args];
  return {
    binary: params.binary,
    args: fullArgs,
    displayCommand: `${params.binary} ${fullArgs.join(' ')}`,
    description: params.description,
    risk: params.risk,
    warnings: params.warnings ?? [],
    requiresConfirmation: params.requiresConfirmation ?? params.risk !== 'safe',
    blocked: params.blocked,
    blockReason: params.blockReason,
  };
}

export type SafeActionRequest =
  | { kind: 'adb-reboot'; serial?: string; mode: 'normal' | 'recovery' | 'bootloader' | 'edl' | 'sideload' }
  | { kind: 'adb-disable-pkg'; serial?: string; packageName: string }
  | { kind: 'adb-enable-pkg'; serial?: string; packageName: string }
  | { kind: 'adb-uninstall-user-pkg'; serial?: string; packageName: string }
  | { kind: 'adb-install-apk'; serial?: string; apkPath: string }
  | { kind: 'adb-sideload'; serial?: string; zipPath: string }
  | { kind: 'adb-pull-apk'; serial?: string; packageName: string; destDir: string }
  | { kind: 'fastboot-reboot'; serial?: string; mode: 'normal' | 'bootloader' | 'recovery' | 'fastbootd' }
  | { kind: 'fastboot-set-slot'; serial?: string; slot: 'a' | 'b' }
  | { kind: 'fastboot-erase'; serial?: string; partition: string }
  | { kind: 'fastboot-flash'; serial?: string; partition: string; imagePath: string };

export function evaluateActionSafety(req: SafeActionRequest): CommandPreview {
  switch (req.kind) {
    case 'adb-reboot': {
      const modeArgs = req.mode === 'normal' ? ['reboot'] : ['reboot', req.mode];
      const warnings: string[] = [];
      let risk: SafetyRiskLevel = 'caution';
      if (req.mode === 'edl') {
        risk = 'high';
        warnings.push(
          'EDL (Emergency Download 9008) mode shows a black screen. To exit EDL without flashing, hold Power + Vol Down for 10-15 seconds.'
        );
      } else if (req.mode === 'sideload') {
        warnings.push('Device will reboot into Recovery Sideload mode waiting for a signed OTA zip.');
      }
      return buildCommandPreview({
        binary: 'adb',
        serial: req.serial,
        args: modeArgs,
        description: `Reboot device into ${req.mode.toUpperCase()} mode`,
        risk,
        warnings,
        requiresConfirmation: true,
      });
    }

    case 'adb-disable-pkg': {
      const pkg = validatePackageName(req.packageName);
      return buildCommandPreview({
        binary: 'adb',
        serial: req.serial,
        args: ['shell', 'pm', 'disable-user', '--user', '0', pkg],
        description: `Safely disable package "${pkg}" for user 0 (reversible, no root needed)`,
        risk: 'caution',
        warnings: ['Disabling core system packages (e.g. SystemUI, Settings) can cause UI instability. Can be re-enabled anytime.'],
        requiresConfirmation: true,
      });
    }

    case 'adb-enable-pkg': {
      const pkg = validatePackageName(req.packageName);
      return buildCommandPreview({
        binary: 'adb',
        serial: req.serial,
        args: ['shell', 'pm', 'enable', pkg],
        description: `Re-enable package "${pkg}"`,
        risk: 'safe',
        requiresConfirmation: false,
      });
    }

    case 'adb-uninstall-user-pkg': {
      const pkg = validatePackageName(req.packageName);
      return buildCommandPreview({
        binary: 'adb',
        serial: req.serial,
        args: ['shell', 'pm', 'uninstall', '--user', '0', pkg],
        description: `Uninstall package "${pkg}" for user 0`,
        risk: 'caution',
        warnings: [
          'Removes the app for current user. System apps can be restored via "cmd package install-existing" or factory reset.',
        ],
        requiresConfirmation: true,
      });
    }

    case 'adb-install-apk': {
      const apkPath = validateLocalFilePath(req.apkPath);
      if (!apkPath.toLowerCase().endsWith('.apk')) {
        return buildCommandPreview({
          binary: 'adb',
          serial: req.serial,
          args: ['install', '-r', apkPath],
          description: 'Install APK package',
          risk: 'high',
          blocked: true,
          blockReason: 'Only .apk files are permitted for ADB install.',
        });
      }
      return buildCommandPreview({
        binary: 'adb',
        serial: req.serial,
        args: ['install', '-r', apkPath],
        description: `Install APK "${path.basename(apkPath)}"`,
        risk: 'caution',
        warnings: ['Only install APKs from trusted sources.'],
        requiresConfirmation: true,
      });
    }

    case 'adb-sideload': {
      const zipPath = validateLocalFilePath(req.zipPath);
      if (!zipPath.toLowerCase().endsWith('.zip')) {
        return buildCommandPreview({
          binary: 'adb',
          serial: req.serial,
          args: ['sideload', zipPath],
          description: 'Sideload OTA ZIP',
          risk: 'high',
          blocked: true,
          blockReason: 'Only signed .zip OTA packages are permitted for sideload.',
        });
      }
      return buildCommandPreview({
        binary: 'adb',
        serial: req.serial,
        args: ['sideload', zipPath],
        description: `Sideload OTA package "${path.basename(zipPath)}"`,
        risk: 'high',
        warnings: [
          'Device must be in Recovery -> Apply update from ADB.',
          'Ensure the OTA ZIP matches the exact device model and region.',
        ],
        requiresConfirmation: true,
      });
    }

    case 'adb-pull-apk': {
      const pkg = validatePackageName(req.packageName);
      const destDir = validateLocalFilePath(req.destDir);
      return buildCommandPreview({
        binary: 'adb',
        serial: req.serial,
        args: ['shell', 'pm', 'path', pkg],
        description: `Resolve and backup APK for "${pkg}" to ${destDir}`,
        risk: 'safe',
        requiresConfirmation: false,
      });
    }

    case 'fastboot-reboot': {
      const args = req.mode === 'normal' ? ['reboot'] : ['reboot', req.mode];
      return buildCommandPreview({
        binary: 'fastboot',
        serial: req.serial,
        args,
        description: `Fastboot reboot into ${req.mode.toUpperCase()}`,
        risk: 'caution',
        warnings: ['Ensure no flashing operation is active before rebooting.'],
        requiresConfirmation: true,
      });
    }

    case 'fastboot-set-slot': {
      return buildCommandPreview({
        binary: 'fastboot',
        serial: req.serial,
        args: ['--set-active=' + req.slot],
        description: `Switch active A/B slot to "${req.slot.toUpperCase()}"`,
        risk: 'high',
        warnings: [
          'Switching to an empty or unbootable slot can prevent the device from booting until switched back.',
        ],
        requiresConfirmation: true,
      });
    }

    case 'fastboot-erase': {
      const part = validatePartitionName(req.partition);
      if (CRITICAL_PARTITIONS.has(part)) {
        return buildCommandPreview({
          binary: 'fastboot',
          serial: req.serial,
          args: ['erase', part],
          description: `Erase partition "${part}"`,
          risk: 'high',
          blocked: true,
          blockReason: `SAFETY GUARD: Erasing critical partition "${part}" is BLOCKED to prevent permanent IMEI/baseband loss or hard-brick.`,
        });
      }
      const allowedErase = new Set(['cache', 'userdata', 'metadata']);
      if (!allowedErase.has(part)) {
        return buildCommandPreview({
          binary: 'fastboot',
          serial: req.serial,
          args: ['erase', part],
          description: `Erase partition "${part}"`,
          risk: 'high',
          blocked: true,
          blockReason: `SAFETY GUARD: Only non-critical partitions (cache, userdata, metadata) can be erased here.`,
        });
      }
      return buildCommandPreview({
        binary: 'fastboot',
        serial: req.serial,
        args: ['erase', part],
        description: `Erase "${part}" partition`,
        risk: 'high',
        warnings:
          part === 'userdata'
            ? ['WARNING: Erasing userdata will FACTORY RESET the device and delete all user files!']
            : [`Erasing ${part} will clear temporary partition data.`],
        requiresConfirmation: true,
      });
    }

    case 'fastboot-flash': {
      const part = validatePartitionName(req.partition);
      const imagePath = validateLocalFilePath(req.imagePath);
      if (CRITICAL_PARTITIONS.has(part)) {
        return buildCommandPreview({
          binary: 'fastboot',
          serial: req.serial,
          args: ['flash', part, imagePath],
          description: `Flash "${part}"`,
          risk: 'high',
          blocked: true,
          blockReason: `SAFETY GUARD: Flashing critical partition "${part}" is BLOCKED in safe mode to prevent hard-bricking.`,
        });
      }
      if (!imagePath.toLowerCase().endsWith('.img')) {
        return buildCommandPreview({
          binary: 'fastboot',
          serial: req.serial,
          args: ['flash', part, imagePath],
          description: `Flash "${part}"`,
          risk: 'high',
          blocked: true,
          blockReason: 'Only .img partition images are permitted.',
        });
      }
      return buildCommandPreview({
        binary: 'fastboot',
        serial: req.serial,
        args: ['flash', part, imagePath],
        description: `Flash "${path.basename(imagePath)}" to "${part}"`,
        risk: 'high',
        warnings: [
          'Verify the .img file matches your exact device codename and slot.',
          'Do not disconnect USB cable during flashing.',
        ],
        requiresConfirmation: true,
      });
    }
  }
}
