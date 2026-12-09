import { useEffect, useState } from 'react';
import { nativeRequest } from '../../native/bridge';
import { ControlFace, controlBounds, previewLayout, type Profile } from './controls-editor';
import { useControlArtwork } from './control-artwork';
import { useLauncher } from '../../state/launcher';
import { useTranslation } from '../../i18n';
import './layout-thumbnail.css';

const viewport = { width: 1920, height: 1080 };

export function LayoutThumbnail({
  id,
  revision,
  showGameBackground,
}: {
  id: string;
  revision: number;
  showGameBackground: boolean;
}) {
  const [profile, setProfile] = useState<Profile>();
  const { nativeState } = useLauncher();
  const { t } = useTranslation();
  const textures = useControlArtwork(nativeState, profile);
  useEffect(() => {
    let mounted = true;
    nativeRequest<Profile>('controls.packs.preview', { id })
      .then((result) => {
        if (mounted) setProfile(result);
      })
      .catch(() => {
        if (mounted) setProfile(undefined);
      });
    return () => {
      mounted = false;
    };
  }, [id, revision]);

  if (!profile || !textures) return null;
  const { controls, customControls, builtInMode } = previewLayout(profile, viewport);
  if (!textures.JoystickPad && controls.some((entry) => !entry.Appearance && !entry.Launcher && !entry.CustomTexture)) {
    return <span role="status">{t('控件预览加载失败')}</span>;
  }
  return (
    <div className="layout-thumbnail" data-game-background={showGameBackground} aria-hidden="true">
      {controls.map((entry) => {
        const data = entry.Launcher?.Data;
        if (data?.isVisible === false) return null;
        const { x, y, width, height } = controlBounds(entry, profile, !!customControls, viewport);
        const previewWidth = Math.min(1, width * 1.25);
        const previewHeight = Math.min(1, height * 1.25);
        const center = (position: number, size: number) =>
          Math.max(size / 2, Math.min(1 - size / 2, position));
        return (
          <span
            key={entry.Id}
            className="thumbnail-control controls-preview-control"
            data-native-control={!data}
            data-textured={
              !!textures.JoystickPad || !!entry.CustomTexture || data?.type === 'button'
            }
            style={{
              left: center(x, previewWidth) * 100 + '%',
              top: center(y, previewHeight) * 100 + '%',
              width: previewWidth * 100 + '%',
              height: previewHeight * 100 + '%',
              borderRadius:
                entry.CustomTexture || entry.Appearance ? 0 : !data || data.shape === 'CIRCLE' || data.type !== 'button' ? '50%' : '3px',
              rotate: Number(data?.rotation ?? 0) + 'deg',
              opacity: showGameBackground ? (profile.Opacity ?? 0.78) : 1,
            }}
          >
            <ControlFace
              entry={entry}
              textures={textures}
              builtIn={!customControls}
              mode={builtInMode}
              jumpHint={profile.JoystickUpJumps !== false}
              width={previewWidth * viewport.width}
              height={previewHeight * viewport.height}
            />
          </span>
        );
      })}
    </div>
  );
}
