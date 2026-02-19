import { useState, useEffect } from 'react';
import type { MeshRegionMetadata, UnitSystem } from '../types';
import { DEFAULT_METADATA } from '../types';

const FT_TO_M = 0.3048;
const M_TO_FT = 1 / FT_TO_M;

interface Props {
  regionId: string;
  metadata: MeshRegionMetadata;
  unitSystem: UnitSystem;
  onApply: (metadata: MeshRegionMetadata) => void;
  onClose: () => void;
}

export function PropertyEditor({ regionId, metadata, unitSystem, onApply, onClose }: Props) {
  const [form, setForm] = useState<MeshRegionMetadata>(metadata);

  useEffect(() => {
    setForm(metadata);
  }, [metadata]);

  const update = (key: keyof MeshRegionMetadata, value: string | number) => {
    setForm((prev) => ({ ...prev, [key]: value }));
  };

  const isSI = unitSystem === 'SI';
  const lengthLabel = isSI ? 'm' : 'ft';
  // Internal state is always in feet; display converts for SI
  const toDisplay = (v: number) => isSI ? +(v * FT_TO_M).toFixed(4) : v;
  const toInternal = (v: number) => isSI ? +(v * M_TO_FT).toFixed(4) : v;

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
        <h3 style={{ margin: 0 }}>{regionId} Properties</h3>
        <button onClick={onClose} style={{ background: 'none', border: 'none', fontSize: 18, cursor: 'pointer' }}>
          x
        </button>
      </div>

      <Field label="Patch Type">
        <select value={form.patchType} onChange={(e) => update('patchType', e.target.value)}>
          <option value="TrianglePaver">TrianglePaver</option>
          <option value="Quad">Quad</option>
        </select>
      </Field>

      <Field label="Size Function">
        <select value={form.sizeFunction} onChange={(e) => update('sizeFunction', e.target.value)}>
          <option value="Constant">Constant</option>
        </select>
      </Field>

      <NumberField label={`Constant Size (${lengthLabel})`} value={toDisplay(form.constantSize)} onChange={(v) => update('constantSize', toInternal(v))} />
      <NumberField label={`Secondary Size (${lengthLabel})`} value={toDisplay(form.secondaryConstantSize)} onChange={(v) => update('secondaryConstantSize', toInternal(v))} />
      <NumberField label="Rotation (deg)" value={form.rotationDegrees} onChange={(v) => update('rotationDegrees', v)} />
      <NumberField label="Stretch Rate" value={form.stretchRate} onChange={(v) => update('stretchRate', v)} step={0.1} />
      <NumberField label="Multipoint Precision" value={form.multipointPrecision} onChange={(v) => update('multipointPrecision', v)} />
      <NumberField label="Size Tolerance" value={form.sizeTolerance} onChange={(v) => update('sizeTolerance', v)} />

      <Field label="Recipe">
        <input
          type="text"
          value={form.recipe}
          onChange={(e) => update('recipe', e.target.value)}
          style={{ width: '100%' }}
        />
      </Field>

      <div style={{ display: 'flex', gap: 8, marginTop: 16 }}>
        <button onClick={() => onApply(form)} style={{ flex: 1, padding: '8px 16px' }}>
          Apply
        </button>
        <button onClick={() => setForm(DEFAULT_METADATA)} style={{ flex: 1, padding: '8px 16px' }}>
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

function NumberField({
  label,
  value,
  onChange,
  step = 1,
}: {
  label: string;
  value: number;
  onChange: (v: number) => void;
  step?: number;
}) {
  return (
    <Field label={label}>
      <input
        type="number"
        value={value}
        step={step}
        onChange={(e) => onChange(parseFloat(e.target.value) || 0)}
        style={{ width: '100%' }}
      />
    </Field>
  );
}
