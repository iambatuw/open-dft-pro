import { contextBridge, ipcRenderer } from 'electron';
import type { DiagnosticPreset } from './deviceService';
import type { SafeActionRequest } from './safety';

contextBridge.exposeInMainWorld('dftApi', {
  getToolsStatus: () => ipcRenderer.invoke('tools:status'),
  listAdbDevices: () => ipcRenderer.invoke('devices:adb'),
  listFastbootDevices: () => ipcRenderer.invoke('devices:fastboot'),
  listComPorts: () => ipcRenderer.invoke('devices:ports'),
  readDeviceInfo: (serial: string) => ipcRenderer.invoke('device:info', serial),
  readFastbootInfo: (serial: string) => ipcRenderer.invoke('fastboot:info', serial),
  listPartitions: (serial: string) => ipcRenderer.invoke('device:partitions', serial),
  listPackages: (serial: string) => ipcRenderer.invoke('device:packages', serial),
  captureScreenshot: (serial: string) => ipcRenderer.invoke('device:screenshot', serial),
  runDiagnostic: (serial: string, preset: DiagnosticPreset) =>
    ipcRenderer.invoke('device:diagnostic', serial, preset),
  previewAction: (req: SafeActionRequest) => ipcRenderer.invoke('action:preview', req),
  executeAction: (req: SafeActionRequest, dryRun: boolean) =>
    ipcRenderer.invoke('action:execute', req, dryRun),
  pickFile: (filters: { name: string; extensions: string[] }[]) =>
    ipcRenderer.invoke('dialog:pickFile', filters),
  windowControl: (cmd: 'minimize' | 'maximize' | 'close') =>
    ipcRenderer.send('window:control', cmd),
});
