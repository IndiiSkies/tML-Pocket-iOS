import { useEffect, useRef, useState } from 'react';
import * as SliderPrimitive from '@animate-ui/react/primitives/radix-ui/slider';
import { Button } from '../../components/ui';
import { RetainedPanel } from '../../components/retained-panel';
import { useGameActions } from '../game-actions';
import { nativeRequest } from '../../native/bridge';
import type { NativeSystemMemory } from '../../native/models';
import { useTranslation } from '../../i18n';
import './memory-allocation.css';

const MIN_LIMIT_MIB = 512;

export function MemoryAllocationSetting() {
  const { t } = useTranslation();
  const { nativeState, notify } = useGameActions();
  const [liveMem, setLiveMem] = useState<NativeSystemMemory | null>(nativeState?.systemMemory ?? null);
  const [draftMiB, setDraftMiB] = useState<number | null>(null);
  const [dialogOpen, setDialogOpen] = useState(false);
  const [inputText, setInputText] = useState('');
  const inputRef = useRef<HTMLInputElement | null>(null);

  useEffect(() => {
    if (nativeState?.systemMemory) {
      setLiveMem(nativeState.systemMemory);
    }
  }, [nativeState?.systemMemory]);

  useEffect(() => {
    let active = true;
    const poll = () => {
      void nativeRequest<NativeSystemMemory>('system.memoryInfo')
        .then((info) => {
          if (active && info && info.totalMiB > 0) setLiveMem(info);
        })
        .catch(() => {});
    };
    poll();
    const timer = window.setInterval(poll, 2000);
    return () => {
      active = false;
      window.clearInterval(timer);
    };
  }, []);

  const totalMiB = Math.max(1024, liveMem?.totalMiB ?? 4096);
  const availableMiB = Math.max(0, liveMem?.availableMiB ?? Math.round(totalMiB * 0.5));
  const usedMiB = Math.max(0, liveMem?.usedMiB ?? Math.max(0, totalMiB - availableMiB));
  const maxMiB = Math.max(
    MIN_LIMIT_MIB + 256,
    Math.min(liveMem?.maxLimitMiB ?? Math.max(1024, totalMiB - 512), 16384),
  );
  const defaultLimitMiB = clamp(
    liveMem?.defaultLimitMiB ?? Math.round(totalMiB * 0.45),
    MIN_LIMIT_MIB,
    maxMiB,
  );

  const savedLimit = nativeState?.preferences.managedHeapLimitMiB ?? 0;
  const isAuto = savedLimit <= 0 && draftMiB === null;
  const effectiveMiB = clamp(
    draftMiB ?? (savedLimit > 0 ? savedLimit : defaultLimitMiB),
    MIN_LIMIT_MIB,
    maxMiB,
  );

  const persist = (nextMiB: number) => {
    const clean = nextMiB <= 0 ? 0 : clamp(Math.round(nextMiB), MIN_LIMIT_MIB, maxMiB);
    setDraftMiB(null);
    void nativeRequest('settings.save', { preferences: { managedHeapLimitMiB: clean } })
      .catch((error: Error) => notify(t(error.message)));
  };

  const step = (delta: number) => {
    persist(clamp(effectiveMiB + delta, MIN_LIMIT_MIB, maxMiB));
  };

  const openModal = () => {
    setInputText(String(effectiveMiB));
    setDialogOpen(true);
    window.setTimeout(() => {
      inputRef.current?.focus();
      inputRef.current?.select();
    }, 30);
  };

  const confirmModal = () => {
    const parsed = Number.parseInt(inputText.trim(), 10);
    if (Number.isFinite(parsed) && parsed > 0) {
      persist(clamp(parsed, MIN_LIMIT_MIB, maxMiB));
    }
    setDialogOpen(false);
  };

  const usedPct = Math.min(100, (usedMiB / totalMiB) * 100);
  const allocPct = Math.min(Math.max(0, 100 - usedPct), (effectiveMiB / totalMiB) * 100);
  const overAvailable = availableMiB > 0 && effectiveMiB > availableMiB;

  return (
    <div className="memory-alloc-block">
      <div className="memory-alloc-head">
        <div>
          <strong>{t('内存分配')}</strong>
          <p>{t('调整 tModLoader 的 .NET 托管堆上限。原生纹理与 GPU 显存另行占用，游戏内总 RAM 会高于此值。')}</p>
        </div>
        {!isAuto && (
          <Button variant="ghost" onClick={() => persist(0)}>
            {t('自动')}
          </Button>
        )}
      </div>

      <div className="memory-alloc-controls">
        <div className="memory-alloc-slider">
          <SliderPrimitive.Root
            className="slider-control"
            min={MIN_LIMIT_MIB}
            max={maxMiB}
            step={1}
            value={[effectiveMiB]}
            onValueChange={([next]) => {
              if (next !== undefined) setDraftMiB(next);
            }}
            onValueCommit={([next]) => {
              if (next !== undefined) persist(next);
            }}
          >
            <SliderPrimitive.Track className="slider-track">
              <SliderPrimitive.Range className="slider-range" />
            </SliderPrimitive.Track>
            <SliderPrimitive.Thumb
              className="slider-thumb"
              aria-label={t('内存分配')}
              aria-valuetext={`${effectiveMiB}MB`}
            />
          </SliderPrimitive.Root>
        </div>

        <div className="memory-alloc-stepper">
          <button
            type="button"
            className="memory-alloc-value-btn"
            onClick={openModal}
            aria-haspopup="dialog"
          >
            {isAuto ? `${t('自动')} · ${effectiveMiB}MB` : `${effectiveMiB}MB`}
          </button>
          <button
            type="button"
            className="memory-alloc-step-btn"
            aria-label={t('减少内存分配')}
            disabled={effectiveMiB <= MIN_LIMIT_MIB}
            onClick={(e) => step(e.shiftKey ? -64 : -1)}
          >
            ◀
          </button>
          <button
            type="button"
            className="memory-alloc-step-btn"
            aria-label={t('增加内存分配')}
            disabled={effectiveMiB >= maxMiB}
            onClick={(e) => step(e.shiftKey ? 64 : 1)}
          >
            ▶
          </button>
        </div>
      </div>

      <div className="memory-alloc-bar" data-over={overAvailable ? 'true' : 'false'}>
        <div className="memory-alloc-seg-used" style={{ width: `${usedPct}%` }} />
        <div className="memory-alloc-seg-alloc" style={{ width: `${allocPct}%` }} />
        <div className="memory-alloc-bar-labels">
          <span>{`${t('已用')}: ${usedMiB}MB / ${totalMiB}MB`}</span>
          <span>{`${isAuto ? t('自动分配') : t('已分配')}: ${effectiveMiB}MB`}</span>
        </div>
      </div>

      {overAvailable && (
        <p className="memory-alloc-warn">
          {t('当前分配已超过设备可用内存，过高设置可能导致系统强制结束游戏进程。')}
        </p>
      )}

      <RetainedPanel open={dialogOpen} modal>
        {() => (
          <dialog
            className="memory-dialog"
            aria-label={t('内存分配')}
            onCancel={(event) => {
              event.stopPropagation();
              event.preventDefault();
              setDialogOpen(false);
            }}
          >
            <h3>{t('内存分配')}</h3>
            <input
              ref={inputRef}
              className="memory-dialog-input"
              type="number"
              inputMode="numeric"
              min={MIN_LIMIT_MIB}
              max={maxMiB}
              value={inputText}
              onChange={(e) => setInputText(e.target.value)}
              onKeyDown={(e) => {
                if (e.key === 'Enter') confirmModal();
              }}
            />
            <p className="memory-dialog-hint">{`${MIN_LIMIT_MIB}MB – ${maxMiB}MB (${t('默认')}: ${defaultLimitMiB}MB)`}</p>
            <div className="memory-dialog-actions">
              <Button variant="ghost" onClick={() => { persist(0); setDialogOpen(false); }}>
                {t('自动')}
              </Button>
              <Button variant="ghost" onClick={() => setDialogOpen(false)}>
                {t('取消')}
              </Button>
              <Button variant="primary" onClick={confirmModal}>
                {t('确认')}
              </Button>
            </div>
          </dialog>
        )}
      </RetainedPanel>
    </div>
  );
}

function clamp(value: number, min: number, max: number) {
  return Math.min(max, Math.max(min, value));
}
