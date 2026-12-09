import { useEffect, useState } from 'react';
import { Button, Icon } from '../../components/ui';
import { useTranslation } from '../../i18n';
import { nativeRequest } from '../../native/bridge';
import type { FileSelection, FileRoot, Listing } from './files';
import { PackArrows } from './control-pack-paging';

export type PackFile = FileSelection & { name?: string };

export function PackFiles({
  exporting,
  name,
  busy,
  choose,
  cancel,
}: {
  exporting: boolean;
  name: string;
  busy: boolean;
  choose: (file: PackFile) => void;
  cancel: () => void;
}) {
  const { t } = useTranslation();
  const [folder, setFolder] = useState<FileSelection>();
  const [filename, setFilename] = useState(name);
  const [first, setFirst] = useState(0);
  const [revision, setRevision] = useState(0);
  const [result, setResult] = useState<{
    key: string;
    entries: { name: string; target: FileSelection; folder: boolean }[];
    total: number;
  }>();
  const [error, setError] = useState('');
  // The native file browser returns up to 100 entries per request.
  const rows = 100;
  const page = Math.floor(first / rows);
  const offset = page * rows;
  const key = JSON.stringify([folder, offset, rows, revision]);
  useEffect(() => {
    let current = true;
    setError('');
    async function read() {
      if (folder) {
        const list = await nativeRequest<Listing>('files.list', {
          ...folder,
          kind: exporting ? 'control-layout-folder' : 'control-layout',
          offset,
        });
        if (!current) return;
        if (offset && offset >= list.total) {
          setFirst(0);
          return;
        }
        setResult({
          key,
          total: list.total,
          entries: list.entries.slice(0, rows).map((e) => ({
            name: e.name,
            folder: e.directory,
            target: { root: folder.root, path: e.path },
          })),
        });
      } else {
        const { roots } = await nativeRequest<{ roots: FileRoot[] }>('files.roots');
        if (current)
          setResult({
            key,
            total: roots.length,
            entries: roots.slice(offset, offset + rows).map((r) => ({
              name: t(r.label),
              folder: true,
              target: { root: r.id, path: '' },
            })),
          });
      }
    }
    void read().catch((e: Error) => {
      if (current) setError(e.message);
    });
    return () => {
      current = false;
    };
  }, [folder, offset, rows, exporting, revision, key, t]);
  const listing = result?.key === key ? result : undefined;
  function open(next?: FileSelection) {
    setFirst(0);
    setFolder(next);
  }
  return (
    <div className="pack-files">
      <div className="pack-line">
        <h2>{t(exporting ? '导出布局包' : '导入布局包')}</h2>
        <Button onClick={cancel} disabled={busy}>
          {t('取消')}
        </Button>
      </div>
      {folder && (
        <Button
          className="pack-path"
          variant="ghost"
          disabled={busy}
          onClick={() =>
            open(
              folder.path
                ? { ...folder, path: folder.path.split('/').slice(0, -1).join('/') }
                : undefined,
            )
          }
        >
          <span>‹　{folder.path || t('存储位置')}</span>
        </Button>
      )}
      {exporting && (
        <input
          aria-label={t('文件名')}
          maxLength={80}
          value={filename}
          onChange={(e) => setFilename(e.target.value)}
        />
      )}
      <div className="pack-rows" key={key}>
        {error ? (
          <button onClick={() => setRevision((r) => r + 1)}>
            {t(error)} · {t('刷新')}
          </button>
        ) : (
          listing?.entries.map((e) => (
            <button
              key={e.target.root + '/' + e.target.path}
              disabled={busy}
              onClick={() => (e.folder ? open(e.target) : choose(e.target))}
            >
              <Icon name={e.folder ? 'folder' : 'file'} />
              <span>{e.name}</span>
            </button>
          ))
        )}
        {listing?.total === 0 && <small>{t('当前目录中没有匹配项')}</small>}
      </div>
      <div className="pack-line">
        {listing && listing.total > rows && (
          <PackArrows
            index={page}
            total={Math.ceil((listing?.total || 0) / rows)}
            disabled={busy}
            change={(n) => setFirst(n * rows)}
          />
        )}
        {exporting && (
          <Button
            variant="primary"
            disabled={!folder || !filename.trim() || busy || !listing}
            onClick={() => folder && choose({ ...folder, name: filename.trim() })}
          >
            {t('导出')}
          </Button>
        )}
      </div>
    </div>
  );
}
