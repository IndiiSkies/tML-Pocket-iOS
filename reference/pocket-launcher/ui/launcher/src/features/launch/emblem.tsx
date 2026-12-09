import { useEffect, useState } from 'react';
import { readAnimation } from './animation-store';

export function LaunchEmblem({ animate = false, custom = false }: { animate?: boolean; custom?: boolean }) {
  const [src, setSrc] = useState('');
  const [reduced, setReduced] = useState(() => matchMedia('(prefers-reduced-motion: reduce)').matches);
  useEffect(() => {
    const query = matchMedia('(prefers-reduced-motion: reduce)');
    const update = () => setReduced(query.matches);
    query.addEventListener('change', update);
    return () => query.removeEventListener('change', update);
  }, []);
  const playing = animate && !reduced;
  useEffect(() => {
    if (!custom) return;
    let revision = 0;
    let url = '';
    const refresh = async () => {
      const current = ++revision;
      const data = await readAnimation().catch(() => undefined);
      if (current !== revision) return;
      URL.revokeObjectURL(url);
      url = data ? URL.createObjectURL(playing ? data.image : data.still) : '';
      setSrc(url);
    };
    void refresh();
    window.addEventListener('launcher:loading-animation', refresh);
    return () => {
      ++revision;
      URL.revokeObjectURL(url);
      window.removeEventListener('launcher:loading-animation', refresh);
    };
  }, [custom, playing]);
  return <div className="game-launch-emblem" aria-hidden="true">
    {custom && src ? <img src={src} alt="" /> : <i className="launch-campfire" data-playing={playing} />}
  </div>;
}
