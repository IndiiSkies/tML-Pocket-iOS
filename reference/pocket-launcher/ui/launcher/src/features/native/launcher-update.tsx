import { createContext, useCallback, useContext, useEffect, useRef, useState, type ReactNode } from 'react';
import { Button } from '../../components/ui';
import { useTranslation } from '../../i18n';
import { nativeRequest } from '../../native/bridge';
import { useLauncher } from '../../state/launcher';

interface Release {
  tag: string;
  title: string;
  notes: string;
  publishedAt: string;
}

function versionParts(value: string) {
  if (!/^v?\d+(?:\.\d+)*$/i.test(value)) throw new Error('无法识别发布版本号');
  return value.replace(/^v/i, '').split('.').map(Number);
}

function newer(tag: string, installed: string) {
  const release = versionParts(tag);
  const current = versionParts(installed);
  for (let i = 0; i < Math.max(release.length, current.length); i++) {
    const diff = (release[i] ?? 0) - (current[i] ?? 0);
    if (diff) return diff > 0;
  }
  return false;
}

const UpdateContext = createContext({ checking: false, check: () => {} });
export const useLauncherUpdate = () => useContext(UpdateContext);

export function LauncherUpdateProvider({ children }: { children: ReactNode }) {
  const { nativeState, nativeMode, dialog, openDialog, closeDialog, notify } = useLauncher();
  const { t, locale } = useTranslation();
  const version = nativeState?.appVersion;
  const [checking, setChecking] = useState(false);
  const [pending, setPending] = useState<{ release: Release; manual: boolean }>();
  const running = useRef(false);
  const manualRequest = useRef(false);
  const started = useRef(false);

  const check = useCallback(async (manual: boolean) => {
    if (!version) return;
    if (manual) manualRequest.current = true;
    if (running.current) return;
    running.current = true;
    setChecking(true);
    try {
      const release = await nativeRequest<Release>('launcher.update');
      if (newer(release.tag, version)) {
        setPending({ release, manual: manualRequest.current });
      } else if (manualRequest.current) {
        openDialog({ title: t('已是最新版本'), description: 'tML Pocket Launcher · ' + version });
      }
    } catch (error) {
      if (manualRequest.current) openDialog({ title: t('检查更新失败'), description: t((error as Error).message) });
    } finally {
      running.current = false;
      manualRequest.current = false;
      setChecking(false);
    }
  }, [version, openDialog, t]);

  useEffect(() => {
    if (!nativeMode || !version || started.current) return;
    started.current = true;
    void check(false);
  }, [check, nativeMode, version]);

  useEffect(() => {
    if (!pending || dialog?.open || !version) return;
    const { release, manual } = pending;
    setPending(undefined);
    const seen = 'tml-launcher-update-shown:' + versionParts(release.tag).join('.');
    if (!manual && localStorage.getItem(seen)) return;
    openDialog({
      title: t('启动器更新 · {version}', { version: release.tag }),
      description: t('当前版本 {version} · 发布于 {time}', {
        version, time: new Date(release.publishedAt).toLocaleString(locale),
      }),
      body: (
        <section className="launcher-release-notes">
          <h3>{release.title || release.tag}</h3>
          <div>{release.notes.trim() || t('此版本未提供更新说明。')}</div>
        </section>
      ),
      actions: <>
        <Button onClick={() => closeDialog()}>{t('忽略此版本')}</Button>
        <Button variant="primary"
          onClick={() => void nativeRequest('openExternal', { url: 'https://fireworksky.github.io/tML-Pocket-Launcher/en.html' }).catch((error: Error) => notify(t(error.message)))}>
          {t('前往下载')}
        </Button>
      </>,
    });
    localStorage.setItem(seen, '1');
  }, [pending, version, dialog?.open, openDialog, closeDialog, notify, locale, t]);

  return <UpdateContext.Provider value={{ checking, check: () => void check(true) }}>{children}</UpdateContext.Provider>;
}
