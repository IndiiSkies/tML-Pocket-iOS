import { useLayoutEffect, useRef, useState } from 'react';
import { Button } from '../../components/ui';
import { useTranslation } from '../../i18n';

export function usePackRows() {
  const ref = useRef<HTMLDivElement>(null);
  const [rows, setRows] = useState(1);
  useLayoutEffect(() => {
    const node = ref.current;
    if (!node) return;
    const measure = () => setRows(Math.max(1, Math.floor((node.clientHeight + 4) / 42)));
    const observer = new ResizeObserver(measure);
    observer.observe(node);
    measure();
    return () => observer.disconnect();
  }, []);
  return { ref, rows };
}

export function PackArrows({
  index,
  total,
  change,
  layouts = false,
  disabled = false,
}: {
  index: number;
  total: number;
  change: (index: number) => void;
  layouts?: boolean;
  disabled?: boolean;
}) {
  const { t } = useTranslation();
  return (
    <div className="pack-arrows">
      <Button
        variant="ghost"
        symbol="chevron"
        aria-label={t(layouts ? '上一个布局包' : '上一页')}
        disabled={disabled || index <= 0}
        onClick={() => change(index - 1)}
      />
      <small aria-live="polite">
        {total ? index + 1 : 0}/{total}
      </small>
      <Button
        variant="ghost"
        symbol="chevron"
        aria-label={t(layouts ? '下一个布局包' : '下一页')}
        disabled={disabled || index + 1 >= total}
        onClick={() => change(index + 1)}
      />
    </div>
  );
}
