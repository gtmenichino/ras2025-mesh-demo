import { useState, useEffect } from 'react';
import type { ArcMetadata, UnitSystem } from '../types';
import { DEFAULT_ARC_METADATA } from '../types';

const FT_TO_M = 0.3048;
const M_TO_FT = 1 / FT_TO_M;

type SizingMode = 'size' | 'count' | 'none';

function deriveSizingMode(meta: ArcMetadata): SizingMode {
  if (meta.constantSize != null && meta.count == null) return 'size';
  if (meta.count != null && meta.constantSize == null) return 'count';
  if (meta.constantSize == null && meta.count == null) return 'none';
  return 'size'; // both non-null (legacy) → default to size
}

interface Props {
  arcId: string;
  metadata: ArcMetadata;
  unitSystem: UnitSystem;
  onApply: (metadata: ArcMetadata) => void;
  onClose: () => void;
}

export function ArcPropertyEditor({ arcId, metadata, unitSystem, onApply, onClose }: Props) {
  const [form, setForm] = useState<ArcMetadata>(metadata);

  useEffect(() => {
    setForm(metadata);
  }, [metadata]);

  const disabled = !form.enabled;
  const sizingMode = deriveSizingMode(form);

  const isSI = unitSystem === 'SI';
  const lengthLabel = isSI ? 'm' : 'ft';
  const toDisplay = (v: number | null) => v === null ? null : isSI ? +(v * FT_TO_M).toFixed(4) : v;
  const toInternal = (raw: string) => {
    if (raw === '') return '';
    const v = parseFloat(raw);
    if (isNaN(v)) return raw;
    return isSI ? String(+(v * M_TO_FT).toFixed(4)) : raw;
  };

  const handleModeChange = (mode: SizingMode) => {
    setForm((prev) => {
      switch (mode) {
        case 'size':
          return { ...prev, constantSize: prev.constantSize ?? 100, count: null };
        case 'count':
          return { ...prev, count: prev.count ?? 10, constantSize: null };
        case 'none':
          return { ...prev, constantSize: null, count: null };
      }
    });
  };

  const updateNullableNum = (key: keyof ArcMetadata, raw: string) => {
    const value = raw === '' ? null : parseFloat(raw);
    setForm((prev) => ({ ...prev, [key]: value === null || isNaN(value) ? null : value }));
  };

  const updateBool = (key: keyof ArcMetadata, value: boolean) => {
    setForm((prev) => ({ ...prev, [key]: value }));
  };

  const updateStr = (key: keyof ArcMetadata, value: string) => {
    setForm((prev) => ({ ...prev, [key]: value }));
  };

  return (
    <div
      style={{
        position: 'fixed',
        top: 0,
        right: 0,
        width: 320,
        height: '100%',
        backgroundColor: '#fff',
        boxShadow: '-2px 0 8px rgba(0,0,0,0.15)',
        zIndex: 1000,
        padding: 16,
        overflowY: 'auto',
      }}
    >
      <div style={{ display: 'flex', justifyContent: 'space-between', marginBottom: 16 }}>
        <h3 style={{ margin: 0 }}>{arcId} Properties</h3>
        <button onClick={onClose} style={{ background: 'none', border: 'none', fontSize: 18, cursor: 'pointer' }}>
          x
        </button>
      </div>

      <div style={{ marginBottom: 16, display: 'flex', alignItems: 'center', gap: 8 }}>
        <input
          type="checkbox"
          checked={form.enabled}
          onChange={(e) => updateBool('enabled', e.target.checked)}
          id="arc-enable-toggle"
        />
        <label htmlFor="arc-enable-toggle" style={{ fontSize: 14, fontWeight: 600, cursor: 'pointer' }}>
          Specify Arc Data
        </label>
      </div>

      {disabled && (
        <div
          style={{
            backgroundColor: '#f0f0f0',
            border: '1px solid #ccc',
            borderRadius: 4,
            padding: '8px 12px',
            marginBottom: 16,
            fontSize: 13,
            color: '#666',
          }}
        >
          Enable "Specify Arc Data" to customize this arc's mesh properties.
        </div>
      )}

      <fieldset disabled={disabled} style={{ border: 'none', padding: 0, margin: 0, opacity: disabled ? 0.5 : 1 }}>
        <Field label="Size Function">
          <select value={form.sizeFunction} onChange={(e) => updateStr('sizeFunction', e.target.value)}>
            <option value="Constant">Constant</option>
          </select>
        </Field>

        <Field label="Sizing Mode">
          <div style={{ display: 'flex', gap: 12 }}>
            {(['size', 'count', 'none'] as SizingMode[]).map((mode) => (
              <label key={mode} style={{ display: 'flex', alignItems: 'center', gap: 4, fontSize: 13, cursor: 'pointer' }}>
                <input
                  type="radio"
                  name="sizing-mode"
                  checked={sizingMode === mode}
                  onChange={() => handleModeChange(mode)}
                />
                {mode === 'size' ? 'Cell Size' : mode === 'count' ? 'Count' : 'Neither'}
              </label>
            ))}
          </div>
        </Field>

        {sizingMode === 'size' && (
          <NullableNumberField label={`Constant Size (${lengthLabel})`} value={toDisplay(form.constantSize)} onChange={(v) => updateNullableNum('constantSize', toInternal(v))} step={1} />
        )}
        {sizingMode === 'count' && (
          <NullableNumberField label="Count" value={form.count} onChange={(v) => updateNullableNum('count', v)} step={1} />
        )}
        <NullableNumberField label="Bias" value={form.bias} onChange={(v) => updateNullableNum('bias', v)} step={0.1} />

        <CheckboxField label="Constrain Stretching" checked={form.constrainStretching} onChange={(v) => updateBool('constrainStretching', v)} />
        <CheckboxField label="Distance Straight Line" checked={form.distanceStraightLine} onChange={(v) => updateBool('distanceStraightLine', v)} />
        <CheckboxField label="Follow Exactly" checked={form.followExactly} onChange={(v) => updateBool('followExactly', v)} />

        <NullableNumberField label="Area Weight" value={form.areaWeight} onChange={(v) => updateNullableNum('areaWeight', v)} step={0.1} />
        <NullableNumberField label="Discretize Magnetism" value={form.discretizeMagnetism} onChange={(v) => updateNullableNum('discretizeMagnetism', v)} step={0.01} />
      </fieldset>

      <div style={{ display: 'flex', gap: 8, marginTop: 16 }}>
        <button
          onClick={() => {
            const mode = deriveSizingMode(form);
            const normalized = {
              ...form,
              constantSize: mode === 'size' ? form.constantSize : null,
              count: mode === 'count' ? form.count : null,
            };
            onApply(normalized);
          }}
          style={{ flex: 1, padding: '8px 16px' }}
        >
          Apply
        </button>
        <button onClick={() => setForm({ ...DEFAULT_ARC_METADATA, count: null })} style={{ flex: 1, padding: '8px 16px' }}>
          Reset
        </button>
      </div>
    </div>
  );
}

function Field({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div style={{ marginBottom: 12 }}>
      <label style={{ display: 'block', fontSize: 12, color: '#666', marginBottom: 4 }}>{label}</label>
      {children}
    </div>
  );
}

function NullableNumberField({
  label,
  value,
  onChange,
  step = 1,
}: {
  label: string;
  value: number | null;
  onChange: (raw: string) => void;
  step?: number;
}) {
  return (
    <Field label={label}>
      <input
        type="number"
        value={value === null ? '' : value}
        step={step}
        placeholder="(default)"
        onChange={(e) => onChange(e.target.value)}
        style={{ width: '100%' }}
      />
    </Field>
  );
}

function CheckboxField({
  label,
  checked,
  onChange,
}: {
  label: string;
  checked: boolean;
  onChange: (v: boolean) => void;
}) {
  return (
    <div style={{ marginBottom: 12, display: 'flex', alignItems: 'center', gap: 8 }}>
      <input
        type="checkbox"
        checked={checked}
        onChange={(e) => onChange(e.target.checked)}
        id={`arc-${label}`}
      />
      <label htmlFor={`arc-${label}`} style={{ fontSize: 13 }}>{label}</label>
    </div>
  );
}
