import { describe, expect, it } from 'vitest';
import {
  parseAdbDevices,
  parseComPortsJson,
  parseDfPartitions,
  parseDumpsysBattery,
  parseFastbootDevices,
  parseFastbootGetvarAll,
  parseGetprop,
  parsePackageList,
} from '../electron/parsers';

describe('Device Output Parsers', () => {
  it('parses adb devices -l output', () => {
    const sample = [
      'List of devices attached',
      'R58N123456A            device product:a51nsxx model:SM_A515F device:a51 transport_id:2',
      '192.168.1.50:5555      unauthorized transport_id:3',
      '',
    ].join('\n');
    const devices = parseAdbDevices(sample);
    expect(devices).toHaveLength(2);
    expect(devices[0]).toMatchObject({
      serial: 'R58N123456A',
      state: 'device',
      model: 'SM_A515F',
      transportId: '2',
    });
    expect(devices[1].state).toBe('unauthorized');
  });

  it('parses fastboot devices output', () => {
    const fb = parseFastbootDevices('7a8b9c0d\tfastboot\n');
    expect(fb).toEqual([{ serial: '7a8b9c0d', mode: 'fastboot' }]);
  });

  it('parses Windows COM ports and detects chipsets', () => {
    const json = JSON.stringify([
      {
        Name: 'Qualcomm HS-USB QDLoader 9008 (COM4)',
        PNPDeviceID: 'USB\\VID_05C6&PID_9008\\5&1234',
        Manufacturer: 'Qualcomm',
      },
      {
        Name: 'MediaTek PreLoader USB VCOM (Android) (COM7)',
        PNPDeviceID: 'USB\\VID_0E8D&PID_2000\\6&5678',
        Manufacturer: 'MediaTek Inc.',
      },
    ]);
    const ports = parseComPortsJson(json);
    expect(ports).toHaveLength(2);
    expect(ports[0].port).toBe('COM4');
    expect(ports[0].chipHint).toBe('Qualcomm EDL');
    expect(ports[1].port).toBe('COM7');
    expect(ports[1].chipHint).toBe('MediaTek');
  });

  it('parses getprop and battery dumpsys', () => {
    const props = parseGetprop('[ro.product.brand]: [Xiaomi]\n[ro.build.version.release]: [14]\n');
    expect(props['ro.product.brand']).toBe('Xiaomi');
    expect(props['ro.build.version.release']).toBe('14');

    const batt = parseDumpsysBattery('  status: 2\n  health: 2\n  level: 85\n  temperature: 315\n');
    expect(batt).toEqual({
      level: '85%',
      temp: '31.5 °C',
      health: 'Good',
      status: 'Charging',
    });
  });

  it('parses fastboot getvar all', () => {
    const raw = [
      '(bootloader) product:alioth',
      '(bootloader) unlocked:yes',
      '(bootloader) current-slot:a',
      '(bootloader) anti:1',
    ].join('\n');
    const info = parseFastbootGetvarAll(raw, '12345');
    expect(info.product).toBe('alioth');
    expect(info.unlocked).toBe('yes');
    expect(info.currentSlot).toBe('a');
    expect(info.antiRollback).toBe('1');
  });

  it('parses df -h partitions and marks critical ones', () => {
    const dfOut = [
      'Filesystem      Size  Used Avail Use% Mounted on',
      '/dev/block/dm-0 4.0G  3.2G  800M  80% /',
      '/dev/block/sda5  20M   12M    8M  60% /mnt/vendor/persist',
    ].join('\n');
    const parts = parseDfPartitions(dfOut);
    expect(parts).toHaveLength(2);
    expect(parts[1].name).toBe('persist');
    expect(parts[1].isCritical).toBe(true);
  });

  it('parses package lists', () => {
    const pkgs = parsePackageList(
      'package:com.android.chrome\npackage:com.example.app\n',
      'package:com.android.chrome\n',
      'package:com.android.chrome\n'
    );
    expect(pkgs).toEqual([
      { packageName: 'com.android.chrome', isSystem: true, isEnabled: false },
      { packageName: 'com.example.app', isSystem: false, isEnabled: true },
    ]);
  });
});
