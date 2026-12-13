import { useCallback, useEffect, useMemo, useState } from 'react';
import {
  Activity,
  BatteryCharging,
  Camera,
  CheckCircle2,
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

const BRAND_TABS: { id: BrandTabId; label: string; badge?: string }[] = [
  { id: 'xiaomi', label: 'Xiaomi', badge: 'MI/FB' },
  { id: 'samsung', label: 'Samsung', badge: 'ADB/DL' },
  { id: 'mediatek', label: 'MediaTek', badge: 'BROM' },
  { id: 'qualcomm', label: 'Qualcomm', badge: '9008' },
  { id: 'unisoc', label: 'Unisoc', badge: 'SPD' },
  { id: 'adb-general', label: 'Android / ADB', badge: 'GEN' },
  { id: 'apps-bloat', label: 'App Manager', badge: 'PKG' },
  { id: 'partitions', label: 'Partitions', badge: 'PART' },
  { id: 'ports-drivers', label: 'Ports / USB', badge: 'COM' },
];

function nowTime(): string {
  return new Date().toLocaleTimeString('en-GB', { hour12: false });
}

export default function App() {
  const api = window.dftApi;

  const [activeTab, setActiveTab] = useState<BrandTabId>('xiaomi');
  const [xiaomiSubTab, setXiaomiSubTab] = useState<'adb-fb' | 'flash-slot'>('adb-fb');
  const [dryRun, setDryRun] = useState<boolean>(true);
  const [autoPoll, setAutoPoll] = useState<boolean>(true);
  const [maskSerial, setMaskSerial] = useState<boolean>(false);
  const [progress, setProgress] = useState<number>(0);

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
      source: 'DFT-CORE',
      message: 'OpenDFT Pro v1.0.0 ready. Safe Dry-Run Mode: ENABLED.',
    },
  ]);

  const addLog = useCallback((level: LogEntry['level'], source: string, message: string) => {
    setLogs((prev) => [
      ...prev.slice(-299),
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
      addLog('ERR', 'SCAN', `Scan error: ${(err as Error).message}`);
    }
  }, [api, addLog, selectedAdbSerial, selectedFastbootSerial]);

  useEffect(() => {
    if (!api) {
      addLog('WARN', 'IPC', 'Electron bridge unavailable.');
      return;
    }
    api.getToolsStatus().then((status) => {
      setTools(status);
      if (status.adbPath) addLog('OK', 'SDK', `ADB: ${status.adbVersion}`);
      else addLog('WARN', 'SDK', 'ADB not found.');
      if (status.fastbootPath) addLog('OK', 'SDK', `Fastboot: ${status.fastbootVersion}`);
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
    setProgress(35);
    addLog('CMD', preview.binary.toUpperCase(), preview.displayCommand);
    try {
      const res = await api.executeAction(req, dryRun);
      setProgress(100);
      if (res.ok) {
        addLog(
          res.dryRun ? 'INFO' : 'OK',
          preview.binary.toUpperCase(),
          `${res.stdout.trim() || 'Operation completed'} (${res.durationMs}ms)`
        );
      } else {
        addLog('ERR', preview.binary.toUpperCase(), res.error || res.stderr || 'Operation failed');
      }
      await refreshDevices();
    } finally {
      setBusy(false);
      setTimeout(() => setProgress(0), 1200);
    }
  };

  const handleReadAdbInfo = async () => {
    if (!api || !selectedAdbSerial) {
      addLog('WARN', 'ADB', 'Select an authorized ADB device first.');
      return;
    }
    setBusy(true);
    setProgress(40);
    addLog('CMD', 'ADB', `Reading device properties & battery (${selectedAdbSerial})...`);
    try {
      const info = await api.readDeviceInfo(selectedAdbSerial);
      setDeviceInfo(info);
      setProgress(100);
      addLog(
        'OK',
        'INFO',
        `Brand: ${info.brand} | Model: ${info.model} | Android: ${info.androidVersion} | Patch: ${info.securityPatch}`
      );
    } catch (err) {
      addLog('ERR', 'ADB', (err as Error).message);
    } finally {
      setBusy(false);
      setTimeout(() => setProgress(0), 1000);
    }
  };

  const handleReadFastbootInfo = async () => {
    if (!api || !selectedFastbootSerial) {
      addLog('WARN', 'FASTBOOT', 'Select a Fastboot device first.');
      return;
    }
    setBusy(true);
    setProgress(45);
    addLog('CMD', 'FASTBOOT', `fastboot -s ${selectedFastbootSerial} getvar all`);
    try {
      const info = await api.readFastbootInfo(selectedFastbootSerial);
      setFastbootInfo(info);
      setProgress(100);
      addLog(
        'OK',
        'FASTBOOT',
        `Product: ${info.product} | Unlocked: ${info.unlocked} | Slot: ${info.currentSlot} | ARB: ${info.antiRollback ?? 'N/A'}`
      );
    } catch (err) {
      addLog('ERR', 'FASTBOOT', (err as Error).message);
    } finally {
      setBusy(false);
      setTimeout(() => setProgress(0), 1000);
    }
  };

  const handleLoadPartitions = async () => {
    if (!api || !selectedAdbSerial) {
      addLog('WARN', 'PART', 'Select an ADB device first.');
      return;
    }
    setBusy(true);
    setProgress(50);
    try {
      const list = await api.listPartitions(selectedAdbSerial);
      setPartitions(list);
      setProgress(100);
      addLog('OK', 'PART', `Mounted partitions loaded: ${list.length}`);
    } finally {
      setBusy(false);
      setTimeout(() => setProgress(0), 800);
    }
  };

  const handleLoadPackages = async () => {
    if (!api || !selectedAdbSerial) {
      addLog('WARN', 'PKG', 'Select an ADB device first.');
      return;
    }
    setBusy(true);
    setProgress(50);
    addLog('CMD', 'PKG', 'pm list packages (all / system / disabled)');
    try {
      const list = await api.listPackages(selectedAdbSerial);
      setPackages(list);
      setProgress(100);
      addLog('OK', 'PKG', `Packages loaded: ${list.length}`);
    } finally {
      setBusy(false);
      setTimeout(() => setProgress(0), 800);
    }
  };

  const handleScreenshot = async () => {
    if (!api || !selectedAdbSerial) return;
    setBusy(true);
    setProgress(60);
    try {
      const res = await api.captureScreenshot(selectedAdbSerial);
      setProgress(100);
      if (res.ok) addLog('OK', 'CAPTURE', `Saved: ${res.filePath}`);
      else addLog('ERR', 'CAPTURE', res.error ?? 'Failed');
    } finally {
      setBusy(false);
      setTimeout(() => setProgress(0), 800);
    }
  };

  const handleDiagnostic = async (preset: DiagnosticPreset) => {
    if (!api || !selectedAdbSerial) {
      addLog('WARN', 'DIAG', 'Select an ADB device first.');
      return;
    }
    setBusy(true);
    setProgress(50);
    try {
      const res = await api.runDiagnostic(selectedAdbSerial, preset);
      addLog('CMD', 'DIAG', res.command);
      setProgress(100);
      if (res.ok) {
        const lines = res.stdout.trim().split(/\r?\n/).slice(0, 16).join('\n');
        addLog('OK', 'DIAG', lines || '(empty output)');
      } else {
        addLog('ERR', 'DIAG', res.error || res.stderr || 'Failed');
      }
    } finally {
      setBusy(false);
      setTimeout(() => setProgress(0), 800);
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
    <div style={{ display: 'flex', flexDirection: 'column', height: '100vh', background: '#12151c' }}>
      {/* TOP WINDOW TITLEBAR */}
      <header
        className="drag-region"
        style={{
          height: 36,
          background: '#0d1017',
          borderBottom: '1px solid #262d3b',
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          padding: '0 10px',
          flexShrink: 0,
        }}
      >
        <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
          <span
            style={{
              background: '#0078d4',
              color: '#fff',
              fontWeight: 800,
              fontSize: 11,
              padding: '2px 6px',
              borderRadius: 2,
              letterSpacing: '0.05em',
            }}
          >
            DFT
          </span>
          <span style={{ fontWeight: 700, fontSize: 13, color: '#f1f5f9' }}>
            OpenDFT <span style={{ color: '#00c2ff' }}>PRO</span>
          </span>
          <span style={{ fontSize: 11, color: '#687385' }}>v1.0.0 • Clean Safe Edition</span>
        </div>

        <div className="no-drag" style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
          <button
            onClick={() => {
              const next = !dryRun;
              setDryRun(next);
              addLog(
                next ? 'INFO' : 'WARN',
                'SAFETY',
                next ? 'Safe Dry-Run Mode ENABLED.' : 'LIVE DEVICE MODE ENABLED.'
              );
            }}
            className={dryRun ? 'dft-btn dft-btn-emerald' : 'dft-btn dft-btn-amber'}
            style={{ padding: '3px 9px', fontSize: 11 }}
          >
            {dryRun ? <ShieldCheck size={13} /> : <ShieldAlert size={13} />}
            {dryRun ? 'DRY-RUN: ON' : 'LIVE MODE'}
          </button>

          <button
            onClick={() => setMaskSerial((v) => !v)}
            className="dft-btn"
            style={{ padding: '3px 8px', fontSize: 11 }}
          >
            {maskSerial ? 'Serial: Masked' : 'Serial: Full'}
          </button>

          <div style={{ display: 'flex', alignItems: 'center', gap: 2, marginLeft: 4 }}>
            <button
              className="dft-btn"
              style={{ padding: '3px 7px', border: 'none', background: 'transparent' }}
              onClick={() => api?.windowControl('minimize')}
              aria-label="Minimize"
            >
              <Minus size={13} />
            </button>
            <button
              className="dft-btn"
              style={{ padding: '3px 7px', border: 'none', background: 'transparent' }}
              onClick={() => api?.windowControl('maximize')}
              aria-label="Maximize"
            >
              <Square size={11} />
            </button>
            <button
              className="dft-btn"
              style={{ padding: '3px 7px', border: 'none', background: 'transparent', color: '#ea3943' }}
              onClick={() => api?.windowControl('close')}
              aria-label="Close"
            >
              <X size={13} />
            </button>
          </div>
        </div>
      </header>

      {/* DFT PRO TOP BRAND RIBBON */}
      <nav
        style={{
          display: 'flex',
          alignItems: 'stretch',
          background: '#161a23',
          borderBottom: '1px solid #2b3240',
          padding: '0 8px',
          gap: 2,
          overflowX: 'auto',
          flexShrink: 0,
        }}
      >
        {BRAND_TABS.map((tab) => {
          const active = activeTab === tab.id;
          return (
            <button
              key={tab.id}
              onClick={() => setActiveTab(tab.id)}
              style={{
                display: 'flex',
                flexDirection: 'column',
                alignItems: 'center',
                justifyContent: 'center',
                padding: '7px 14px',
                border: 'none',
                borderBottom: active ? '2px solid #00a8ff' : '2px solid transparent',
                background: active ? '#1e2533' : 'transparent',
                color: active ? '#ffffff' : '#9aa5b5',
                cursor: 'pointer',
                minWidth: 84,
                gap: 2,
              }}
            >
              <span style={{ fontSize: 12, fontWeight: active ? 700 : 600 }}>{tab.label}</span>
              {tab.badge && (
                <span
                  style={{
                    fontSize: 9.5,
                    color: active ? '#00c2ff' : '#687385',
                    fontWeight: 700,
                    letterSpacing: '0.05em',
                  }}
                >
                  {tab.badge}
                </span>
              )}
            </button>
          );
        })}
      </nav>

      {/* DEVICE / PORT SELECTOR BAR */}
      <div
        style={{
          display: 'flex',
          alignItems: 'center',
          gap: 10,
          padding: '6px 10px',
          background: '#141821',
          borderBottom: '1px solid #2b3240',
          flexWrap: 'wrap',
          flexShrink: 0,
        }}
      >
        <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
          <Smartphone size={13} color="#00c2ff" />
          <span style={{ color: '#9aa5b5', fontWeight: 600 }}>ADB:</span>
          <select
            className="dft-input"
            style={{ minWidth: 190 }}
            value={selectedAdbSerial}
            onChange={(e) => setSelectedAdbSerial(e.target.value)}
          >
            {adbDevices.length === 0 ? (
              <option value="">-- No ADB Device --</option>
            ) : (
              adbDevices.map((d) => (
                <option key={d.serial} value={d.serial}>
                  {formatSerial(d.serial)} ({d.state}) {d.model ? `- ${d.model}` : ''}
                </option>
              ))
            )}
          </select>
        </div>

        <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
          <Wrench size={13} color="#f59e0b" />
          <span style={{ color: '#9aa5b5', fontWeight: 600 }}>Fastboot:</span>
          <select
            className="dft-input"
            style={{ minWidth: 165 }}
            value={selectedFastbootSerial}
            onChange={(e) => setSelectedFastbootSerial(e.target.value)}
          >
            {fastbootDevices.length === 0 ? (
              <option value="">-- No Fastboot --</option>
            ) : (
              fastbootDevices.map((d) => (
                <option key={d.serial} value={d.serial}>
                  {formatSerial(d.serial)} ({d.mode})
                </option>
              ))
            )}
          </select>
        </div>

        <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
          <Usb size={13} color="#16c784" />
          <span style={{ color: '#9aa5b5', fontWeight: 600 }}>COM/USB:</span>
          <span className="mono" style={{ color: '#e6ebf2', fontSize: 11 }}>
            {comPorts.length > 0 ? `${comPorts[0].port} (${comPorts[0].chipHint})` : 'None'}
          </span>
        </div>

        <div style={{ marginLeft: 'auto', display: 'flex', alignItems: 'center', gap: 8 }}>
          <label style={{ display: 'flex', alignItems: 'center', gap: 5, color: '#9aa5b5', cursor: 'pointer' }}>
            <input type="checkbox" checked={autoPoll} onChange={(e) => setAutoPoll(e.target.checked)} />
            Auto-Scan
          </label>
          <button className="dft-btn" style={{ padding: '4px 10px' }} onClick={refreshDevices}>
            <RefreshCw size={12} /> Refresh
          </button>
        </div>
      </div>

      {/* MAIN 2-COLUMN DFT PRO SPLIT: LEFT OPERATIONS (58%) + RIGHT LOG CONSOLE (42%) */}
      <div style={{ flex: 1, display: 'flex', minHeight: 0 }}>
        {/* LEFT OPERATION WORKSPACE */}
        <div
          style={{
            flex: '0 0 58%',
            padding: 10,
            overflowY: 'auto',
            borderRight: '1px solid #2b3240',
            display: 'flex',
            flexDirection: 'column',
            gap: 10,
          }}
        >
          {/* XIAOMI TAB */}
          {activeTab === 'xiaomi' && (
            <>
              <div style={{ display: 'flex', gap: 4, borderBottom: '1px solid #2b3240', paddingBottom: 6 }}>
                <button
                  className={xiaomiSubTab === 'adb-fb' ? 'dft-btn dft-btn-primary' : 'dft-btn'}
                  onClick={() => setXiaomiSubTab('adb-fb')}
                >
                  ADB / Fastboot Service
                </button>
                <button
                  className={xiaomiSubTab === 'flash-slot' ? 'dft-btn dft-btn-primary' : 'dft-btn'}
                  onClick={() => setXiaomiSubTab('flash-slot')}
                >
                  Flasher / A-B Slot
                </button>
              </div>

              {xiaomiSubTab === 'adb-fb' ? (
                <>
                  <div className="dft-group">
                    <span className="dft-group-title">ADB / MIUI / HyperOS Service</span>
                    <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 6, marginTop: 4 }}>
                      <button className="dft-btn dft-btn-primary" disabled={!selectedAdbSerial || busy} onClick={handleReadAdbInfo}>
                        <Info size={13} /> Read Info (ADB)
                      </button>
                      <button className="dft-btn" disabled={!selectedAdbSerial || busy} onClick={handleScreenshot}>
                        <Camera size={13} /> Screenshot
                      </button>
                      <button className="dft-btn dft-btn-amber" disabled={!selectedAdbSerial || busy} onClick={handleSideloadZip}>
                        <FileArchive size={13} /> Sideload OTA ZIP
                      </button>
                      <button
                        className="dft-btn"
                        disabled={!selectedAdbSerial || busy}
                        onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'recovery' })}
                      >
                        Reboot Recovery
                      </button>
                      <button
                        className="dft-btn"
                        disabled={!selectedAdbSerial || busy}
                        onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'bootloader' })}
                      >
                        Reboot Fastboot
                      </button>
                      <button
                        className="dft-btn dft-btn-amber"
                        disabled={!selectedAdbSerial || busy}
                        onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'edl' })}
                      >
                        Reboot EDL (9008)
                      </button>
                    </div>
                  </div>

                  <div className="dft-group">
                    <span className="dft-group-title">Fastboot & Anti-Rollback</span>
                    <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 6, marginTop: 4 }}>
                      <button className="dft-btn dft-btn-primary" disabled={!selectedFastbootSerial || busy} onClick={handleReadFastbootInfo}>
                        <Info size={13} /> Read Fastboot Vars
                      </button>
                      <button
                        className="dft-btn"
                        disabled={!selectedFastbootSerial || busy}
                        onClick={() => runActionWithSafety({ kind: 'fastboot-reboot', serial: selectedFastbootSerial, mode: 'normal' })}
                      >
                        <RotateCcw size={13} /> Reboot System
                      </button>
                      <button
                        className="dft-btn"
                        disabled={!selectedFastbootSerial || busy}
                        onClick={() => runActionWithSafety({ kind: 'fastboot-reboot', serial: selectedFastbootSerial, mode: 'fastbootd' })}
                      >
                        Reboot FastbootD
                      </button>
                    </div>
                  </div>
                </>
              ) : (
                <div className="dft-group">
                  <span className="dft-group-title">Safe Fastboot Partition Flash & A/B Slot</span>
                  <div style={{ display: 'flex', flexDirection: 'column', gap: 8, marginTop: 4 }}>
                    <div style={{ display: 'flex', gap: 6 }}>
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
                    <div style={{ display: 'flex', gap: 6, alignItems: 'center' }}>
                      <select className="dft-input" value={flashPart} onChange={(e) => setFlashPart(e.target.value)}>
                        <option value="boot">boot</option>
                        <option value="init_boot">init_boot</option>
                        <option value="recovery">recovery</option>
                        <option value="vbmeta">vbmeta</option>
                        <option value="dtbo">dtbo</option>
                        <option value="super">super</option>
                      </select>
                      <input className="dft-input" style={{ flex: 1 }} placeholder="Select .img file..." value={flashImgPath} readOnly />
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
                        <Play size={12} /> Flash
                      </button>
                    </div>
                  </div>
                </div>
              )}

              {fastbootInfo && (
                <div className="dft-group">
                  <span className="dft-group-title">Fastboot Variables</span>
                  <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 6, marginTop: 4 }}>
                    {[
                      ['Product', fastbootInfo.product],
                      ['Unlocked', fastbootInfo.unlocked],
                      ['Anti-Rollback', fastbootInfo.antiRollback ?? 'N/A'],
                      ['Current Slot', fastbootInfo.currentSlot],
                      ['Secure', fastbootInfo.secure],
                      ['FastbootD', fastbootInfo.isUserspace],
                    ].map(([k, v]) => (
                      <div key={k} style={{ background: '#0e1117', border: '1px solid #2b3240', padding: '5px 8px' }}>
                        <div style={{ fontSize: 10, color: '#687385' }}>{k}</div>
                        <div className="mono" style={{ fontSize: 11.5 }}>{v}</div>
                      </div>
                    ))}
                  </div>
                </div>
              )}
            </>
          )}

          {/* SAMSUNG / ANDROID GENERAL */}
          {(activeTab === 'samsung' || activeTab === 'adb-general') && (
            <>
              <div className="dft-group">
                <span className="dft-group-title">
                  {activeTab === 'samsung' ? 'Samsung ADB & Service Operations' : 'Android ADB General Operations'}
                </span>
                <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 6, marginTop: 4 }}>
                  <button className="dft-btn dft-btn-primary" disabled={!selectedAdbSerial || busy} onClick={handleReadAdbInfo}>
                    <Info size={13} /> Read Info
                  </button>
                  <button className="dft-btn" disabled={!selectedAdbSerial || busy} onClick={handleScreenshot}>
                    <Camera size={13} /> Screenshot
                  </button>
                  <button className="dft-btn" disabled={!selectedAdbSerial || busy} onClick={handleInstallApk}>
                    <Package size={13} /> Install APK
                  </button>
                  <button
                    className="dft-btn"
                    disabled={!selectedAdbSerial || busy}
                    onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'normal' })}
                  >
                    <Power size={13} /> Reboot Normal
                  </button>
                  <button
                    className="dft-btn"
                    disabled={!selectedAdbSerial || busy}
                    onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'recovery' })}
                  >
                    Reboot Recovery
                  </button>
                  <button
                    className="dft-btn dft-btn-amber"
                    disabled={!selectedAdbSerial || busy}
                    onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'bootloader' })}
                  >
                    {activeTab === 'samsung' ? 'Download Mode' : 'Bootloader'}
                  </button>
                </div>
              </div>

              <div className="dft-group">
                <span className="dft-group-title">Hardware & System Diagnostics (Read-Only)</span>
                <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 6, marginTop: 4 }}>
                  <button className="dft-btn" disabled={!selectedAdbSerial || busy} onClick={() => handleDiagnostic('battery-stats')}>
                    <BatteryCharging size={13} /> Battery Health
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
                    Logcat (150 lines)
                  </button>
                  <button className="dft-btn dft-btn-amber" disabled={!selectedAdbSerial || busy} onClick={handleSideloadZip}>
                    Sideload OTA
                  </button>
                </div>
              </div>
            </>
          )}

          {/* MEDIATEK / QUALCOMM / UNISOC */}
          {(activeTab === 'mediatek' || activeTab === 'qualcomm' || activeTab === 'unisoc') && (
            <div className="dft-group">
              <span className="dft-group-title">
                {activeTab === 'mediatek'
                  ? 'MediaTek (MTK) BROM / Preloader Port Monitor'
                  : activeTab === 'qualcomm'
                  ? 'Qualcomm Sahara / EDL 9008 Port Monitor'
                  : 'Unisoc (Spreadtrum) Port Monitor'}
              </span>
              <div style={{ display: 'flex', flexDirection: 'column', gap: 8, marginTop: 4 }}>
                <div style={{ background: '#0e1117', border: '1px solid #2b3240', padding: 8, color: '#9aa5b5', lineHeight: 1.45 }}>
                  Safe Mode: Monitors Windows PnP USB/COM ports (
                  {activeTab === 'mediatek' ? 'VID_0E8D' : activeTab === 'qualcomm' ? 'VID_05C6 9008' : 'VID_1782'}
                  ) without unsigned drivers or risky exploit payloads.
                </div>
                {activeTab === 'qualcomm' && (
                  <div>
                    <button
                      className="dft-btn dft-btn-amber"
                      disabled={!selectedAdbSerial || busy}
                      onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'edl' })}
                    >
                      Reboot ADB Device to EDL (9008)
                    </button>
                  </div>
                )}
                {comPorts
                  .filter((p) =>
                    activeTab === 'mediatek'
                      ? p.chipHint === 'MediaTek'
                      : activeTab === 'qualcomm'
                      ? p.chipHint === 'Qualcomm EDL'
                      : p.chipHint === 'Unisoc'
                  )
                  .map((p, i) => (
                    <div key={i} style={{ background: '#0e1117', border: '1px solid #0095ff', padding: 8 }}>
                      <div style={{ fontWeight: 700, color: '#00c2ff' }}>{p.port} — {p.name}</div>
                      <div className="mono" style={{ fontSize: 11, color: '#9aa5b5' }}>{p.pnpDeviceId}</div>
                    </div>
                  ))}
              </div>
            </div>
          )}

          {/* APPS & BLOATWARE */}
          {activeTab === 'apps-bloat' && (
            <div className="dft-group" style={{ flex: 1, display: 'flex', flexDirection: 'column', minHeight: 240 }}>
              <span className="dft-group-title">App & Bloatware Manager ({filteredPackages.length})</span>
              <div style={{ display: 'flex', gap: 6, marginTop: 4, marginBottom: 8 }}>
                <button className="dft-btn dft-btn-primary" disabled={!selectedAdbSerial || busy} onClick={handleLoadPackages}>
                  <RefreshCw size={12} /> Load Packages
                </button>
                <div style={{ position: 'relative', flex: 1 }}>
                  <Search size={12} style={{ position: 'absolute', left: 8, top: 8, color: '#687385' }} />
                  <input
                    className="dft-input"
                    style={{ width: '100%', paddingLeft: 24 }}
                    placeholder="Search package..."
                    value={pkgSearch}
                    onChange={(e) => setPkgSearch(e.target.value)}
                  />
                </div>
                <select className="dft-input" value={pkgFilter} onChange={(e) => setPkgFilter(e.target.value as typeof pkgFilter)}>
                  <option value="all">All</option>
                  <option value="user">User</option>
                  <option value="system">System</option>
                  <option value="disabled">Disabled</option>
                </select>
              </div>
              <div style={{ flex: 1, overflowY: 'auto', display: 'flex', flexDirection: 'column', gap: 4 }}>
                {filteredPackages.slice(0, 120).map((pkg) => (
                  <div
                    key={pkg.packageName}
                    style={{
                      display: 'flex',
                      justifyContent: 'space-between',
                      alignItems: 'center',
                      padding: '5px 8px',
                      background: '#0e1117',
                      border: '1px solid #2b3240',
                      gap: 6,
                    }}
                  >
                    <span className="mono" style={{ fontSize: 11, overflow: 'hidden', textOverflow: 'ellipsis' }}>
                      {pkg.packageName}
                    </span>
                    <div style={{ display: 'flex', gap: 4, flexShrink: 0 }}>
                      {pkg.isEnabled ? (
                        <button
                          className="dft-btn"
                          style={{ padding: '2px 7px', fontSize: 10.5 }}
                          onClick={() => runActionWithSafety({ kind: 'adb-disable-pkg', serial: selectedAdbSerial, packageName: pkg.packageName })}
                        >
                          Disable
                        </button>
                      ) : (
                        <button
                          className="dft-btn dft-btn-emerald"
                          style={{ padding: '2px 7px', fontSize: 10.5 }}
                          onClick={() => runActionWithSafety({ kind: 'adb-enable-pkg', serial: selectedAdbSerial, packageName: pkg.packageName })}
                        >
                          Enable
                        </button>
                      )}
                      <button
                        className="dft-btn dft-btn-amber"
                        style={{ padding: '2px 7px', fontSize: 10.5 }}
                        onClick={() => runActionWithSafety({ kind: 'adb-uninstall-user-pkg', serial: selectedAdbSerial, packageName: pkg.packageName })}
                      >
                        Uninstall
                      </button>
                    </div>
                  </div>
                ))}
              </div>
            </div>
          )}

          {/* PARTITIONS */}
          {activeTab === 'partitions' && (
            <div className="dft-group">
              <span className="dft-group-title">Partition Manager (Safety-Guarded)</span>
              <div style={{ display: 'flex', gap: 6, marginTop: 4, marginBottom: 8, flexWrap: 'wrap' }}>
                <button className="dft-btn dft-btn-primary" disabled={!selectedAdbSerial || busy} onClick={handleLoadPartitions}>
                  <HardDrive size={12} /> Read Mounted Partitions
                </button>
                <div style={{ marginLeft: 'auto', display: 'flex', gap: 6 }}>
                  <select className="dft-input" value={erasePart} onChange={(e) => setErasePart(e.target.value)}>
                    <option value="cache">cache (Safe)</option>
                    <option value="metadata">metadata (Safe)</option>
                    <option value="userdata">userdata (Reset!)</option>
                    <option value="efs">efs (Blocked Test)</option>
                  </select>
                  <button
                    className="dft-btn dft-btn-danger"
                    disabled={!selectedFastbootSerial || busy}
                    onClick={() => runActionWithSafety({ kind: 'fastboot-erase', serial: selectedFastbootSerial, partition: erasePart })}
                  >
                    <Trash2 size={12} /> Fastboot Erase
                  </button>
                </div>
              </div>
              {partitions.length > 0 && (
                <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: 11 }}>
                  <thead>
                    <tr style={{ textAlign: 'left', color: '#9aa5b5', borderBottom: '1px solid #2b3240' }}>
                      <th style={{ padding: 5 }}>Name</th>
                      <th style={{ padding: 5 }}>Mount</th>
                      <th style={{ padding: 5 }}>Size</th>
                      <th style={{ padding: 5 }}>Guard</th>
                    </tr>
                  </thead>
                  <tbody>
                    {partitions.map((p, i) => (
                      <tr key={i} style={{ borderBottom: '1px solid #1f2530' }}>
                        <td className="mono" style={{ padding: 5, color: '#00c2ff' }}>{p.name}</td>
                        <td className="mono" style={{ padding: 5 }}>{p.mountPoint}</td>
                        <td className="mono" style={{ padding: 5 }}>{p.sizeHuman}</td>
                        <td style={{ padding: 5 }}>
                          {p.isCritical ? (
                            <span style={{ color: '#ea3943', display: 'inline-flex', alignItems: 'center', gap: 3 }}>
                              <Lock size={11} /> Locked
                            </span>
                          ) : (
                            <span style={{ color: '#16c784', display: 'inline-flex', alignItems: 'center', gap: 3 }}>
                              <CheckCircle2 size={11} /> Safe
                            </span>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              )}
            </div>
          )}

          {/* PORTS & DRIVERS */}
          {activeTab === 'ports-drivers' && (
            <div className="dft-group">
              <span className="dft-group-title">Windows PnP COM & USB Diagnostic Ports</span>
              <div style={{ display: 'flex', flexDirection: 'column', gap: 6, marginTop: 4 }}>
                {comPorts.length === 0 ? (
                  <div style={{ color: '#687385' }}>No COM or Android/EDL/MTK USB interfaces detected.</div>
                ) : (
                  comPorts.map((p, idx) => (
                    <div key={idx} style={{ background: '#0e1117', border: '1px solid #2b3240', padding: 8, display: 'flex', justifyContent: 'space-between' }}>
                      <div>
                        <div style={{ fontWeight: 700 }}><span style={{ color: '#00c2ff' }}>[{p.port}]</span> {p.name}</div>
                        <div className="mono" style={{ fontSize: 10.5, color: '#687385' }}>{p.pnpDeviceId}</div>
                      </div>
                      <span style={{ color: '#00c2ff', fontWeight: 700 }}>{p.chipHint}</span>
                    </div>
                  ))
                )}
              </div>
            </div>
          )}

          {/* DEVICE INFO SUMMARY GRID (VISIBLE WHEN READ) */}
          {deviceInfo && (
            <div className="dft-group">
              <span className="dft-group-title">Connected Device Telemetry</span>
              <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 6, marginTop: 4 }}>
                {[
                  ['Brand / Model', `${deviceInfo.brand} ${deviceInfo.model}`],
                  ['Codename', deviceInfo.codename],
                  ['Android / SDK', `${deviceInfo.androidVersion} (API ${deviceInfo.sdkVersion})`],
                  ['Security Patch', deviceInfo.securityPatch],
                  ['Bootloader', deviceInfo.bootloader],
                  ['Root Status', deviceInfo.rootStatus],
                  ['Battery', `${deviceInfo.batteryLevel} (${deviceInfo.batteryTemp})`],
                  ['RAM / Storage', `${deviceInfo.ramTotal} | ${deviceInfo.storageSummary}`],
                  ['SIM / SELinux', `${deviceInfo.simOperator} | ${deviceInfo.selinux}`],
                ].map(([k, v]) => (
                  <div key={k} style={{ background: '#0e1117', border: '1px solid #2b3240', padding: '5px 8px' }}>
                    <div style={{ fontSize: 10, color: '#687385' }}>{k}</div>
                    <div className="mono" style={{ fontSize: 11, color: '#e6ebf2', wordBreak: 'break-word' }}>{v}</div>
                  </div>
                ))}
              </div>
            </div>
          )}
        </div>

        {/* RIGHT FULL-HEIGHT DFT PRO OPERATION LOG PANEL */}
        <aside
          style={{
            flex: '0 0 42%',
            background: '#0b0e14',
            display: 'flex',
            flexDirection: 'column',
            minWidth: 0,
          }}
        >
          <div
            style={{
              display: 'flex',
              alignItems: 'center',
              justifyContent: 'space-between',
              padding: '7px 10px',
              background: '#151922',
              borderBottom: '1px solid #2b3240',
            }}
          >
            <span style={{ display: 'flex', alignItems: 'center', gap: 6, fontWeight: 700, color: '#00c2ff' }}>
              <Terminal size={13} /> OPERATION LOG
            </span>
            <div style={{ display: 'flex', gap: 6 }}>
              <button
                className="dft-btn"
                style={{ padding: '2px 8px', fontSize: 11 }}
                onClick={() => {
                  const text = logs.map((l) => `[${l.timestamp}] [${l.level}] [${l.source}] ${l.message}`).join('\n');
                  navigator.clipboard?.writeText(text);
                  addLog('INFO', 'LOG', 'Copied to clipboard.');
                }}
              >
                <Download size={11} /> Save
              </button>
              <button className="dft-btn" style={{ padding: '2px 8px', fontSize: 11 }} onClick={() => setLogs([])}>
                Clear
              </button>
            </div>
          </div>

          <div
            className="mono"
            style={{
              flex: 1,
              overflowY: 'auto',
              padding: '8px 10px',
              fontSize: 11.5,
              lineHeight: 1.5,
              userSelect: 'text',
            }}
          >
            {logs.map((entry) => {
              const color =
                entry.level === 'OK'
                  ? '#16c784'
                  : entry.level === 'WARN'
                  ? '#f59e0b'
                  : entry.level === 'ERR'
                  ? '#ea3943'
                  : entry.level === 'CMD'
                  ? '#00c2ff'
                  : '#9aa5b5';
              return (
                <div key={entry.id} style={{ whiteSpace: 'pre-wrap', wordBreak: 'break-word' }}>
                  <span style={{ color: '#525d70' }}>[{entry.timestamp}] </span>
                  <span style={{ color, fontWeight: 700 }}>[{entry.level}] </span>
                  <span style={{ color: '#687385' }}>{entry.source}: </span>
                  <span style={{ color: '#e6ebf2' }}>{entry.message}</span>
                </div>
              );
            })}
          </div>

          {/* PROGRESS BAR AT BOTTOM OF LOG PANEL */}
          <div style={{ padding: '8px 10px', background: '#141821', borderTop: '1px solid #2b3240' }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: 10.5, color: '#9aa5b5', marginBottom: 4 }}>
              <span>{busy ? 'Executing operation...' : 'Ready'}</span>
              <span>{progress}%</span>
            </div>
            <div style={{ height: 8, background: '#0b0e14', border: '1px solid #2b3240', borderRadius: 2, overflow: 'hidden' }}>
              <div
                style={{
                  width: `${progress}%`,
                  height: '100%',
                  background: 'linear-gradient(90deg, #0078d4, #00c2ff)',
                  transition: 'width 0.2s ease',
                }}
              />
            </div>
          </div>
        </aside>
      </div>

      {/* BOTTOM STATUS BAR */}
      <footer
        style={{
          height: 24,
          background: '#0d1017',
          borderTop: '1px solid #262d3b',
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          padding: '0 10px',
          fontSize: 11,
          color: '#9aa5b5',
          flexShrink: 0,
        }}
      >
        <div style={{ display: 'flex', gap: 14 }}>
          <span>
            ADB: <b style={{ color: tools.adbPath ? '#16c784' : '#ea3943' }}>{tools.adbPath ? 'READY' : 'MISSING'}</b>
          </span>
          <span>
            Fastboot:{' '}
            <b style={{ color: tools.fastbootPath ? '#16c784' : '#ea3943' }}>{tools.fastbootPath ? 'READY' : 'MISSING'}</b>
          </span>
          <span>
            Mode: <b style={{ color: dryRun ? '#16c784' : '#f59e0b' }}>{dryRun ? 'SAFE DRY-RUN' : 'LIVE HARDWARE'}</b>
          </span>
        </div>
        <div>
          <Activity size={11} style={{ display: 'inline', marginRight: 4, color: '#00c2ff' }} />
          OpenDFT Pro — Safe & Auditable
        </div>
      </footer>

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
