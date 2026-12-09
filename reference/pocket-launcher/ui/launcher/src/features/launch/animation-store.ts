export interface LoadingAnimation {
  name: string;
  image: Blob;
  still: Blob;
}

const store = 'animation';

async function access<T>(mode: IDBTransactionMode, request: (table: IDBObjectStore) => IDBRequest<T>): Promise<T> {
  const db = await new Promise<IDBDatabase>((resolve, reject) => {
    const open = indexedDB.open('tml-launch-art', 1);
    open.onupgradeneeded = () => open.result.createObjectStore(store);
    open.onsuccess = () => resolve(open.result);
    open.onerror = () => reject(open.error);
  });
  try {
    return await new Promise<T>((resolve, reject) => {
      const tx = db.transaction(store, mode);
      const operation = request(tx.objectStore(store));
      tx.oncomplete = () => resolve(operation.result);
      tx.onabort = () => reject(tx.error);
    });
  } finally {
    db.close();
  }
}

export function readAnimation(): Promise<LoadingAnimation | undefined> {
  return access('readonly', (table) => table.get('selected'));
}

export async function saveAnimation(file?: File) {
  if (!file) {
    await access('readwrite', (table) => table.delete('selected'));
  } else {
    const bytes = new Uint8Array(await file.slice(0, 12).arrayBuffer());
    const sig = String.fromCharCode(...bytes);
    const gif = sig.startsWith('GIF87a') || sig.startsWith('GIF89a');
    if (!gif && !(sig.startsWith('RIFF') && sig.slice(8) === 'WEBP')) throw new Error('请选择 GIF 或 WebP 图片');
    const image = file.slice(0, file.size, gif ? 'image/gif' : 'image/webp');
    const url = URL.createObjectURL(image);
    try {
      const img = new Image();
      img.src = url;
      await img.decode();
      const canvas = document.createElement('canvas');
      const scale = Math.min(1, 256 / Math.max(img.naturalWidth, img.naturalHeight));
      canvas.width = Math.max(1, Math.round(img.naturalWidth * scale));
      canvas.height = Math.max(1, Math.round(img.naturalHeight * scale));
      canvas.getContext('2d')!.drawImage(img, 0, 0, canvas.width, canvas.height);
      const still = await new Promise<Blob>((resolve, reject) =>
        canvas.toBlob((blob) => blob ? resolve(blob) : reject(new Error('无法读取图片'))));
      await access('readwrite', (table) => table.put({ name: file.name, image, still }, 'selected'));
    } finally {
      URL.revokeObjectURL(url);
    }
  }
  window.dispatchEvent(new Event('launcher:loading-animation'));
}
