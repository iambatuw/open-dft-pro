import React from 'react';
import { AlertTriangle, ShieldAlert, ShieldCheck, Terminal, X } from 'lucide-react';
import type { CommandPreview } from '../../shared/types';

interface ConfirmModalProps {
  preview: CommandPreview | null;
  dryRun: boolean;
  onCancel: () => void;
  onConfirm: () => void;
}

export const ConfirmModal: React.FC<ConfirmModalProps> = ({
  preview,
  dryRun,
  onCancel,
  onConfirm,
}) => {
  if (!preview) return null;

  const isBlocked = Boolean(preview.blocked);
  const riskColor =
    preview.risk === 'high'
      ? '#ef4444'
      : preview.risk === 'caution'
      ? '#f59e0b'
      : '#10b981';

  return (
    <div
      style={{
        position: 'fixed',
        inset: 0,
        background: 'rgba(2, 6, 14, 0.82)',
        display: 'flex',
        alignItems: 'center',
        justifyContent: 'center',
        zIndex: 1000,
        padding: 16,
      }}
    >
      <div
        className="dft-card"
        style={{
          width: '100%',
          maxWidth: 540,
          borderColor: isBlocked ? '#ef4444' : riskColor,
          boxShadow: '0 20px 50px rgba(0,0,0,0.65)',
        }}
      >
        <div className="dft-card-header" style={{ color: isBlocked ? '#f87171' : riskColor }}>
          <span style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            {isBlocked ? <ShieldAlert size={16} /> : <AlertTriangle size={16} />}
            {isBlocked ? 'BLOCKED BY SAFETY GUARD' : 'OPERATION SAFETY CHECK'}
          </span>
          <button
            onClick={onCancel}
            style={{
              background: 'transparent',
              border: 'none',
              color: '#94a3b8',
              cursor: 'pointer',
            }}
            aria-label="Close modal"
          >
            <X size={16} />
          </button>
        </div>

        <div style={{ padding: 16, display: 'flex', flexDirection: 'column', gap: 12 }}>
          <div style={{ fontSize: 13, fontWeight: 600, color: '#f1f5f9' }}>
            {preview.description}
          </div>

          <div
            style={{
              background: '#070b12',
              border: '1px solid #1e293b',
              borderRadius: 4,
              padding: '8px 10px',
              display: 'flex',
              alignItems: 'center',
              gap: 8,
            }}
          >
            <Terminal size={14} color="#38bdf8" />
            <code className="mono" style={{ fontSize: 12, color: '#38bdf8', wordBreak: 'break-all' }}>
              {preview.displayCommand}
            </code>
          </div>

          {isBlocked && preview.blockReason && (
            <div
              style={{
                background: 'rgba(239, 68, 68, 0.12)',
                border: '1px solid rgba(239, 68, 68, 0.4)',
                borderRadius: 4,
                padding: 10,
                color: '#fca5a5',
                fontSize: 12,
                lineHeight: 1.45,
              }}
            >
              {preview.blockReason}
            </div>
          )}

          {preview.warnings.length > 0 && (
            <div
              style={{
                background: 'rgba(245, 158, 11, 0.1)',
                border: '1px solid rgba(245, 158, 11, 0.35)',
                borderRadius: 4,
                padding: 10,
                display: 'flex',
                flexDirection: 'column',
                gap: 4,
              }}
            >
              {preview.warnings.map((w, i) => (
                <div key={i} style={{ color: '#fcd34d', fontSize: 12, lineHeight: 1.4 }}>
                  • {w}
                </div>
              ))}
            </div>
          )}

          {dryRun && !isBlocked && (
            <div
              style={{
                display: 'flex',
                alignItems: 'center',
                gap: 6,
                fontSize: 12,
                color: '#34d399',
                background: 'rgba(16, 185, 129, 0.1)',
                border: '1px solid rgba(16, 185, 129, 0.3)',
                padding: '6px 10px',
                borderRadius: 4,
              }}
            >
              <ShieldCheck size={15} />
              Safe Dry-Run Mode is ON — command will be simulated without modifying the device.
            </div>
          )}

          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8, marginTop: 4 }}>
            <button className="dft-btn" onClick={onCancel}>
              Cancel
            </button>
            {!isBlocked && (
              <button
                className={dryRun ? 'dft-btn dft-btn-emerald' : preview.risk === 'high' ? 'dft-btn dft-btn-danger' : 'dft-btn dft-btn-amber'}
                onClick={onConfirm}
              >
                {dryRun ? 'Simulate (Dry-Run)' : 'Confirm & Execute'}
              </button>
            )}
          </div>
        </div>
      </div>
    </div>
  );
};
