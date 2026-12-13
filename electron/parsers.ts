import type {
  AdbDevice,
  AppPackageInfo,
  ChipHint,
  ComPortInfo,
  FastbootDevice,
  FastbootInfo,
  PartitionInfo,
} from '../shared/types';
import { CRITICAL_PARTITIONS } from './safety';

export function parseAdbDevices(output: string): AdbDevice[] {
  const devices: AdbDevice[] = [];
  const lines = output.split(/\r?\n/);
  for (const rawLine of lines) {
    const line = rawLine.trim();
    if (!line || line.startsWith('List of devices attached') || line.startsWith('*')) {
      continue;
    }
    const parts = line.split(/\s+/);
    if (parts.length < 2) continue;
    const [serial, state, ...rest] = parts;
    const device: AdbDevice = { serial, state };
    for (const token of rest) {
      const [k, v] = token.split(':');
      if (!v) continue;
      if (k === 'model') device.model = v;
      else if (k === 'product') device.product = v;
      else if (k === 'device') device.device = v;
      else if (k === 'transport_id') device.transportId = v;
    }
    devices.push(device);
  }
  return devices;
}

export function parseFastbootDevices(output: string): FastbootDevice[] {
  const devices: FastbootDevice[] = [];
  const lines = output.split(/\r?\n/);
  for (const rawLine of lines) {
    const line = rawLine.trim();
    if (!line) continue;
    const parts = line.split(/\s+/);
    if (parts.length >= 2) {
      devices.push({ serial: parts[0], mode: parts[1] });
    }
  }
  return devices;
}

export function detectChipHint(name: string, pnpDeviceId: string, manufacturer: string): ChipHint {
  const haystack = `${name} ${pnpDeviceId} ${manufacturer}`.toLowerCase();
  if (
    haystack.includes('9008') ||
    haystack.includes('qdloader') ||
    haystack.includes('qualcomm') ||
    haystack.includes('vid_05c6')
  ) {
    return 'Qualcomm EDL';
  }
  if (
    haystack.includes('mediatek') ||
    haystack.includes('mtk') ||
    haystack.includes('preloader') ||
    haystack.includes('brom') ||
    haystack.includes('vid_0e8d')
  ) {
    return 'MediaTek';
  }
  if (haystack.includes('vid_2717') || haystack.includes('xiaomi') || haystack.includes('redmi') || haystack.includes('poco')) {
    return 'Xiaomi USB';
  }
  if (haystack.includes('samsung') || haystack.includes('vid_04e8')) {
    return 'Samsung';
  }
  if (haystack.includes('unisoc') || haystack.includes('spreadtrum') || haystack.includes('sprd') || haystack.includes('vid_1782')) {
    return 'Unisoc';
  }
  if (haystack.includes('adb') || haystack.includes('android') || haystack.includes('composite')) {
    return 'ADB / Composite';
  }
  return 'Serial / Unknown';
}

export function parseComPortsJson(jsonText: string): ComPortInfo[] {
  const trimmed = jsonText.trim();
  if (!trimmed) return [];
  let parsed: unknown;
  try {
    parsed = JSON.parse(trimmed);
  } catch {
    return [];
  }
  const list = Array.isArray(parsed) ? parsed : [parsed];
  const results: ComPortInfo[] = [];
  for (const item of list) {
    if (!item || typeof item !== 'object') continue;
    const rec = item as Record<string, unknown>;
    const name = String(rec.Name ?? '');
    const pnpDeviceId = String(rec.PNPDeviceID ?? '');
    const manufacturer = String(rec.Manufacturer ?? '');
    const portMatch = name.match(/\((COM\d+)\)/i);
    const port = portMatch ? portMatch[1].toUpperCase() : String(rec.DeviceID ?? 'USB');
    results.push({
      port,
      name,
      pnpDeviceId,
      manufacturer,
      chipHint: detectChipHint(name, pnpDeviceId, manufacturer),
    });
  }
  return results;
}

export function parseGetprop(output: string): Record<string, string> {
  const props: Record<string, string> = {};
  const lines = output.split(/\r?\n/);
  const re = /^\[([^\]]+)\]:\s*\[(.*)\]$/;
  for (const line of lines) {
    const m = line.trim().match(re);
    if (m) {
      props[m[1]] = m[2];
    }
  }
  return props;
}

export function parseDumpsysBattery(output: string): {
  level: string;
  temp: string;
  health: string;
  status: string;
} {
  const getVal = (key: string): string => {
    const m = output.match(new RegExp(`^\\s*${key}:\\s*(.+)$`, 'mi'));
    return m ? m[1].trim() : 'Unknown';
  };
  const levelRaw = getVal('level');
  const tempRaw = getVal('temperature');
  const healthCode = getVal('health');
  const statusCode = getVal('status');

  const healthMap: Record<string, string> = {
    '1': 'Unknown',
    '2': 'Good',
    '3': 'Overheat',
    '4': 'Dead',
    '5': 'Over Voltage',
    '6': 'Unspecified Failure',
    '7': 'Cold',
  };
  const statusMap: Record<string, string> = {
    '1': 'Unknown',
    '2': 'Charging',
    '3': 'Discharging',
    '4': 'Not Charging',
    '5': 'Full',
  };

  const tempNum = Number(tempRaw);
  const tempC = Number.isFinite(tempNum) && tempRaw !== 'Unknown' ? `${(tempNum / 10).toFixed(1)} °C` : 'Unknown';

  return {
    level: levelRaw !== 'Unknown' ? `${levelRaw}%` : 'Unknown',
    temp: tempC,
    health: healthMap[healthCode] ?? healthCode,
    status: statusMap[statusCode] ?? statusCode,
  };
}

export function parseFastbootGetvarAll(output: string, serial: string): FastbootInfo {
  const vars: Record<string, string> = {};
  for (const line of output.split(/\r?\n/)) {
    const cleaned = line.replace(/^\(bootloader\)\s*/i, '').trim();
    const idx = cleaned.indexOf(':');
    if (idx > 0) {
      const k = cleaned.slice(0, idx).trim().toLowerCase();
      const v = cleaned.slice(idx + 1).trim();
      if (!vars[k]) vars[k] = v;
    }
  }
  return {
    serial,
    product: vars['product'] ?? 'Unknown',
    variant: vars['variant'] ?? 'Unknown',
    bootloaderVersion: vars['version-bootloader'] ?? 'Unknown',
    basebandVersion: vars['version-baseband'] ?? 'Unknown',
    secure: vars['secure'] ?? 'Unknown',
    unlocked: vars['unlocked'] ?? 'Unknown',
    slotCount: vars['slot-count'] ?? '1',
    currentSlot: vars['current-slot'] ?? 'N/A',
    isUserspace: vars['is-userspace'] ?? 'no',
    antiRollback: vars['anti'] ?? vars['rollback_index'],
  };
}

export function parseDfPartitions(output: string): PartitionInfo[] {
  const lines = output.split(/\r?\n/).slice(1);
  const partitions: PartitionInfo[] = [];
  for (const raw of lines) {
    const line = raw.trim();
    if (!line) continue;
    const cols = line.split(/\s+/);
    if (cols.length < 6) continue;
    const [fs, sizeHuman, , , , mountPoint] = cols;
    const nameGuess = mountPoint === '/' ? 'system_root' : mountPoint.split('/').filter(Boolean).pop() ?? fs;
    const normalized = nameGuess.toLowerCase();
    partitions.push({
      name: nameGuess,
      mountPoint,
      fsType: fs,
      sizeHuman,
      blocks: '-',
      isCritical: CRITICAL_PARTITIONS.has(normalized),
    });
  }
  return partitions;
}

export function parsePackageList(allOutput: string, disabledOutput: string, systemOutput: string): AppPackageInfo[] {
  const extractSet = (text: string): Set<string> => {
    const set = new Set<string>();
    for (const line of text.split(/\r?\n/)) {
      const trimmed = line.trim();
      if (trimmed.startsWith('package:')) {
        set.add(trimmed.slice('package:'.length).trim());
      }
    }
    return set;
  };
  const all = extractSet(allOutput);
  const disabled = extractSet(disabledOutput);
  const system = extractSet(systemOutput);

  return Array.from(all)
    .sort((a, b) => a.localeCompare(b))
    .map((packageName) => ({
      packageName,
      isSystem: system.has(packageName),
      isEnabled: !disabled.has(packageName),
    }));
}
