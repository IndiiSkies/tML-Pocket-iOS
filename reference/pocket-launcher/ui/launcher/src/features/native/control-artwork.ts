import { useEffect, useState } from 'react';
import { nativeRequest } from '../../native/bridge';
import type { NativeSnapshot } from '../../native/models';

export type ControlArtworkMap = Record<string, string>;
const empty: ControlArtworkMap = {};
let cache: { key: string; request: Promise<ControlArtworkMap>; textures?: ControlArtworkMap } | undefined;

function preload(key: string) {
  if (cache?.key === key) return cache.request;
  const request = nativeRequest<ControlArtworkMap>('controls.art').then(async (textures) => {
    await Promise.all(Array.from(new Set(Object.values(textures)), async (src) => {
      const image = new Image();
      image.src = src;
      await image.decode().catch(() => {});
    }));
    if (cache?.request === request) cache.textures = textures;
    return textures;
  });
  cache = { key, request };
  void request.catch(() => {
    if (cache?.request === request) cache = undefined;
  });
  return request;
}

export function useControlArtwork(snapshot: NativeSnapshot | null, profile?: { InterfaceLayout?: { Style?: string } }) {
  const key = profile && snapshot && JSON.stringify([
    snapshot.activeInstance, snapshot.packageRevision, snapshot.terrariaSource, snapshot.tml,
    snapshot.ready, snapshot.storageGranted, snapshot.preferences.controlTextureSource,
  ]);
  const [loaded, setLoaded] = useState<{ key: string; textures: ControlArtworkMap }>();
  useEffect(() => {
    if (!key) return;
    let active = true;
    void preload(key).then((textures) => {
      if (active) setLoaded({ key, textures });
    }, () => {
      if (active) setLoaded({ key, textures: empty });
    });
    return () => { active = false; };
  }, [key]);
  if (loaded && loaded.key === key) return loaded.textures;
  return cache && cache.key === key ? cache.textures : undefined;
}
