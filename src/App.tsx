import { useCallback, useEffect, useMemo, useState } from 'react';
import {
  Activity,
  AppWindow,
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
import type { SafeActionRequest } from '../electron/safety';
import { ConfirmModal } from './components/ConfirmModal';

const SIDEBAR_BRANDS: { id: BrandTabId; label: string; sub: string; icon: typeof Smartphone }[] = [
  { id: 'xiaomi', label: 'Xiaomi', sub: 'MIUI / FB', icon: Smartphone },
  { id: 'samsung', label: 'Samsung', sub: 'ADB / DL', icon: Smartphone },
  { id: 'mediatek', label: 'MediaTek', sub: 'BROM / COM', icon: Cpu },
  { id: 'qualcomm', label: 'Qualcomm', sub: 'EDL 9008', icon: Cpu },
  { id: 'unisoc', label: 'Unisoc', sub: 'SPD Port', icon: Cpu },
  { id: 'adb-general', label: 'Android', sub: 'General ADB', icon: Wrench },
  { id: 'apps-bloat', label: 'App Mgr', sub: 'Bloatware', icon: AppWindow },
  { id: 'partitions', label: 'Partitions', sub: 'Safe Guard', icon: HardDrive },
  { id: 'ports-drivers', label: 'Ports/USB', sub: 'COM Scan', icon: Usb },
];

function nowTime(): string {
  return new Date().toLocaleTimeString('en-GB', { hour12: false });
}

export default function App() {
  const api = window.dftApi;

  const [activeTab, setActiveTab] = useState<BrandTabId>('xiaomi');
  const [xiaomiSubTab, setXiaomiSubTab] = useState<'service' | 'flash' | 'imei-diag'>('service');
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
      source: 'DFT-PRO',
      message: 'OpenDFT Pro v1.0.0 initialized. Safe Dry-Run Mode: ON.',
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
    if (!api) return;
    api.getToolsStatus().then((status) => {
      setTools(status);
      if (status.adbPath) addLog('OK', 'SDK', `ADB ready: ${status.adbVersion}`);
      if (status.fastbootPath) addLog('OK', 'SDK', `Fastboot ready: ${status.fastbootVersion}`);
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
    setProgress(40);
    addLog('CMD', preview.binary.toUpperCase(), preview.displayCommand);
    try {
      const res = await api.executeAction(req, dryRun);
      setProgress(100);
      if (res.ok) {
        addLog(res.dryRun ? 'INFO' : 'OK', preview.binary.toUpperCase(), `${res.stdout.trim() || 'Done'} (${res.durationMs}ms)`);
      } else {
        addLog('ERR', preview.binary.toUpperCase(), res.error || res.stderr || 'Failed');
      }
      await refreshDevices();
    } finally {
      setBusy(false);
      setTimeout(() => setProgress(0), 1000);
    }
  };

  const handleReadAdbInfo = async () => {
    if (!api || !selectedAdbSerial) {
      addLog('WARN', 'ADB', 'No authorized ADB device selected.');
      return;
    }
    setBusy(true);
    setProgress(45);
    addLog('CMD', 'ADB', `Reading device info (${selectedAdbSerial})...`);
    try {
      const info = await api.readDeviceInfo(selectedAdbSerial);
      setDeviceInfo(info);
      setProgress(100);
      addLog('OK', 'INFO', `${info.brand} ${info.model} | Android ${info.androidVersion} | Baseband: ${info.baseband ?? 'N/A'}`);
    } catch (err) {
      addLog('ERR', 'ADB', (err as Error).message);
    } finally {
      setBusy(false);
      setTimeout(() => setProgress(0), 1000);
    }
  };

  const handleReadFastbootInfo = async () => {
    if (!api || !selectedFastbootSerial) {
      addLog('WARN', 'FASTBOOT', 'No Fastboot device selected.');
      return;
    }
    setBusy(true);
    setProgress(45);
    addLog('CMD', 'FASTBOOT', `fastboot -s ${selectedFastbootSerial} getvar all`);
    try {
      const info = await api.readFastbootInfo(selectedFastbootSerial);
      setFastbootInfo(info);
      setProgress(100);
      addLog('OK', 'FASTBOOT', `Product: ${info.product} | Unlocked: ${info.unlocked} | Slot: ${info.currentSlot}`);
    } catch (err) {
      addLog('ERR', 'FASTBOOT', (err as Error).message);
    } finally {
      setBusy(false);
      setTimeout(() => setProgress(0), 1000);
    }
  };

  const handleLoadPartitions = async () => {
    if (!api || !selectedAdbSerial) return;
    setBusy(true);
    try {
      const list = await api.listPartitions(selectedAdbSerial);
      setPartitions(list);
      addLog('OK', 'PART', `Loaded ${list.length} mounted partitions.`);
    } finally {
      setBusy(false);
    }
  };

  const handleLoadPackages = async () => {
    if (!api || !selectedAdbSerial) return;
    setBusy(true);
    try {
      const list = await api.listPackages(selectedAdbSerial);
      setPackages(list);
      addLog('OK', 'PKG', `Loaded ${list.length} packages.`);
    } finally {
      setBusy(false);
    }
  };

  const handleScreenshot = async () => {
    if (!api || !selectedAdbSerial) return;
    setBusy(true);
    try {
      const res = await api.captureScreenshot(selectedAdbSerial);
      if (res.ok) addLog('OK', 'SCREEN', `Saved: ${res.filePath}`);
      else addLog('ERR', 'SCREEN', res.error ?? 'Failed');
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
    const picked = await api.pickFile([{ name: 'OTA ZIP', extensions: ['zip'] }]);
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

  const xiaomiMtpWithoutAdb = useMemo(() => {
    return (
      adbDevices.length === 0 &&
      comPorts.some((p) => p.pnpDeviceId.toUpperCase().includes('VID_2717'))
    );
  }, [adbDevices, comPorts]);

  const formatSerial = (s: string) => {
    if (!maskSerial || s.length <= 4) return s;
    return `${s.slice(0, 2)}****${s.slice(-2)}`;
  };

  return (
    <div style={{ display: 'flex', flexDirection: 'column', height: '100vh', background: '#1e2128' }}>
      {/* TOP TITLEBAR */}
      <header
        className="drag-region"
        style={{
          height: 36,
          background: '#171921',
          borderBottom: '1px solid #323748',
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          padding: '0 10px',
          flexShrink: 0,
        }}
      >
        <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
          <span style={{ background: '#0078d4', color: '#fff', fontWeight: 800, fontSize: 11, padding: '2px 6px', borderRadius: 2 }}>
            DFT
          </span>
          <span style={{ fontWeight: 700, fontSize: 13, color: '#f1f5f9' }}>
            DFT <span style={{ color: '#2ec4ff' }}>PRO</span> <span style={{ fontSize: 11, color: '#6c758d' }}>Open Source Alt v1.0</span>
          </span>
        </div>

        <div className="no-drag" style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
          <button
            onClick={() => {
              const next = !dryRun;
              setDryRun(next);
              addLog(next ? 'INFO' : 'WARN', 'SAFETY', next ? 'Dry-Run Mode ON' : 'LIVE Hardware Mode ON');
            }}
            className={dryRun ? 'dft-btn dft-btn-emerald' : 'dft-btn dft-btn-amber'}
            style={{ padding: '3px 9px', fontSize: 11 }}
          >
            {dryRun ? <ShieldCheck size={13} /> : <ShieldAlert size={13} />}
            {dryRun ? 'DRY-RUN: ON' : 'LIVE MODE'}
          </button>

          <button onClick={() => setMaskSerial((v) => !v)} className="dft-btn" style={{ padding: '3px 8px', fontSize: 11 }}>
            {maskSerial ? 'Serial: Masked' : 'Serial: Full'}
          </button>

          <div style={{ display: 'flex', alignItems: 'center', gap: 2, marginLeft: 4 }}>
            <button className="dft-btn" style={{ padding: '3px 7px', border: 'none', background: 'transparent' }} onClick={() => api?.windowControl('minimize')}>
              <Minus size={13} />
            </button>
            <button className="dft-btn" style={{ padding: '3px 7px', border: 'none', background: 'transparent' }} onClick={() => api?.windowControl('maximize')}>
              <Square size={11} />
            </button>
            <button className="dft-btn" style={{ padding: '3px 7px', border: 'none', background: 'transparent', color: '#ef4444' }} onClick={() => api?.windowControl('close')}>
              <X size={13} />
            </button>
          </div>
        </div>
      </header>

      {/* BODY: LEFT VERTICAL BRAND SIDEBAR + CENTER OPERATIONS + RIGHT LOG CONSOLE */}
      <div style={{ flex: 1, display: 'flex', minHeight: 0 }}>
        {/* LEFT VERTICAL BRAND SIDEBAR (DFT PRO STYLE) */}
        <nav
          style={{
            width: 122,
            background: '#171921',
            borderRight: '1px solid #323748',
            display: 'flex',
            flexDirection: 'column',
            padding: 6,
            gap: 4,
            overflowY: 'auto',
            flexShrink: 0,
          }}
        >
          {SIDEBAR_BRANDS.map((tab) => {
            const Icon = tab.icon;
            const active = activeTab === tab.id;
            return (
              <button
                key={tab.id}
                onClick={() => setActiveTab(tab.id)}
                style={{
                  display: 'flex',
                  alignItems: 'center',
                  gap: 8,
                  padding: '9px 8px',
                  borderRadius: 3,
                  border: active ? '1px solid #0095ff' : '1px solid transparent',
                  borderLeft: active ? '3px solid #2ec4ff' : '3px solid transparent',
                  background: active ? '#252b3b' : 'transparent',
                  color: active ? '#ffffff' : '#9aa3b8',
                  cursor: 'pointer',
                  textAlign: 'left',
                }}
              >
                <Icon size={16} color={active ? '#2ec4ff' : '#6c758d'} />
                <div>
                  <div style={{ fontSize: 11.5, fontWeight: active ? 700 : 600 }}>{tab.label}</div>
                  <div style={{ fontSize: 9.5, color: active ? '#2ec4ff' : '#6c758d' }}>{tab.sub}</div>
                </div>
              </button>
            );
          })}
        </nav>

        {/* CENTER + RIGHT AREA */}
        <div style={{ flex: 1, display: 'flex', flexDirection: 'column', minWidth: 0 }}>
          {/* TOP CONNECTION / PORT BAR */}
          <div
            style={{
              display: 'flex',
              alignItems: 'center',
              gap: 10,
              padding: '7px 10px',
              background: '#1b1e27',
              borderBottom: '1px solid #323748',
              flexWrap: 'wrap',
              flexShrink: 0,
            }}
          >
            <div style={{ display: 'flex', alignItems: 'center', gap: 5 }}>
              <Smartphone size={13} color="#2ec4ff" />
              <span style={{ color: '#9aa3b8', fontWeight: 600 }}>ADB:</span>
              <select className="dft-input" style={{ minWidth: 175 }} value={selectedAdbSerial} onChange={(e) => setSelectedAdbSerial(e.target.value)}>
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

            <div style={{ display: 'flex', alignItems: 'center', gap: 5 }}>
              <Wrench size={13} color="#f59e0b" />
              <span style={{ color: '#9aa3b8', fontWeight: 600 }}>Fastboot:</span>
              <select className="dft-input" style={{ minWidth: 150 }} value={selectedFastbootSerial} onChange={(e) => setSelectedFastbootSerial(e.target.value)}>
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

            <div style={{ marginLeft: 'auto', display: 'flex', alignItems: 'center', gap: 8 }}>
              <label style={{ display: 'flex', alignItems: 'center', gap: 4, color: '#9aa3b8', cursor: 'pointer' }}>
                <input type="checkbox" checked={autoPoll} onChange={(e) => setAutoPoll(e.target.checked)} />
                Auto-Scan
              </label>
              <button className="dft-btn" style={{ padding: '4px 10px' }} onClick={refreshDevices}>
                <RefreshCw size={12} /> Refresh
              </button>
            </div>
          </div>

          {/* 2-COLUMN SPLIT: CENTER OPERATIONS (56%) + RIGHT LOG CONSOLE (44%) */}
          <div style={{ flex: 1, display: 'flex', minHeight: 0 }}>
            <div style={{ flex: '0 0 56%', padding: 10, overflowY: 'auto', borderRight: '1px solid #323748', display: 'flex', flexDirection: 'column', gap: 10 }}>
              {/* SMART XIAOMI USB / ADB HELPER */}
              {xiaomiMtpWithoutAdb && (
                <div
                  style={{
                    background: 'rgba(245, 158, 11, 0.12)',
                    border: '1px solid #f59e0b',
                    borderRadius: 3,
                    padding: '8px 10px',
                    color: '#fde68a',
                    fontSize: 11.5,
                    lineHeight: 1.45,
                  }}
                >
                  <b>Xiaomi USB Algılandı (MTP / VID_2717):</b> Telefonunuz bağlı ancak <b>USB Hata Ayıklama (ADB)</b> kapalı olduğu için `adb devices` listesinde görünmüyor.
                  <br />
                  Telefondan <i>Ayarlar → Telefon Hakkında → MIUI/HyperOS Sürümüne 7 kez dokun → Ek Ayarlar → Geliştirici Seçenekleri → USB Hata Ayıklama</i> açıp USB kablosunda "Dosya Aktarımı" seçin ve ekrandaki izni onaylayın.
                </div>
              )}

              {/* XIAOMI TAB */}
              {activeTab === 'xiaomi' && (
                <>
                  <div style={{ display: 'flex', gap: 4, borderBottom: '1px solid #323748', paddingBottom: 6 }}>
                    <button className={xiaomiSubTab === 'service' ? 'dft-btn dft-btn-primary' : 'dft-btn'} onClick={() => setXiaomiSubTab('service')}>
                      ADB / Fastboot
                    </button>
                    <button className={xiaomiSubTab === 'flash' ? 'dft-btn dft-btn-primary' : 'dft-btn'} onClick={() => setXiaomiSubTab('flash')}>
                      Flasher / Slot A-B
                    </button>
                    <button className={xiaomiSubTab === 'imei-diag' ? 'dft-btn dft-btn-primary' : 'dft-btn'} onClick={() => setXiaomiSubTab('imei-diag')}>
                      IMEI / Baseband
                    </button>
                  </div>

                  {xiaomiSubTab === 'service' && (
                    <>
                      <div className="dft-group">
                        <span className="dft-group-title">Xiaomi ADB Service</span>
                        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 6 }}>
                          <button className="dft-btn dft-btn-primary" disabled={!selectedAdbSerial || busy} onClick={handleReadAdbInfo}>
                            <Info size={13} /> Read Info
                          </button>
                          <button className="dft-btn" disabled={!selectedAdbSerial || busy} onClick={handleScreenshot}>
                            <Camera size={13} /> Screenshot
                          </button>
                          <button className="dft-btn dft-btn-amber" disabled={!selectedAdbSerial || busy} onClick={handleSideloadZip}>
                            <FileArchive size={13} /> Sideload ZIP
                          </button>
                          <button className="dft-btn" disabled={!selectedAdbSerial || busy} onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'recovery' })}>
                            Reboot Recovery
                          </button>
                          <button className="dft-btn" disabled={!selectedAdbSerial || busy} onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'bootloader' })}>
                            Reboot Fastboot
                          </button>
                          <button className="dft-btn dft-btn-amber" disabled={!selectedAdbSerial || busy} onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'edl' })}>
                            Reboot EDL (9008)
                          </button>
                        </div>
                      </div>

                      <div className="dft-group">
                        <span className="dft-group-title">Fastboot & Anti-Rollback</span>
                        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 6 }}>
                          <button className="dft-btn dft-btn-primary" disabled={!selectedFastbootSerial || busy} onClick={handleReadFastbootInfo}>
                            <Info size={13} /> Read Vars
                          </button>
                          <button className="dft-btn" disabled={!selectedFastbootSerial || busy} onClick={() => runActionWithSafety({ kind: 'fastboot-reboot', serial: selectedFastbootSerial, mode: 'normal' })}>
                            <RotateCcw size={13} /> Reboot System
                          </button>
                          <button className="dft-btn" disabled={!selectedFastbootSerial || busy} onClick={() => runActionWithSafety({ kind: 'fastboot-reboot', serial: selectedFastbootSerial, mode: 'fastbootd' })}>
                            Reboot FastbootD
                          </button>
                        </div>
                      </div>
                    </>
                  )}

                  {xiaomiSubTab === 'flash' && (
                    <div className="dft-group">
                      <span className="dft-group-title">Safe Partition Flash & A/B Slot</span>
                      <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                        <div style={{ display: 'flex', gap: 6 }}>
                          <button className="dft-btn" disabled={!selectedFastbootSerial || busy} onClick={() => runActionWithSafety({ kind: 'fastboot-set-slot', serial: selectedFastbootSerial, slot: 'a' })}>
                            Set Active Slot A
                          </button>
                          <button className="dft-btn" disabled={!selectedFastbootSerial || busy} onClick={() => runActionWithSafety({ kind: 'fastboot-set-slot', serial: selectedFastbootSerial, slot: 'b' })}>
                            Set Active Slot B
                          </button>
                        </div>
                        <div style={{ display: 'flex', gap: 6 }}>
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
                            onClick={() => runActionWithSafety({ kind: 'fastboot-flash', serial: selectedFastbootSerial, partition: flashPart, imagePath: flashImgPath })}
                          >
                            <Play size={12} /> Flash
                          </button>
                        </div>
                      </div>
                    </div>
                  )}

                  {xiaomiSubTab === 'imei-diag' && (
                    <div className="dft-group">
                      <span className="dft-group-title">IMEI / Baseband Diagnostics</span>
                      <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                        <div
                          style={{
                            background: 'rgba(239, 68, 68, 0.12)',
                            border: '1px solid #ef4444',
                            borderRadius: 3,
                            padding: 8,
                            color: '#fca5a5',
                            fontSize: 11.5,
                            lineHeight: 1.45,
                          }}
                        >
                          <b>YASAL UYARI (Ülkeden Ülkeye Yasaklı İşlem):</b> IMEI değiştirme / yazma / klonlama Türkiye Cumhuriyeti (5809 sayılı kanun) ve pek çok ülkede yasa dışıdır. Bu araçta IMEI değiştirme özelliği <b>yer almaz</b>; yalnızca cihazın mevcut Baseband / Modem / EFS sağlığını okuma ve teşhis etme desteği sunulur.
                        </div>
                        <div style={{ display: 'flex', gap: 6 }}>
                          <button className="dft-btn dft-btn-primary" disabled={!selectedAdbSerial || busy} onClick={handleReadAdbInfo}>
                            <Info size={13} /> Read Baseband & Radio Status
                          </button>
                        </div>
                      </div>
                    </div>
                  )}

                  {fastbootInfo && (
                    <div className="dft-group">
                      <span className="dft-group-title">Fastboot Variables</span>
                      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 6 }}>
                        {[
                          ['Product', fastbootInfo.product],
                          ['Unlocked', fastbootInfo.unlocked],
                          ['Anti-Rollback', fastbootInfo.antiRollback ?? 'N/A'],
                          ['Current Slot', fastbootInfo.currentSlot],
                          ['Secure', fastbootInfo.secure],
                          ['FastbootD', fastbootInfo.isUserspace],
                        ].map(([k, v]) => (
                          <div key={k} style={{ background: '#161820', border: '1px solid #323748', padding: '5px 8px' }}>
                            <div style={{ fontSize: 10, color: '#6c758d' }}>{k}</div>
                            <div className="mono" style={{ fontSize: 11.5 }}>{v}</div>
                          </div>
                        ))}
                      </div>
                    </div>
                  )}
                </>
              )}

              {/* SAMSUNG / ANDROID */}
              {(activeTab === 'samsung' || activeTab === 'adb-general') && (
                <div className="dft-group">
                  <span className="dft-group-title">{activeTab === 'samsung' ? 'Samsung ADB / Download' : 'Android ADB Service'}</span>
                  <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 6 }}>
                    <button className="dft-btn dft-btn-primary" disabled={!selectedAdbSerial || busy} onClick={handleReadAdbInfo}>
                      <Info size={13} /> Read Info
                    </button>
                    <button className="dft-btn" disabled={!selectedAdbSerial || busy} onClick={handleScreenshot}>
                      <Camera size={13} /> Screenshot
                    </button>
                    <button className="dft-btn" disabled={!selectedAdbSerial || busy} onClick={handleInstallApk}>
                      <Package size={13} /> Install APK
                    </button>
                    <button className="dft-btn" disabled={!selectedAdbSerial || busy} onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'normal' })}>
                      <Power size={13} /> Reboot Normal
                    </button>
                    <button className="dft-btn" disabled={!selectedAdbSerial || busy} onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'recovery' })}>
                      Reboot Recovery
                    </button>
                    <button className="dft-btn dft-btn-amber" disabled={!selectedAdbSerial || busy} onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'bootloader' })}>
                      {activeTab === 'samsung' ? 'Download Mode' : 'Bootloader'}
                    </button>
                  </div>
                </div>
              )}

              {/* MEDIATEK / QUALCOMM / UNISOC */}
              {(activeTab === 'mediatek' || activeTab === 'qualcomm' || activeTab === 'unisoc') && (
                <div className="dft-group">
                  <span className="dft-group-title">
                    {activeTab === 'mediatek' ? 'MediaTek BROM / Preloader' : activeTab === 'qualcomm' ? 'Qualcomm EDL 9008' : 'Unisoc / SPD'}
                  </span>
                  <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                    {activeTab === 'qualcomm' && (
                      <div>
                        <button className="dft-btn dft-btn-amber" disabled={!selectedAdbSerial || busy} onClick={() => runActionWithSafety({ kind: 'adb-reboot', serial: selectedAdbSerial, mode: 'edl' })}>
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
                        <div key={i} style={{ background: '#161820', border: '1px solid #0095ff', padding: 8 }}>
                          <div style={{ fontWeight: 700, color: '#2ec4ff' }}>{p.port} — {p.name}</div>
                          <div className="mono" style={{ fontSize: 11, color: '#9aa3b8' }}>{p.pnpDeviceId}</div>
                        </div>
                      ))}
                  </div>
                </div>
              )}

              {/* APPS & BLOAT */}
              {activeTab === 'apps-bloat' && (
                <div className="dft-group" style={{ flex: 1, display: 'flex', flexDirection: 'column', minHeight: 220 }}>
                  <span className="dft-group-title">App & Bloatware ({filteredPackages.length})</span>
                  <div style={{ display: 'flex', gap: 6, marginBottom: 8 }}>
                    <button className="dft-btn dft-btn-primary" disabled={!selectedAdbSerial || busy} onClick={handleLoadPackages}>
                      <RefreshCw size={12} /> Load
                    </button>
                    <div style={{ position: 'relative', flex: 1 }}>
                      <Search size={12} style={{ position: 'absolute', left: 8, top: 8, color: '#6c758d' }} />
                      <input className="dft-input" style={{ width: '100%', paddingLeft: 24 }} placeholder="Search package..." value={pkgSearch} onChange={(e) => setPkgSearch(e.target.value)} />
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
                      <div key={pkg.packageName} style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', padding: '5px 8px', background: '#161820', border: '1px solid #323748', gap: 6 }}>
                        <span className="mono" style={{ fontSize: 11, overflow: 'hidden', textOverflow: 'ellipsis' }}>{pkg.packageName}</span>
                        <div style={{ display: 'flex', gap: 4 }}>
                          {pkg.isEnabled ? (
                            <button className="dft-btn" style={{ padding: '2px 7px', fontSize: 10.5 }} onClick={() => runActionWithSafety({ kind: 'adb-disable-pkg', serial: selectedAdbSerial, packageName: pkg.packageName })}>
                              Disable
                            </button>
                          ) : (
                            <button className="dft-btn dft-btn-emerald" style={{ padding: '2px 7px', fontSize: 10.5 }} onClick={() => runActionWithSafety({ kind: 'adb-enable-pkg', serial: selectedAdbSerial, packageName: pkg.packageName })}>
                              Enable
                            </button>
                          )}
                          <button className="dft-btn dft-btn-amber" style={{ padding: '2px 7px', fontSize: 10.5 }} onClick={() => runActionWithSafety({ kind: 'adb-uninstall-user-pkg', serial: selectedAdbSerial, packageName: pkg.packageName })}>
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
                  <span className="dft-group-title">Partition Manager</span>
                  <div style={{ display: 'flex', gap: 6, marginBottom: 8, flexWrap: 'wrap' }}>
                    <button className="dft-btn dft-btn-primary" disabled={!selectedAdbSerial || busy} onClick={handleLoadPartitions}>
                      <HardDrive size={12} /> Read Partitions
                    </button>
                    <div style={{ marginLeft: 'auto', display: 'flex', gap: 6 }}>
                      <select className="dft-input" value={erasePart} onChange={(e) => setErasePart(e.target.value)}>
                        <option value="cache">cache (Safe)</option>
                        <option value="metadata">metadata (Safe)</option>
                        <option value="userdata">userdata (Reset!)</option>
                        <option value="efs">efs (Blocked)</option>
                      </select>
                      <button className="dft-btn dft-btn-danger" disabled={!selectedFastbootSerial || busy} onClick={() => runActionWithSafety({ kind: 'fastboot-erase', serial: selectedFastbootSerial, partition: erasePart })}>
                        <Trash2 size={12} /> Erase
                      </button>
                    </div>
                  </div>
                  {partitions.length > 0 && (
                    <table style={{ width: '100%', borderCollapse: 'collapse', fontSize: 11 }}>
                      <thead>
                        <tr style={{ textAlign: 'left', color: '#9aa3b8', borderBottom: '1px solid #323748' }}>
                          <th style={{ padding: 5 }}>Name</th>
                          <th style={{ padding: 5 }}>Mount</th>
                          <th style={{ padding: 5 }}>Size</th>
                          <th style={{ padding: 5 }}>Guard</th>
                        </tr>
                      </thead>
                      <tbody>
                        {partitions.map((p, i) => (
                          <tr key={i} style={{ borderBottom: '1px solid #282c3a' }}>
                            <td className="mono" style={{ padding: 5, color: '#2ec4ff' }}>{p.name}</td>
                            <td className="mono" style={{ padding: 5 }}>{p.mountPoint}</td>
                            <td className="mono" style={{ padding: 5 }}>{p.sizeHuman}</td>
                            <td style={{ padding: 5 }}>
                              {p.isCritical ? (
                                <span style={{ color: '#ef4444', display: 'inline-flex', alignItems: 'center', gap: 3 }}>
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

              {/* PORTS / USB */}
              {activeTab === 'ports-drivers' && (
                <div className="dft-group">
                  <span className="dft-group-title">Windows COM & USB Ports</span>
                  <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
                    {comPorts.map((p, idx) => (
                      <div key={idx} style={{ background: '#161820', border: '1px solid #323748', padding: 8, display: 'flex', justifyContent: 'space-between' }}>
                        <div>
                          <div style={{ fontWeight: 700 }}><span style={{ color: '#2ec4ff' }}>[{p.port}]</span> {p.name}</div>
                          <div className="mono" style={{ fontSize: 10.5, color: '#6c758d' }}>{p.pnpDeviceId}</div>
                        </div>
                        <span style={{ color: '#2ec4ff', fontWeight: 700 }}>{p.chipHint}</span>
                      </div>
                    ))}
                  </div>
                </div>
              )}

              {/* DEVICE TELEMETRY */}
              {deviceInfo && (
                <div className="dft-group">
                  <span className="dft-group-title">Device Information</span>
                  <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 6 }}>
                    {[
                      ['Brand / Model', `${deviceInfo.brand} ${deviceInfo.model}`],
                      ['Codename', deviceInfo.codename],
                      ['Android / SDK', `${deviceInfo.androidVersion} (API ${deviceInfo.sdkVersion})`],
                      ['Security Patch', deviceInfo.securityPatch],
                      ['Baseband / Radio', deviceInfo.baseband ?? 'Unknown'],
                      ['IMEI / EFS Check', deviceInfo.imeiStatus ?? 'Unknown'],
                      ['Bootloader', deviceInfo.bootloader],
                      ['Battery', `${deviceInfo.batteryLevel} (${deviceInfo.batteryTemp})`],
                      ['RAM / Storage', `${deviceInfo.ramTotal} | ${deviceInfo.storageSummary}`],
                    ].map(([k, v]) => (
                      <div key={k} style={{ background: '#161820', border: '1px solid #323748', padding: '5px 8px' }}>
                        <div style={{ fontSize: 10, color: '#6c758d' }}>{k}</div>
                        <div className="mono" style={{ fontSize: 11, wordBreak: 'break-word' }}>{v}</div>
                      </div>
                    ))}
                  </div>
                </div>
              )}
            </div>

            {/* RIGHT FULL-HEIGHT OPERATION LOG */}
            <aside style={{ flex: '0 0 44%', background: '#13151b', display: 'flex', flexDirection: 'column', minWidth: 0 }}>
              <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', padding: '7px 10px', background: '#1b1e27', borderBottom: '1px solid #323748' }}>
                <span style={{ display: 'flex', alignItems: 'center', gap: 6, fontWeight: 700, color: '#2ec4ff' }}>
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

              <div className="mono" style={{ flex: 1, overflowY: 'auto', padding: '8px 10px', fontSize: 11.5, lineHeight: 1.5, userSelect: 'text' }}>
                {logs.map((entry) => {
                  const color =
                    entry.level === 'OK'
                      ? '#16c784'
                      : entry.level === 'WARN'
                      ? '#f59e0b'
                      : entry.level === 'ERR'
                      ? '#ef4444'
                      : entry.level === 'CMD'
                      ? '#2ec4ff'
                      : '#9aa3b8';
                  return (
                    <div key={entry.id} style={{ whiteSpace: 'pre-wrap', wordBreak: 'break-word' }}>
                      <span style={{ color: '#565e73' }}>[{entry.timestamp}] </span>
                      <span style={{ color, fontWeight: 700 }}>[{entry.level}] </span>
                      <span style={{ color: '#6c758d' }}>{entry.source}: </span>
                      <span style={{ color: '#e8ecf4' }}>{entry.message}</span>
                    </div>
                  );
                })}
              </div>

              <div style={{ padding: '8px 10px', background: '#1b1e27', borderTop: '1px solid #323748' }}>
                <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: 10.5, color: '#9aa3b8', marginBottom: 4 }}>
                  <span>{busy ? 'Executing...' : 'Ready'}</span>
                  <span>{progress}%</span>
                </div>
                <div style={{ height: 8, background: '#13151b', border: '1px solid #323748', borderRadius: 2, overflow: 'hidden' }}>
                  <div style={{ width: `${progress}%`, height: '100%', background: 'linear-gradient(90deg, #0078d4, #2ec4ff)', transition: 'width 0.2s ease' }} />
                </div>
              </div>
            </aside>
          </div>
        </div>
      </div>

      {/* BOTTOM STATUS BAR */}
      <footer
        style={{
          height: 24,
          background: '#171921',
          borderTop: '1px solid #323748',
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          padding: '0 10px',
          fontSize: 11,
          color: '#9aa3b8',
          flexShrink: 0,
        }}
      >
        <div style={{ display: 'flex', gap: 14 }}>
          <span>ADB: <b style={{ color: tools.adbPath ? '#16c784' : '#ef4444' }}>{tools.adbPath ? 'READY' : 'MISSING'}</b></span>
          <span>Fastboot: <b style={{ color: tools.fastbootPath ? '#16c784' : '#ef4444' }}>{tools.fastbootPath ? 'READY' : 'MISSING'}</b></span>
          <span>Mode: <b style={{ color: dryRun ? '#16c784' : '#f59e0b' }}>{dryRun ? 'SAFE DRY-RUN' : 'LIVE HARDWARE'}</b></span>
        </div>
        <div>
          <Activity size={11} style={{ display: 'inline', marginRight: 4, color: '#2ec4ff' }} />
          OpenDFT Pro — Safe & Legal Diagnostics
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
