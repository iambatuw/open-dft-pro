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
} from '../../shared/types';
import type { DiagnosticPreset } from '../../electron/deviceService';
import type { SafeActionRequest } from '../../electron/safety';

export interface DftApi {
  getToolsStatus: () => Promise<ToolAvailability>;
  listAdbDevices: () => Promise<AdbDevice[]>;
  listFastbootDevices: () => Promise<FastbootDevice[]>;
  listComPorts: () => Promise<ComPortInfo[]>;
  readDeviceInfo: (serial: string) => Promise<DeviceDetailedInfo>;
  readFastbootInfo: (serial: string) => Promise<FastbootInfo>;
  listPartitions: (serial: string) => Promise<PartitionInfo[]>;
  listPackages: (serial: string) => Promise<AppPackageInfo[]>;
  captureScreenshot: (serial: string) => Promise<{ ok: boolean; filePath?: string; error?: string }>;
  runDiagnostic: (serial: string, preset: DiagnosticPreset) => Promise<CommandExecutionResult>;
  previewAction: (req: SafeActionRequest) => Promise<CommandPreview>;
  executeAction: (req: SafeActionRequest, dryRun: boolean) => Promise<CommandExecutionResult>;
  pickFile: (filters: { name: string; extensions: string[] }[]) => Promise<string | null>;
  windowControl: (cmd: 'minimize' | 'maximize' | 'close') => void;
}

declare global {
  interface Window {
    dftApi?: DftApi;
  }
}
