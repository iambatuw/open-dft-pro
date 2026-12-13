import { useCallback, useEffect, useMemo, useState } from 'react';
import {
  Activity,
  AppWindow,
  BatteryCharging,
  Camera,
  CheckCircle2,
  Cpu,
  Download,
  FileArchive,
  HardDrive,
  Info,
  Lock,
  Minus,
  Package,
  Play,
  Power,
  RefreshCw,
  RotateCcw,
  Search,
  ShieldAlert,
  ShieldCheck,
  Smartphone,
  Square,
  Terminal,
  Trash2,
  Usb,
  Wrench,
  X,
} from 'lucide-react';
import type {
  AdbDevice,
  AppPackageInfo,
  BrandTabId,
  CommandPreview,
  ComPortInfo,
  DeviceDetailedInfo,
  FastbootDevice,
  FastbootInfo,
  LogEntry,
  PartitionInfo,
  ToolAvailability,
} from '../shared/types';
import type { DiagnosticPreset } from '../electron/deviceService';
import type { SafeActionRequest } from '../electron/safety';
import { ConfirmModal } from './components/ConfirmModal';

const TABS: { id: BrandTabId; label: string }[] = [
  { id: 'adb-general', label: 'ADB / General' },
  { id: 'xiaomi', label: 'Xiaomi' },
  { id: 'samsung', label: 'Samsung' },
  { id: 'mediatek', label: 'MediaTek' },
  { id: 'qualcomm', label: 'Qualcomm EDL' },
  { id: 'unisoc', label: 'Unisoc' },
  { id: 'apps-bloat', label: 'Apps & Bloat' },
  { id: 'partitions', label: 'Partitions' },
  { id: 'ports-drivers', label: 'Ports & USB' },
];

function nowTime(): string {
  return new Date().toLocaleTimeString('en-GB', { hour12: false });
}

export default function App() {
  const api = window.dftApi;

  const [activeTab, setActiveTab] = useState<BrandTabId>('adb-general');
  const [dryRun, setDryRun] = useState<boolean>(true);
  const [autoPoll, setAutoPoll] = useState<boolean>(true);
  const [maskSerial, setMaskSerial] = useState<boolean>(false);

  const [tools, setTools] = useState<ToolAvailability>({
    adbPath: null,
    fastbootPath: null,
    adbVersion: null,
    fastbootVersion: null,
  });

  const [adbDevices, setAdbDevices] = useState<AdbDevice[]>([]);
  const [fastbootDevices, setFastbootDevices] = useState<FastbootDevice[]>([]);
  const [comPorts, setComPorts] = useState<ComPortInfo[]>([]);

  const [selectedAdbSerial, setSelectedAdbSerial] = useState<string>('');
  const [selectedFastbootSerial, setSelectedFastbootSerial] = useState<string>('');

  const [deviceInfo, setDeviceInfo] = useState<DeviceDetailedInfo | null>(null);
  const [fastbootInfo, setFastbootInfo] = useState<FastbootInfo | null>(null);
  const [partitions, setPartitions] = useState<PartitionInfo[]>([]);
  const [packages, setPackages] = useState<AppPackageInfo[]>([]);
  const [pkgSearch, setPkgSearch] = useState('');
  const [pkgFilter, setPkgFilter] = useState<'all' | 'user' | 'system' | 'disabled'>('all');

  const [flashPart, setFlashPart] = useState('boot');
  const [flashImgPath, setFlashImgPath] = useState('');
  const [erasePart, setErasePart] = useState('cache');

  const [busy, setBusy] = useState(false);
  const [pendingAction, setPendingAction] = useState<{
    req: SafeActionRequest;
    preview: CommandPreview;
  } | null>(null);

  const [logs, setLogs] = useState<LogEntry[]>([
    {
      id: 'init-1',
      timestamp: nowTime(),
      level: 'INFO',
      source: 'SYSTEM',
      message: 'OpenDFT Pro initialized. Safe Dry-Run Mode is ENABLED by default.',
    },
  ]);

  const addLog = useCallback((level: LogEntry['level'], source: string, message: string) => {
    setLogs((prev) => [
      ...prev.slice(-249),
      {
        id: `${Date.now()}-${Math.random().toString(36).slice(2, 7)}`,
        timestamp: nowTime(),
        level,
        source,
        message,
      },
    ]);
  }, []);

  const refreshDevices = useCallback(async () => {
    if (!api) return;
    try {
      const [adbList, fbList, ports] = await Promise.all([
        api.listAdbDevices(),
        api.listFastbootDevices(),
        api.listComPorts(),
      ]);
      setAdbDevices(adbList);
      setFastbootDevices(fbList);
      setComPorts(ports);

      if (adbList.length > 0 && !adbList.some((d) => d.serial === selectedAdbSerial)) {
        setSelectedAdbSerial(adbList[0].serial);
      } else if (adbList.length === 0) {
        setSelectedAdbSerial('');
      }

      if (fbList.length > 0 && !fbList.some((d) => d.serial === selectedFastbootSerial)) {
        setSelectedFastbootSerial(fbList[0].serial);
      } else if (fbList.length === 0) {
        setSelectedFastbootSerial('');
      }
    } catch (err) {
      addLog('ERR', 'SCAN', `Device scan error: ${(err as Error).message}`);
    }
  }, [api, addLog, selectedAdbSerial, selectedFastbootSerial]);

  useEffect(() => {
    if (!api) {
      addLog('WARN', 'BRIDGE', 'Electron IPC bridge not detected (running in browser preview).');
      return;
    }
    api.getToolsStatus().then((status) => {
      setTools(status);
      if (status.adbPath) {
        addLog('OK', 'ENGINE', `ADB ready: ${status.adbVersion}`);
      } else {
        addLog('WARN', 'ENGINE', 'ADB binary not found in SDK Platform-Tools or PATH.');
      }
      if (status.fastbootPath) {
        addLog('OK', 'ENGINE', `Fastboot ready: ${status.fastbootVersion}`);
      }
    });
    refreshDevices();
  }, [api, addLog, refreshDevices]);

  useEffect(() => {
    if (!autoPoll || !api) return;
    const timer = setInterval(() => {
      refreshDevices();
    }, 3500);
    return () => clearInterval(timer);
  }, [autoPoll, api, refreshDevices]);

  const runActionWithSafety = async (req: SafeActionRequest) => {
    if (!api) return;
    const preview = await api.previewAction(req);
    if (preview.requiresConfirmation || preview.blocked) {
      setPendingAction({ req, preview });
      return;
    }
    await executeConfirmedAction(req, preview);
  };

  const executeConfirmedAction = async (req: SafeActionRequest, preview: CommandPreview) => {
    if (!api) return;
    setPendingAction(null);
    setBusy(true);
    addLog('CMD', preview.binary.toUpperCase(), preview.displayCommand);
    try {
      const res = await api.executeAction(req, dryRun);
      if (res.ok) {
        addLog(
          res.dryRun ? 'INFO' : 'OK',
          preview.binary.toUpperCase(),
          `${res.stdout.trim() || 'Completed'} (${res.durationMs}ms)`
        );
      } else {
        addLog(
          'ERR',
          preview.binary.toUpperCase(),
          res.error || res.stderr || 'Operation failed'
        );
      }
      await refreshDevices();
    } finally {
      setBusy(false);
    }
  };

  const handleReadAdbInfo = async () => {
    if (!api || !selectedAdbSerial) {
      addLog('WARN', 'ADB', 'No authorized ADB device selected.');
      return;
    }
    setBusy(true);
    addLog('CMD', 'ADB', `adb -s ${selectedAdbSerial} shell getprop & dumpsys battery`);
    try {
      const info = await api.readDeviceInfo(selectedAdbSerial);
      setDeviceInfo(info);
      addLog('OK', 'ADB', `Read info: ${info.brand} ${info.model} (Android ${info.androidVersion})`);
    } catch (err) {
      addLog('ERR', 'ADB', (err as Error).message);
    } finally {
      setBusy(false);
    }
  };

  const handleReadFastbootInfo = async () => {
    if (!api || !selectedFastbootSerial) {
      addLog('WARN', 'FASTBOOT', 'No Fastboot device selected.');
      return;
    }
    setBusy(true);
    addLog('CMD', 'FASTBOOT', `fastboot -s ${selectedFastbootSerial} getvar all`);
    try {
      const info = await api.readFastbootInfo(selectedFastbootSerial);
      setFastbootInfo(info);
      addLog('OK', 'FASTBOOT', `Product: ${info.product}, Unlocked: ${info.unlocked}, Slot: ${info.currentSlot}`);
    } catch (err) {
      addLog('ERR', 'FASTBOOT', (err as Error).message);
    } finally {
      setBusy(false);
    }
  };

  const handleLoadPartitions = async () => {
    if (!api || !selectedAdbSerial) {
      addLog('WARN', 'ADB', 'Select an ADB device first.');
      return;
    }
    setBusy(true);
    try {
      const list = await api.listPartitions(selectedAdbSerial);
      setPartitions(list);
      addLog('OK', 'PARTITIONS', `Loaded ${list.length} mounted partitions (read-only).`);
    } finally {
      setBusy(false);
    }
  };

  const handleLoadPackages = async () => {
    if (!api || !selectedAdbSerial) {
      addLog('WARN', 'ADB', 'Select an ADB device first.');
      return;
    }
    setBusy(true);
    addLog('CMD', 'ADB', `adb -s ${selectedAdbSerial} shell pm list packages`);
    try {
      const list = await api.listPackages(selectedAdbSerial);
      setPackages(list);
      addLog('OK', 'PACKAGES', `Loaded ${list.length} packages.`);
    } finally {
      setBusy(false);
    }
  };

  const handleScreenshot = async () => {
    if (!api || !selectedAdbSerial) return;
    setBusy(true);
    try {
      const res = await api.captureScreenshot(selectedAdbSerial);
      if (res.ok) addLog('OK', 'SCREENSHOT', `Saved to ${res.filePath}`);
      else addLog('ERR', 'SCREENSHOT', res.error ?? 'Failed');
    } finally {
      setBusy(false);
    }
  };

  const handleDiagnostic = async (preset: DiagnosticPreset) => {
    if (!api || !selectedAdbSerial) {
      addLog('WARN', 'DIAG', 'Select an ADB device first.');
      return;
    }
    setBusy(true);
    try {
      const res = await api.runDiagnostic(selectedAdbSerial, preset);
      addLog('CMD', 'DIAG', res.command);
      if (res.ok) {
        const lines = res.stdout.trim().split(/\r?\n/).slice(0, 18).join('\n');
        addLog('OK', 'DIAG', lines || '(empty output)');
      } else {
        addLog('ERR', 'DIAG', res.error || res.stderr || 'Failed');
      }
    } finally {
      setBusy(false);
    }
  };

  const handleInstallApk = async () => {
    if (!api || !selectedAdbSerial) return;
    const picked = await api.pickFile([{ name: 'Android APK', extensions: ['apk'] }]);
    if (!picked) return;
    await runActionWithSafety({ kind: 'adb-install-apk', serial: selectedAdbSerial, apkPath: picked });
  };

  const handleSideloadZip = async () => {
    if (!api || !selectedAdbSerial) return;
    const picked = await api.pickFile([{ name: 'OTA Update ZIP', extensions: ['zip'] }]);
    if (!picked) return;
    await runActionWithSafety({ kind: 'adb-sideload', serial: selectedAdbSerial, zipPath: picked });
  };

  const filteredPackages = useMemo(() => {
    return packages.filter((p) => {
      if (pkgFilter === 'user' && p.isSystem) return false;
      if (pkgFilter === 'system' && !p.isSystem) return false;
      if (pkgFilter === 'disabled' && p.isEnabled) return false;
      if (pkgSearch && !p.packageName.toLowerCase().includes(pkgSearch.toLowerCase())) return false;
      return true;
    });
  }, [packages, pkgFilter, pkgSearch]);

  const formatSerial = (s: string) => {
    if (!maskSerial || s.length <= 4) return s;
    return `${s.slice(0, 2)}****${s.slice(-2)}`;
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', height: '100vh', background: '#070b12' }}>
      {/* TOP TITLEBAR */}
      <header
        className="drag-region"
        style={{
          height: 42,
          background: 'linear-gradient(90deg, #0b1220 0%, #0f192b 50%, #0b1220 100%)',
          borderBottom: '1px solid #1e293b',
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          padding: '0 12px',
          flexShrink: 0,
        }}
      >
        <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
          <div
            style={{
              width: 24,
              height: 24,
              borderRadius: 4,
              background: 'linear-gradient(135deg, #0ea5e9, #0284c7)',
              display: 'flex',
              alignItems: 'center',
              justifyContent: 'center',
              fontWeight: 800,
              fontSize: 12,
              color: '#fff',
            }}
          >
            DF
          </div>
          <span style={{ fontWeight: 800, fontSize: 14, letterSpacing: '0.04em', color: '#f8fafc' }}>
            OPEN<span style={{ color: '#38bdf8' }}>DFT</span> PRO
          </span>
          <span
            style={{
              fontSize: 10,
              padding: '2px 6px',
              borderRadius: 3,
              background: '#0f2942',
              border: '1px solid #0284c7',
              color: '#7dd3fc',
              fontWeight: 700,
            }}
          >
            v1.0.0 SAFE SUITE
          </span>
        </div>

        <div className="no-drag" style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
          <button
            onClick={() => {
              const next = !dryRun;
              setDryRun(next);
              addLog(
                next ? 'INFO' : 'WARN',
                'SAFETY',
                next
                  ? 'Safe Dry-Run Mode ENABLED. Actions will be simulated.'
                  : 'LIVE DEVICE MODE ENABLED. Confirmed commands will execute on connected hardware.'
              );
            }}
            className={dryRun ? 'dft-btn dft-btn-emerald' : 'dft-btn dft-btn-amber'}
            style={{ padding: '4px 10px', fontSize: 11 }}
            title="Toggle between Dry-Run simulation and Live hardware execution"
          >
            {dryRun ? <ShieldCheck size={14} /> : <ShieldAlert size={14} />}
            {dryRun ? 'SAFE DRY-RUN: ON' : 'LIVE DEVICE MODE'}
          </button>

          <button
            onClick={() => setMaskSerial((v) => !v)}
            className="dft-btn"
            style={{ padding: '4px 8px', fontSize: 11 }}
            title="Hide/Show device serial numbers"
          >
            {maskSerial ? 'Serials: Hidden' : 'Serials: Visible'}
          </button>

          <div style={{ display: 'flex', alignItems: 'center', gap: 2, marginLeft: 6 }}>
            <button
              className="dft-btn"
              style={{ padding: '4px 7px', border: 'none', background: 'transparent' }}
              onClick={() => api?.windowControl('minimize')}
              aria-label="Minimize"
            >
              <Minus size={14} />
            </button>
            <button
              className="dft-btn"
              style={{ padding: '4px 7px', border: 'none', background: 'transparent' }}
              onClick={() => api?.windowControl('maximize')}
              aria-label="Maximize"
            >
              <Square size={12} />
            </button>
            <button
              className="dft-btn"
              style={{ padding: '4px 7px', border: 'none', background: 'transparent', color: '#f87171' }}
              onClick={() => api?.windowControl('close')}
              aria-label="Close"
            >
              <X size={14} />
            </button>
          </div>
        </div>
      </header>

      {/* BRAND / MODULE TAB STRIP */}
      <nav
        style={{
          display: 'flex',
          alignItems: 'center',
          gap: 4,
          padding: '6px 12px',
          background: '#0b111c',
          borderBottom: '1px solid #1e293b',
          overflowX: 'auto',
          flexShrink: 0,
        }}
      >
        {TABS.map((tab) => {
          const active = activeTab === tab.id;
          return (
            <button
              key={tab.id}
              onClick={() => setActiveTab(tab.id)}
              style={{
                padding: '6px 12px',
                borderRadius: 4,
                border: active ? '1px solid #0ea5e9' : '1px solid transparent',
                background: active ? 'linear-gradient(180deg, #0c2d48 0%, #091e32 100%)' : 'transparent',
                color: active ? '#38bdf8' : '#94a3b8',
                fontWeight: active ? 700 : 600,
                fontSize: 12,
                cursor: 'pointer',
                whiteSpace: 'nowrap',
              }}
            >
              {tab.label}
            </button>
          );
        })}
      </nav>

      {/* MAIN WORKSPACE */}
      <div style={{ display: 'flex', flex: 1, minHeight: 0 }}>
        {/* LEFT SIDEBAR: DEVICES & PORTS */}
        <aside
          style={{
            width: 270,
            background: '#0a0f19',
            borderRight: '1px solid #1e293b',
            display: 'flex',
            flexDirection: 'column',
            padding: 10,
            gap: 10,
            overflowY: 'auto',
            flexShrink: 0,
          }}
        >
          {/* Engine Status */}
          <div className="dft-card">
            <div className="dft-card-header">
              <span>SDK Engine</span>
              <button
                onClick={refreshDevices}
                style={{ background: 'transparent', border: 'none', color: '#38bdf8', cursor: 'pointer' }}
                title="Refresh devices & ports"
              >
                <RefreshCw size={13} />
              </button>
            </div>
            <div style={{ padding: 10, display: 'flex', flexDirection: 'column', gap: 6, fontSize: 11 }}>
              <div style={{ display: 'flex', justifyContent: 'space-between' }}>
                <span style={{ color: '#94a3b8' }}>ADB Binary</span>
                <span style={{ color: tools.adbPath ? '#34d399' : '#f87171', fontWeight: 700 }}>
                  {tools.adbPath ? 'READY' : 'MISSING'}
                </span>
              </div>
              <div style={{ display: 'flex', justifyContent: 'space-between' }}>
                <span style={{ color: '#94a3b8' }}>Fastboot Binary</span>
                <span style={{ color: tools.fastbootPath ? '#34d399' : '#f87171', fontWeight: 700 }}>
                  {tools.fastbootPath ? 'READY' : 'MISSING'}
                </span>
              </div>
              <label style={{ display: 'flex', alignItems: 'center', gap: 6, marginTop: 2, color: '#94a3b8', cursor: 'pointer' }}>
                <input type="checkbox" checked={autoPoll} onChange={(e) => setAutoPoll(e.target.checked)} />
                Auto-scan USB & Ports (3.5s)
              </label>
            </div>
          </div>

          {/* ADB Devices */}
          <div className="dft-card">
            <div className="dft-card-header">
              <span>ADB Devices ({adbDevices.length})</span>
              <Smartphone size={13} />
            </div>
            <div style={{ padding: 8, display: 'flex', flexDirection: 'column', gap: 6 }}>
              {adbDevices.length === 0 ? (
                <div style={{ color: '#64748b', fontSize: 11, padding: 4 }}>
                  No ADB device detected. Enable USB Debugging on phone.
                </div>
              ) : (
                adbDevices.map((d) => {
                  const selected = d.serial === selectedAdbSerial;
                  return (
                    <button
                      key={d.serial}
                      onClick={() => setSelectedAdbSerial(d.serial)}
                      style={{
                        textAlign: 'left',
                        padding: 8,
                        borderRadius: 4,
                        border: selected ? '1px solid #0ea5e9' : '1px solid #1e293b',
                        background: selected ? '#0d2238' : '#0d131f',
                        color: '#e2e8f0',
                        cursor: 'pointer',
                      }}
                    >
                      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                        <span className="mono" style={{ fontSize: 11, fontWeight: 700 }}>
                          {formatSerial(d.serial)}
                        </span>
                        <span
                          style={{
                            fontSize: 10,
                            padding: '1px 5px',
                            borderRadius: 3,
                            background: d.state === 'device' ? '#064e3b' : '#78350f',
                            color: d.state === 'device' ? '#6ee7b7' : '#fcd34d',
                          }}
                        >
                          {d.state}
                        </span>
                      </div>
                      {d.model && (
                        <div style={{ fontSize: 11, color: '#94a3b8', marginTop: 2 }}>{d.model}</div>
                      )}
                    </button>
                  );
                })
              )}
            </div>
          </div>

          {/* Fastboot Devices */}
          <div className="dft-card">
            <div className="dft-card-header">
              <span>Fastboot ({fastbootDevices.length})</span>
              <Wrench size={13} />
            </div>
            <div style={{ padding: 8, display: 'flex', flexDirection: 'column', gap: 6 }}>
              {fastbootDevices.length === 0 ? (
                <div style={{ color: '#64748b', fontSize: 11, padding: 4 }}>No Fastboot device connected.</div>
              ) : (
                fastbootDevices.map((d) => (
                  <button
                    key={d.serial}
                    onClick={() => setSelectedFastbootSerial(d.serial)}
                    style={{
                      textAlign: 'left',
                      padding: 8,
                      borderRadius: 4,
                      border: d.serial === selectedFastbootSerial ? '1px solid #f59e0b' : '1px solid #1e293b',
                      background: d.serial === selectedFastbootSerial ? '#271a07' : '#0d131f',
                      color: '#e2e8f0',
                      cursor: 'pointer',
                    }}
                  >
                    <div className="mono" style={{ fontSize: 11, fontWeight: 700 }}>
                      {formatSerial(d.serial)}
                    </div>
                    <div style={{ fontSize: 10, color: '#fbbf24' }}>{d.mode}</div>
                  </button>
                ))
              )}
            </div>
          </div>

          {/* COM / USB Ports Mini */}
          <div className="dft-card">
            <div className="dft-card-header">
              <span>COM / USB Ports ({comPorts.length})</span>
              <Usb size={13} />
            </div>
            <div style={{ padding: 8, display: 'flex', flexDirection: 'column', gap: 5 }}>
              {comPorts.length === 0 ? (
                <div style={{ color: '#64748b', fontSize: 11, padding: 4 }}>No diagnostic COM ports active.</div>
              ) : (
                comPorts.slice(0, 6).map((p, i) => (
                  <div
                    key={`${p.port}-${i}`}
                    style={{
                      padding: 6,
                      borderRadius: 4,
                      background: '#0d131f',
                      border: '1px solid #1e293b',
                      fontSize: 11,
                    }}
                  >
                    <div style={{ display: 'flex', justifyContent: 'space-between', fontWeight: 700 }}>
                      <span style={{ color: '#38bdf8' }}>{p.port}</span>
                      <span style={{ color: '#94a3b8', fontSize: 10 }}>{p.chipHint}</span>
                    </div>
                    <div style={{ color: '#cbd5e1', fontSize: 10, marginTop: 2, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                      {p.name}
                    </div>
                  </div>
                ))
              )}
            </div>
          </div>
        </aside>

        {/* CENTER CONTENT + BOTTOM CONSOLE */}
        <div style={{ flex: 1, display: 'flex', flexDirection: 'column', minWidth: 0 }}>
          <main style={{ flex: 1, padding: 12, overflowY: 'auto', display: 'flex', flexDirection: 'column', gap: 12 }}>
            {/* TAB: ADB / GENERAL */}
            {(activeTab === 'adb-general' || activeTab === 'samsung') && (
              <>
                <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(280px, 1fr))', gap: 12 }}>
                  <div className="dft-card">
                    <div className="dft-card-header">
                      <span>{activeTab === 'samsung' ? 'Samsung / ADB Diagnostics' : 'ADB Service Operations'}</span>
                      <Activity size={14} />
                    </div>
                    <div style={{ padding: 12, display: 'flex', flexWrap: 'wrap', gap: 8 }}>
                      <button className="dft-btn dft-btn-primary" disabled={!selectedAdbSerial || busy} onClick={handleReadAdbInfo}>
                        <Info size={14} /> Read Device Info
                      </button>
                      <button className="dft-btn" disabled={!selectedAdbSerial || busy} onClick={handleScreenshot}>
                        <Camera size={14} /> Screenshot
                      </button>
                      <button className="dft-btn" disabled={!selectedAdbSerial || busy} onClick={handleInstallApk}>
                        <Package size={14} /> Install APK
                      </button>
                      <button className="dft-btn dft-btn-amber" disabled={!selectedAdbSerial || busy} onClick={handleSideloadZip}>
                        <FileArchive size={14} /> Sideload OTA ZIP
                      </button>
                    </div>
                  </div>

                  <div className="dft-card">
                    <div className="dft-card-header">
                      <span>Reboot & Mode Switch</span>
                      <Power size={14} />
                    </div>
                    <div style={{ padding: 12, display: 'flex', flexWrap: 'wrap', gap: 8 }}>
                      <button
                        className="dft-btn"
                        disabled={!selectedAdbSerial || busy}
                        onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'normal' })}
                      >
                        <RotateCcw size={13} /> Reboot Normal
                      </button>
                      <button
                        className="dft-btn"
                        disabled={!selectedAdbSerial || busy}
                        onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'recovery' })}
                      >
                        Recovery
                      </button>
                      <button
                        className="dft-btn"
                        disabled={!selectedAdbSerial || busy}
                        onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'bootloader' })}
                      >
                        Bootloader
                      </button>
                      {activeTab === 'samsung' ? (
                        <button
                          className="dft-btn dft-btn-amber"
                          disabled={!selectedAdbSerial || busy}
                          onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'bootloader' })}
                        >
                          Download Mode (Odin)
                        </button>
                      ) : (
                        <button
                          className="dft-btn dft-btn-amber"
                          disabled={!selectedAdbSerial || busy}
                          onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'edl' })}
                        >
                          EDL (9008)
                        </button>
                      )}
                    </div>
                  </div>

                  <div className="dft-card">
                    <div className="dft-card-header">
                      <span>Read-Only Telemetry & Logs</span>
                      <BatteryCharging size={14} />
                    </div>
                    <div style={{ padding: 12, display: 'flex', flexWrap: 'wrap', gap: 8 }}>
                      <button className="dft-btn" disabled={!selectedAdbSerial || busy} onClick={() => handleDiagnostic('battery-stats')}>
                        Battery Health
                      </button>
                      <button className="dft-btn" disabled={!selectedAdbSerial || busy} onClick={() => handleDiagnostic('memory-info')}>
                        RAM / MemInfo
                      </button>
                      <button className="dft-btn" disabled={!selectedAdbSerial || busy} onClick={() => handleDiagnostic('cpu-info')}>
                        CPU Info
                      </button>
                      <button className="dft-btn" disabled={!selectedAdbSerial || busy} onClick={() => handleDiagnostic('network-info')}>
                        Network / IP
                      </button>
                      <button className="dft-btn" disabled={!selectedAdbSerial || busy} onClick={() => handleDiagnostic('logcat-tail')}>
                        Logcat (Last 150)
                      </button>
                    </div>
                  </div>
                </div>

                {/* DEVICE TELEMETRY TABLE */}
                <div className="dft-card">
                  <div className="dft-card-header">
                    <span>Device Telemetry Output</span>
                    <span style={{ color: '#64748b', fontWeight: 500 }}>
                      {deviceInfo ? `${deviceInfo.brand} ${deviceInfo.model}` : 'Click "Read Device Info"'}
                    </span>
                  </div>
                  <div style={{ padding: 12 }}>
                    {!deviceInfo ? (
                      <div style={{ color: '#64748b', fontSize: 12 }}>
                        Connect an Android device with USB Debugging enabled and click <b>Read Device Info</b>.
                      </div>
                    ) : (
                      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(230px, 1fr))', gap: 8 }}>
                        {[
                          ['Brand / OEM', `${deviceInfo.brand} (${deviceInfo.manufacturer})`],
                          ['Model / Market', `${deviceInfo.model} / ${deviceInfo.marketName}`],
                          ['Codename', deviceInfo.codename],
                          ['Android / SDK', `Android ${deviceInfo.androidVersion} (API ${deviceInfo.sdkVersion})`],
                          ['Security Patch', deviceInfo.securityPatch],
                          ['Build ID', deviceInfo.buildId],
                          ['CPU ABI', deviceInfo.abi],
                          ['Bootloader', deviceInfo.bootloader],
                          ['Verified Boot', deviceInfo.verifiedBoot],
                          ['SELinux / Crypto', `${deviceInfo.selinux} / ${deviceInfo.encryption}`],
                          ['Battery', `${deviceInfo.batteryLevel} (${deviceInfo.batteryStatus}, ${deviceInfo.batteryTemp}, ${deviceInfo.batteryHealth})`],
                          ['RAM / Storage', `${deviceInfo.ramTotal} | ${deviceInfo.storageSummary}`],
                          ['Root Check', deviceInfo.rootStatus],
                          ['SIM Operator', deviceInfo.simOperator],
                          ...(deviceInfo.miuiVersion ? [['MIUI / HyperOS', deviceInfo.miuiVersion]] : []),
                          ...(deviceInfo.oneUiVersion ? [['One UI Version', deviceInfo.oneUiVersion]] : []),
                        ].map(([k, v]) => (
                          <div
                            key={k}
                            style={{
                              background: '#0a0f19',
                              border: '1px solid #1e293b',
                              borderRadius: 4,
                              padding: '7px 10px',
                            }}
                          >
                            <div style={{ fontSize: 10, color: '#64748b', textTransform: 'uppercase' }}>{k}</div>
                            <div className="mono" style={{ fontSize: 12, color: '#e2e8f0', marginTop: 2, wordBreak: 'break-word' }}>
                              {v}
                            </div>
                          </div>
                        ))}
                      </div>
                    )}
                  </div>
                </div>
              </>
            )}

            {/* TAB: XIAOMI / FASTBOOT */}
            {activeTab === 'xiaomi' && (
              <>
                <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(290px, 1fr))', gap: 12 }}>
                  <div className="dft-card">
                    <div className="dft-card-header">
                      <span>Xiaomi Fastboot & Anti-Rollback</span>
                      <Wrench size={14} />
                    </div>
                    <div style={{ padding: 12, display: 'flex', flexWrap: 'wrap', gap: 8 }}>
                      <button className="dft-btn dft-btn-primary" disabled={!selectedFastbootSerial || busy} onClick={handleReadFastbootInfo}>
                        <Info size={14} /> Read Fastboot Vars
                      </button>
                      <button
                        className="dft-btn"
                        disabled={!selectedFastbootSerial || busy}
                        onClick={() => runActionWithSafety({ kind: 'fastboot-reboot', serial: selectedFastbootSerial, mode: 'normal' })}
                      >
                        Reboot System
                      </button>
                      <button
                        className="dft-btn"
                        disabled={!selectedFastbootSerial || busy}
                        onClick={() => runActionWithSafety({ kind: 'fastboot-reboot', serial: selectedFastbootSerial, mode: 'fastbootd' })}
                      >
                        Reboot FastbootD
                      </button>
                      <button
                        className="dft-btn"
                        disabled={!selectedFastbootSerial || busy}
                        onClick={() => runActionWithSafety({ kind: 'fastboot-reboot', serial: selectedFastbootSerial, mode: 'recovery' })}
                      >
                        Reboot Recovery
                      </button>
                    </div>
                  </div>

                  <div className="dft-card">
                    <div className="dft-card-header">
                      <span>A/B Slot & Safe Partition Flash</span>
                      <Lock size={14} />
                    </div>
                    <div style={{ padding: 12, display: 'flex', flexDirection: 'column', gap: 10 }}>
                      <div style={{ display: 'flex', gap: 8 }}>
                        <button
                          className="dft-btn"
                          disabled={!selectedFastbootSerial || busy}
                          onClick={() => runActionWithSafety({ kind: 'fastboot-set-slot', serial: selectedFastbootSerial, slot: 'a' })}
                        >
                          Set Active Slot A
                        </button>
                        <button
                          className="dft-btn"
                          disabled={!selectedFastbootSerial || busy}
                          onClick={() => runActionWithSafety({ kind: 'fastboot-set-slot', serial: selectedFastbootSerial, slot: 'b' })}
                        >
                          Set Active Slot B
                        </button>
                      </div>

                      <div style={{ display: 'flex', gap: 6, alignItems: 'center', flexWrap: 'wrap' }}>
                        <select
                          className="dft-input"
                          value={flashPart}
                          onChange={(e) => setFlashPart(e.target.value)}
                        >
                          <option value="boot">boot</option>
                          <option value="init_boot">init_boot</option>
                          <option value="recovery">recovery</option>
                          <option value="vbmeta">vbmeta</option>
                          <option value="dtbo">dtbo</option>
                          <option value="super">super</option>
                        </select>
                        <input
                          className="dft-input"
                          style={{ flex: 1, minWidth: 140 }}
                          placeholder="Select .img file..."
                          value={flashImgPath}
                          readOnly
                        />
                        <button
                          className="dft-btn"
                          onClick={async () => {
                            const f = await api?.pickFile([{ name: 'Partition Image', extensions: ['img'] }]);
                            if (f) setFlashImgPath(f);
                          }}
                        >
                          Browse
                        </button>
                        <button
                          className="dft-btn dft-btn-amber"
                          disabled={!selectedFastbootSerial || !flashImgPath || busy}
                          onClick={() =>
                            runActionWithSafety({
                              kind: 'fastboot-flash',
                              serial: selectedFastbootSerial,
                              partition: flashPart,
                              imagePath: flashImgPath,
                            })
                          }
                        >
                          <Play size={13} /> Flash
                        </button>
                      </div>
                    </div>
                  </div>
                </div>

                {fastbootInfo && (
                  <div className="dft-card">
                    <div className="dft-card-header">
                      <span>Fastboot Device Variables</span>
                      <span className="mono">{formatSerial(fastbootInfo.serial)}</span>
                    </div>
                    <div style={{ padding: 12, display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(210px, 1fr))', gap: 8 }}>
                      {[
                        ['Product', fastbootInfo.product],
                        ['Variant', fastbootInfo.variant],
                        ['Bootloader Unlocked', fastbootInfo.unlocked],
                        ['Secure Boot', fastbootInfo.secure],
                        ['Bootloader Ver', fastbootInfo.bootloaderVersion],
                        ['Baseband Ver', fastbootInfo.basebandVersion],
                        ['Slot Count', fastbootInfo.slotCount],
                        ['Current Slot', fastbootInfo.currentSlot],
                        ['Userspace FastbootD', fastbootInfo.isUserspace],
                        ['Anti-Rollback', fastbootInfo.antiRollback ?? 'N/A'],
                      ].map(([k, v]) => (
                        <div key={k} style={{ background: '#0a0f19', border: '1px solid #1e293b', borderRadius: 4, padding: '7px 10px' }}>
                          <div style={{ fontSize: 10, color: '#64748b' }}>{k}</div>
                          <div className="mono" style={{ fontSize: 12, color: '#e2e8f0', marginTop: 2 }}>{v}</div>
                        </div>
                      ))}
                    </div>
                  </div>
                )}
              </>
            )}

            {/* TAB: MEDIATEK / QUALCOMM / UNISOC */}
            {(activeTab === 'mediatek' || activeTab === 'qualcomm' || activeTab === 'unisoc') && (
              <div className="dft-card">
                <div className="dft-card-header">
                  <span>
                    {activeTab === 'mediatek'
                      ? 'MediaTek (MTK) BROM & Preloader Monitor'
                      : activeTab === 'qualcomm'
                      ? 'Qualcomm Sahara / EDL 9008 Monitor'
                      : 'Unisoc (Spreadtrum) Diag & Download Monitor'}
                  </span>
                  <Cpu size={14} />
                </div>
                <div style={{ padding: 14, display: 'flex', flexDirection: 'column', gap: 12 }}>
                  <div
                    style={{
                      background: 'rgba(14, 165, 233, 0.08)',
                      border: '1px solid rgba(14, 165, 233, 0.3)',
                      borderRadius: 4,
                      padding: 10,
                      fontSize: 12,
                      color: '#bae6fd',
                      lineHeight: 1.5,
                    }}
                  >
                    <b>Safe Mode Notice:</b> OpenDFT Pro monitors Windows USB/COM ports (
                    {activeTab === 'mediatek'
                      ? 'VID_0E8D MTK Preloader / BROM'
                      : activeTab === 'qualcomm'
                      ? 'VID_05C6 Qualcomm HS-USB QDLoader 9008'
                      : 'VID_1782 Unisoc / Spreadtrum'}
                    ) without loading unsigned kernel drivers or unverified exploit binaries.
                  </div>

                  {activeTab === 'qualcomm' && (
                    <div style={{ display: 'flex', gap: 8 }}>
                      <button
                        className="dft-btn dft-btn-amber"
                        disabled={!selectedAdbSerial || busy}
                        onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'edl' })}
                      >
                        Reboot ADB Device to EDL (9008)
                      </button>
                    </div>
                  )}

                  <div style={{ fontWeight: 700, fontSize: 12, color: '#94a3b8' }}>
                    Detected Matching Ports:
                  </div>
                  {comPorts.filter((p) =>
                    activeTab === 'mediatek'
                      ? p.chipHint === 'MediaTek'
                      : activeTab === 'qualcomm'
                      ? p.chipHint === 'Qualcomm EDL'
                      : p.chipHint === 'Unisoc'
                  ).length === 0 ? (
                    <div style={{ color: '#64748b', fontSize: 12 }}>
                      No {activeTab.toUpperCase()} port currently detected. Connect powered-off device while holding Vol+ / Vol- if needed.
                    </div>
                  ) : (
                    comPorts
                      .filter((p) =>
                        activeTab === 'mediatek'
                          ? p.chipHint === 'MediaTek'
                          : activeTab === 'qualcomm'
                          ? p.chipHint === 'Qualcomm EDL'
                          : p.chipHint === 'Unisoc'
                      )
                      .map((p, idx) => (
                        <div
                          key={idx}
                          style={{
                            padding: 10,
                            background: '#0a0f19',
                            border: '1px solid #0ea5e9',
                            borderRadius: 4,
                          }}
                        >
                          <div style={{ fontWeight: 700, color: '#38bdf8' }}>
                            {p.port} — {p.name}
                          </div>
                          <div className="mono" style={{ fontSize: 11, color: '#94a3b8', marginTop: 4 }}>
                            {p.pnpDeviceId}
                          </div>
                        </div>
                      ))
                  )}
                </div>
              </div>
            )}

            {/* TAB: APPS & BLOATWARE */}
            {activeTab === 'apps-bloat' && (
              <div className="dft-card" style={{ flex: 1, display: 'flex', flexDirection: 'column', minHeight: 280 }}>
                <div className="dft-card-header">
                  <span>App & Bloatware Manager ({filteredPackages.length})</span>
                  <AppWindow size={14} />
                </div>
                <div style={{ padding: 10, display: 'flex', gap: 8, flexWrap: 'wrap', borderBottom: '1px solid #1e293b' }}>
                  <button className="dft-btn dft-btn-primary" disabled={!selectedAdbSerial || busy} onClick={handleLoadPackages}>
                    <RefreshCw size={13} /> Load Packages
                  </button>
                  <div style={{ position: 'relative', flex: 1, minWidth: 180 }}>
                    <Search size={13} style={{ position: 'absolute', left: 8, top: 9, color: '#64748b' }} />
                    <input
                      className="dft-input"
                      style={{ width: '100%', paddingLeft: 26 }}
                      placeholder="Filter package (e.g. com.miui.analytics, facebook)..."
                      value={pkgSearch}
                      onChange={(e) => setPkgSearch(e.target.value)}
                    />
                  </div>
                  <select className="dft-input" value={pkgFilter} onChange={(e) => setPkgFilter(e.target.value as typeof pkgFilter)}>
                    <option value="all">All Packages</option>
                    <option value="user">User Apps</option>
                    <option value="system">System Apps</option>
                    <option value="disabled">Disabled Apps</option>
                  </select>
                </div>
                <div style={{ flex: 1, overflowY: 'auto', padding: 8, display: 'flex', flexDirection: 'column', gap: 4 }}>
                  {filteredPackages.slice(0, 150).map((pkg) => (
                    <div
                      key={pkg.packageName}
                      style={{
                        display: 'flex',
                        alignItems: 'center',
                        justifyContent: 'space-between',
                        padding: '6px 10px',
                        background: '#0a0f19',
                        border: '1px solid #1e293b',
                        borderRadius: 4,
                        gap: 8,
                      }}
                    >
                      <div style={{ display: 'flex', alignItems: 'center', gap: 8, minWidth: 0 }}>
                        <span className="mono" style={{ fontSize: 12, color: pkg.isEnabled ? '#e2e8f0' : '#64748b', overflow: 'hidden', textOverflow: 'ellipsis' }}>
                          {pkg.packageName}
                        </span>
                        <span style={{ fontSize: 10, padding: '1px 5px', borderRadius: 3, background: '#1e293b', color: '#94a3b8' }}>
                          {pkg.isSystem ? 'SYS' : 'USER'}
                        </span>
                        {!pkg.isEnabled && (
                          <span style={{ fontSize: 10, padding: '1px 5px', borderRadius: 3, background: '#78350f', color: '#fcd34d' }}>
                            DISABLED
                          </span>
                        )}
                      </div>
                      <div style={{ display: 'flex', gap: 6, flexShrink: 0 }}>
                        {pkg.isEnabled ? (
                          <button
                            className="dft-btn"
                            style={{ padding: '3px 8px', fontSize: 11 }}
                            onClick={() =>
                              runActionWithSafety({ kind: 'adb-disable-pkg', serial: selectedAdbSerial, packageName: pkg.packageName })
                            }
                          >
                            Disable
                          </button>
                        ) : (
                          <button
                            className="dft-btn dft-btn-emerald"
                            style={{ padding: '3px 8px', fontSize: 11 }}
                            onClick={() =>
                              runActionWithSafety({ kind: 'adb-enable-pkg', serial: selectedAdbSerial, packageName: pkg.packageName })
                            }
                          >
                            Enable
                          </button>
                        )}
                        <button
                          className="dft-btn dft-btn-amber"
                          style={{ padding: '3px 8px', fontSize: 11 }}
                          onClick={() =>
                            runActionWithSafety({ kind: 'adb-uninstall-user-pkg', serial: selectedAdbSerial, packageName: pkg.packageName })
                          }
                        >
                          Uninstall (User 0)
                        </button>
                      </div>
                    </div>
                  ))}
                  {packages.length === 0 && (
                    <div style={{ color: '#64748b', fontSize: 12, padding: 12 }}>
                      Click <b>Load Packages</b> to inspect installed apps safely.
                    </div>
                  )}
                </div>
              </div>
            )}

            {/* TAB: PARTITIONS */}
            {activeTab === 'partitions' && (
              <div style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
                <div className="dft-card">
                  <div className="dft-card-header">
                    <span>Partition Manager (Safety-Guarded)</span>
                    <HardDrive size={14} />
                  </div>
                  <div style={{ padding: 12, display: 'flex', gap: 8, flexWrap: 'wrap', alignItems: 'center' }}>
                    <button className="dft-btn dft-btn-primary" disabled={!selectedAdbSerial || busy} onClick={handleLoadPartitions}>
                      <RefreshCw size={13} /> Read Mounted Partitions (ADB)
                    </button>
                    <div style={{ display: 'flex', gap: 6, alignItems: 'center', marginLeft: 'auto' }}>
                      <select className="dft-input" value={erasePart} onChange={(e) => setErasePart(e.target.value)}>
                        <option value="cache">cache (Safe)</option>
                        <option value="metadata">metadata (Safe)</option>
                        <option value="userdata">userdata (Factory Reset!)</option>
                        <option value="efs">efs (Blocked Test)</option>
                      </select>
                      <button
                        className="dft-btn dft-btn-danger"
                        disabled={!selectedFastbootSerial || busy}
                        onClick={() =>
                          runActionWithSafety({ kind: 'fastboot-erase', serial: selectedFastbootSerial, partition: erasePart })
                        }
                      >
                        <Trash2 size={13} /> Fastboot Erase
                      </button>
                    </div>
                  </div>
                </div>

                <div className="dft-card">
                  <div style={{ padding: 10 }}>
                    {partitions.length === 0 ? (
                      <div style={{ color: '#64748b', fontSize: 12 }}>No partition list loaded yet.</div>
                    ) : (
                      <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: 12 }}>
                        <thead>
                          <tr style={{ textAlign: 'left', color: '#94a3b8', borderBottom: '1px solid #1e293b' }}>
                            <th style={{ padding: 6 }}>Partition</th>
                            <th style={{ padding: 6 }}>Mount Point</th>
                            <th style={{ padding: 6 }}>Filesystem</th>
                            <th style={{ padding: 6 }}>Size</th>
                            <th style={{ padding: 6 }}>Protection</th>
                          </tr>
                        </thead>
                        <tbody>
                          {partitions.map((p, i) => (
                            <tr key={i} style={{ borderBottom: '1px solid #0f172a' }}>
                              <td className="mono" style={{ padding: 6, color: '#38bdf8' }}>{p.name}</td>
                              <td className="mono" style={{ padding: 6 }}>{p.mountPoint}</td>
                              <td className="mono" style={{ padding: 6, color: '#94a3b8' }}>{p.fsType}</td>
                              <td className="mono" style={{ padding: 6 }}>{p.sizeHuman}</td>
                              <td style={{ padding: 6 }}>
                                {p.isCritical ? (
                                  <span style={{ color: '#f87171', display: 'inline-flex', alignItems: 'center', gap: 4 }}>
                                    <Lock size={12} /> Protected
                                  </span>
                                ) : (
                                  <span style={{ color: '#34d399', display: 'inline-flex', alignItems: 'center', gap: 4 }}>
                                    <CheckCircle2 size={12} /> Standard
                                  </span>
                                )}
                              </td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    )}
                  </div>
                </div>
              </div>
            )}

            {/* TAB: PORTS & DRIVERS */}
            {activeTab === 'ports-drivers' && (
              <div className="dft-card">
                <div className="dft-card-header">
                  <span>Windows PnP Serial / COM & Android USB Devices</span>
                  <button className="dft-btn" style={{ padding: '2px 8px', fontSize: 11 }} onClick={refreshDevices}>
                    <RefreshCw size={12} /> Rescan
                  </button>
                </div>
                <div style={{ padding: 12 }}>
                  {comPorts.length === 0 ? (
                    <div style={{ color: '#64748b', fontSize: 12 }}>
                      No active COM or Android/EDL/MTK USB interfaces detected.
                    </div>
                  ) : (
                    <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                      {comPorts.map((p, idx) => (
                        <div
                          key={idx}
                          style={{
                            padding: 10,
                            background: '#0a0f19',
                            border: '1px solid #1e293b',
                            borderRadius: 4,
                            display: 'flex',
                            justifyContent: 'space-between',
                            alignItems: 'center',
                            gap: 12,
                          }}
                        >
                          <div>
                            <div style={{ fontWeight: 700, color: '#e2e8f0' }}>
                              <span style={{ color: '#38bdf8' }}>[{p.port}]</span> {p.name}
                            </div>
                            <div className="mono" style={{ fontSize: 11, color: '#64748b', marginTop: 2 }}>
                              {p.pnpDeviceId}
                            </div>
                          </div>
                          <span
                            style={{
                              fontSize: 11,
                              padding: '3px 8px',
                              borderRadius: 4,
                              background: '#0f2942',
                              color: '#7dd3fc',
                              fontWeight: 700,
                              whiteSpace: 'nowrap',
                            }}
                          >
                            {p.chipHint}
                          </span>
                        </div>
                      ))}
                    </div>
                  )}
                </div>
              </div>
            )}
          </main>

          {/* BOTTOM LIVE CONSOLE */}
          <section
            style={{
              height: 210,
              background: '#060910',
              borderTop: '1px solid #1e293b',
              display: 'flex',
              flexDirection: 'column',
              flexShrink: 0,
            }}
          >
            <div
              style={{
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'space-between',
                padding: '6px 12px',
                background: '#0b111c',
                borderBottom: '1px solid #1e293b',
              }}
            >
              <span style={{ display: 'flex', alignItems: 'center', gap: 6, fontSize: 11, fontWeight: 700, color: '#38bdf8' }}>
                <Terminal size={13} /> LIVE OPERATION LOG
              </span>
              <div style={{ display: 'flex', gap: 8 }}>
                <button
                  className="dft-btn"
                  style={{ padding: '2px 8px', fontSize: 11 }}
                  onClick={() => {
                    const text = logs.map((l) => `[${l.timestamp}] [${l.level}] [${l.source}] ${l.message}`).join('\n');
                    navigator.clipboard?.writeText(text);
                    addLog('INFO', 'LOG', 'Copied operation log to clipboard.');
                  }}
                >
                  <Download size={12} /> Copy Log
                </button>
                <button
                  className="dft-btn"
                  style={{ padding: '2px 8px', fontSize: 11 }}
                  onClick={() => setLogs([])}
                >
                  Clear
                </button>
              </div>
            </div>
            <div
              className="mono"
              style={{
                flex: 1,
                overflowY: 'auto',
                padding: '8px 12px',
                fontSize: 11.5,
                lineHeight: 1.5,
                userSelect: 'text',
              }}
            >
              {logs.map((entry) => {
                const color =
                  entry.level === 'OK'
                    ? '#34d399'
                    : entry.level === 'WARN'
                    ? '#fbbf24'
                    : entry.level === 'ERR'
                    ? '#f87171'
                    : entry.level === 'CMD'
                    ? '#38bdf8'
                    : '#94a3b8';
                return (
                  <div key={entry.id} style={{ whiteSpace: 'pre-wrap', wordBreak: 'break-word' }}>
                    <span style={{ color: '#475569' }}>[{entry.timestamp}] </span>
                    <span style={{ color, fontWeight: 700 }}>[{entry.level}] </span>
                    <span style={{ color: '#64748b' }}>[{entry.source}] </span>
                    <span style={{ color: '#e2e8f0' }}>{entry.message}</span>
                  </div>
                );
              })}
            </div>
          </section>
        </div>
      </div>

      {/* SAFETY CONFIRMATION MODAL */}
      <ConfirmModal
        preview={pendingAction?.preview ?? null}
        dryRun={dryRun}
        onCancel={() => setPendingAction(null)}
        onConfirm={() => {
          if (pendingAction) {
            executeConfirmedAction(pendingAction.req, pendingAction.preview);
          }
        }}
      />
    </div>
  );
}
