import { app, BrowserWindow, dialog, ipcMain } from 'electron';
import path from 'node:path';
import {
  captureScreenshot,
  executeSafeAction,
  getToolsStatus,
  listAdbDevices,
  listComPorts,
  listFastbootDevices,
  listPackages,
  listPartitions,
  previewAction,
  readDeviceDetailedInfo,
  readFastbootInfo,
  runReadOnlyDiagnostic,
  type DiagnosticPreset,
} from './deviceService';
import type { SafeActionRequest } from './safety';

let mainWindow: BrowserWindow | null = null;

function createWindow() {
  mainWindow = new BrowserWindow({
    width: 1360,
    height: 860,
    minWidth: 1120,
    minHeight: 720,
    frame: false,
    backgroundColor: '#0a0e17',
    webPreferences: {
      preload: path.join(__dirname, 'preload.js'),
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: false,
    },
  });

  if (process.env.VITE_DEV_SERVER_URL) {
    mainWindow.loadURL(process.env.VITE_DEV_SERVER_URL);
  } else if (!app.isPackaged) {
    mainWindow.loadURL('http://localhost:5173');
  } else {
    mainWindow.loadFile(path.join(__dirname, '../dist/index.html'));
  }
}

app.whenReady().then(() => {
  createWindow();

  ipcMain.on('window:control', (_e, cmd: 'minimize' | 'maximize' | 'close') => {
    if (!mainWindow) return;
    if (cmd === 'minimize') mainWindow.minimize();
    else if (cmd === 'maximize') {
      if (mainWindow.isMaximized()) mainWindow.unmaximize();
      else mainWindow.maximize();
    } else if (cmd === 'close') mainWindow.close();
  });

  ipcMain.handle('tools:status', () => getToolsStatus());
  ipcMain.handle('devices:adb', () => listAdbDevices());
  ipcMain.handle('devices:fastboot', () => listFastbootDevices());
  ipcMain.handle('devices:ports', () => listComPorts());
  ipcMain.handle('device:info', (_e, serial: string) => readDeviceDetailedInfo(serial));
  ipcMain.handle('fastboot:info', (_e, serial: string) => readFastbootInfo(serial));
  ipcMain.handle('device:partitions', (_e, serial: string) => listPartitions(serial));
  ipcMain.handle('device:packages', (_e, serial: string) => listPackages(serial));
  ipcMain.handle('device:screenshot', (_e, serial: string) => {
    const outDir = path.join(app.getPath('pictures'), 'OpenDFT-Pro');
    return captureScreenshot(serial, outDir);
  });
  ipcMain.handle('device:diagnostic', (_e, serial: string, preset: DiagnosticPreset) =>
    runReadOnlyDiagnostic(serial, preset)
  );
  ipcMain.handle('action:preview', (_e, req: SafeActionRequest) => previewAction(req));
  ipcMain.handle('action:execute', (_e, req: SafeActionRequest, dryRun: boolean) =>
    executeSafeAction(req, dryRun)
  );
  ipcMain.handle('dialog:pickFile', async (_e, filters: { name: string; extensions: string[] }[]) => {
    if (!mainWindow) return null;
    const res = await dialog.showOpenDialog(mainWindow, {
      properties: ['openFile'],
      filters,
    });
    if (res.canceled || res.filePaths.length === 0) return null;
    return res.filePaths[0];
  });

  app.on('activate', () => {
    if (BrowserWindow.getAllWindows().length === 0) createWindow();
  });
});

app.on('window-all-closed', () => {
  if (process.platform !== 'darwin') app.quit();
});
