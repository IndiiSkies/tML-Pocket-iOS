import { useState } from 'react';

export function usePreviewLayer(layer: 'background' | 'interface') {
  const key = `tml-controls-preview-${layer}`;
  const [visible, setVisible] = useState(() => {
    try {
      return localStorage.getItem(key) === 'true';
    } catch {
      return false;
    }
  });
  function changeVisibility(show: boolean) {
    setVisible(show);
    try {
      localStorage.setItem(key, String(show));
    } catch {
      // Keep the preference for this session when storage is unavailable.
    }
  }
  return [visible, changeVisibility] as const;
}
