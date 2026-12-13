import { describe, expect, it } from 'vitest';
import {
  evaluateActionSafety,
  sanitizeSerial,
  validatePackageName,
  validatePartitionName,
} from '../electron/safety';
import { executeSafeAction } from '../electron/deviceService';

describe('Safety Guard', () => {
  it('blocks erasing critical IMEI/bootloader partitions', () => {
    for (const part of ['efs', 'nvram', 'persist', 'preloader', 'xbl', 'modem']) {
      const res = evaluateActionSafety({
        kind: 'fastboot-erase',
        serial: 'ABC12345',
        partition: part,
      });
      expect(res.blocked).toBe(true);
      expect(res.blockReason).toContain('SAFETY GUARD');
    }
  });

  it('allows erasing cache with confirmation', () => {
    const res = evaluateActionSafety({
      kind: 'fastboot-erase',
      serial: 'ABC12345',
      partition: 'cache',
    });
    expect(res.blocked).toBeFalsy();
    expect(res.requiresConfirmation).toBe(true);
    expect(res.displayCommand).toBe('fastboot -s ABC12345 erase cache');
  });

  it('blocks flashing critical partitions', () => {
    const res = evaluateActionSafety({
      kind: 'fastboot-flash',
      serial: 'DEV01',
      partition: 'preloader',
      imagePath: 'C:\\firmware\\preloader.img',
    });
    expect(res.blocked).toBe(true);
  });

  it('blocks non-img files for fastboot flash', () => {
    const res = evaluateActionSafety({
      kind: 'fastboot-flash',
      serial: 'DEV01',
      partition: 'boot',
      imagePath: 'C:\\firmware\\boot.exe',
    });
    expect(res.blocked).toBe(true);
  });

  it('blocks non-apk files for adb install', () => {
    const res = evaluateActionSafety({
      kind: 'adb-install-apk',
      serial: 'DEV01',
      apkPath: 'C:\\temp\\payload.bat',
    });
    expect(res.blocked).toBe(true);
  });

  it('rejects command injection in serials and package names', () => {
    expect(() => sanitizeSerial('1234 && calc.exe')).toThrow();
    expect(() => validatePackageName('com.app; rm -rf /')).toThrow();
    expect(() => validatePartitionName('boot; reboot')).toThrow();
  });

  it('simulates actions safely in dry-run mode', async () => {
    const result = await executeSafeAction(
      { kind: 'adb-reboot', serial: 'TEST123', mode: 'recovery' },
      true
    );
    expect(result.ok).toBe(true);
    expect(result.dryRun).toBe(true);
    expect(result.stdout).toContain('[DRY-RUN]');
  });

  it('refuses blocked actions even in dry-run mode', async () => {
    const result = await executeSafeAction(
      { kind: 'fastboot-erase', serial: 'TEST123', partition: 'efs' },
      true
    );
    expect(result.ok).toBe(false);
    expect(result.error).toContain('SAFETY GUARD');
  });
});
