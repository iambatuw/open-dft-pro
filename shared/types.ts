export type SafetyRiskLevel = 'safe' | 'caution' | 'high';

export type BrandTabId =
  | 'adb-general'
  | 'xiaomi'
  | 'samsung'
  | 'mediatek'
  | 'qualcomm'
  | 'unisoc'
  | 'apps-bloat'
  | 'partitions'
  | 'backup-restore'
  | 'ports-drivers';

export interface ToolAvailability {
  adbPath: string | null;
  fastbootPath: string | null;
  adbVersion: string | null;
  fastbootVersion: string | null;
}

export interface AdbDevice {
  serial: string;
  state: string;
  model?: string;
  product?: string;
  device?: string;
  transportId?: string;
}

export interface FastbootDevice {
  serial: string;
  mode: string;
}

export type ChipHint =
  | 'Xiaomi USB'
  | 'Qualcomm EDL'
  | 'MediaTek'
  | 'Samsung'
  | 'Unisoc'
  | 'ADB / Composite'
  | 'Serial / Unknown';

export interface ComPortInfo {
  port: string;
  name: string;
  pnpDeviceId: string;
  manufacturer: string;
  chipHint: ChipHint;
}

export interface DeviceDetailedInfo {
  serial: string;
  brand: string;
  manufacturer: string;
  model: string;
  marketName: string;
  codename: string;
  androidVersion: string;
  sdkVersion: string;
  securityPatch: string;
  buildId: string;
  abi: string;
  bootloader: string;
  verifiedBoot: string;
  selinux: string;
  encryption: string;
  batteryLevel: string;
  batteryTemp: string;
  batteryHealth: string;
  batteryStatus: string;
  storageSummary: string;
  ramTotal: string;
  rootStatus: string;
  simOperator: string;
  baseband?: string;
  imeiStatus?: string;
  miuiVersion?: string;
  oneUiVersion?: string;
}

export interface FastbootInfo {
  serial: string;
  product: string;
  variant: string;
  bootloaderVersion: string;
  basebandVersion: string;
  secure: string;
  unlocked: string;
  slotCount: string;
  currentSlot: string;
  isUserspace: string;
  antiRollback?: string;
}

export interface PartitionInfo {
  name: string;
  mountPoint: string;
  fsType: string;
  sizeHuman: string;
  blocks: string;
  isCritical: boolean;
}

export interface AppPackageInfo {
  packageName: string;
  isSystem: boolean;
  isEnabled: boolean;
}

export interface CommandPreview {
  binary: 'adb' | 'fastboot';
  args: string[];
  displayCommand: string;
  description: string;
  risk: SafetyRiskLevel;
  warnings: string[];
  requiresConfirmation: boolean;
  blocked?: boolean;
  blockReason?: string;
}

export interface CommandExecutionResult {
  ok: boolean;
  exitCode: number | null;
  stdout: string;
  stderr: string;
  command: string;
  dryRun: boolean;
  durationMs: number;
  error?: string;
}

export interface LogEntry {
  id: string;
  timestamp: string;
  level: 'INFO' | 'OK' | 'WARN' | 'ERR' | 'CMD';
  source: string;
  message: string;
}
