import type { Operation, Product } from "./types";

type Cache = { items: Product[]; queue: Operation[]; synced: number };
export function offline(value?: Cache): Promise<Cache | undefined> {
  return new Promise((resolve, reject) => {
    const req = indexedDB.open("homeflow", 1);
    req.onupgradeneeded = () => req.result.createObjectStore("shopping");
    req.onerror = () => reject(req.error);
    req.onsuccess = () => {
      const tx = req.result.transaction("shopping", value ? "readwrite" : "readonly");
      const store = tx.objectStore("shopping");
      if (value) store.put(value, "snapshot");
      const read = store.get("snapshot");
      tx.oncomplete = () => {
        req.result.close();
        resolve(read.result);
      };
      tx.onabort = () => reject(tx.error);
    };
  });
}
