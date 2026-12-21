import assert from 'node:assert/strict';
import { recordRecentFile, getRecentFilesList, loadRecentFileBytes, deleteRecentFile,
  saveActiveSession, getActiveSession } from '../src/bridge/androidBridge.ts';

// Deterministic IndexedDB fixture: mutations are staged until transaction completion.
const data = new Map();
const meta = new Map();
let abortNext = false;
let opened = 0;
let closed = 0;
globalThis.localStorage = {
  getItem: key => meta.get(key) ?? null,
  setItem: (key, value) => meta.set(key, String(value)),
  removeItem: key => meta.delete(key),
};
globalThis.indexedDB = {
  open() {
    const request = {};
    queueMicrotask(() => {
      opened++;
      request.result = {
        close() { closed++; },
        transaction(_name, mode) {
          const staged = [];
          const tx = {
            error: null,
            aborted: false,
            abort() { this.aborted = true; },
            objectStore() {
              return {
                put(bytes, id) { assert.equal(mode, 'readwrite'); staged.push(() => data.set(id, bytes.slice())); },
                delete(id) { assert.equal(mode, 'readwrite'); staged.push(() => data.delete(id)); },
                get(id) {
                  const req = { result: data.get(id) };
                  queueMicrotask(() => req.onsuccess?.());
                  return req;
                },
              };
            },
          };
          setTimeout(() => {
            if (abortNext || tx.aborted) {
              abortNext = false;
              tx.error = new Error('Injected transaction abort');
              tx.onabort?.();
            } else {
              if (mode === 'readwrite') {
                for (const apply of staged) apply();
              }
              tx.oncomplete?.();
            }
          }, 3);
          return tx;
        },
      };
      request.onsuccess?.();
    });
    return request;
  },
};
const key = 'cadfast_recent_meta_v1';
const viewerKey = 'hnl_viewer_checkpoint_v1';
const bytes = x => Uint8Array.of(x);
const checks = [];
async function check(name, fn) { await fn(); checks.push(name); console.log('PASS', name); }

await check('record and committed bytes', async () => {
  await recordRecentFile('one.dwg', bytes(1), '2d', 'one');
  assert.equal(getRecentFilesList()[0].id, 'one');
  assert.deepEqual(await loadRecentFileBytes('one'), bytes(1));
});
await check('concurrent opens preserve both records', async () => {
  await Promise.all([recordRecentFile('two.dxf', bytes(2), '2d', 'two'),
    recordRecentFile('three.pdf', bytes(3), 'pdf', 'three')]);
  assert.deepEqual(getRecentFilesList().map(x => x.id), ['three','two','one']);
});
await check('fifteen entry limit evicts cached bytes', async () => {
  for (let i=0; i<13; i++) await recordRecentFile(`file${i}.dwg`, bytes(i), '2d', `id${i}`);
  assert.equal(getRecentFilesList().length, 15);
  assert.equal(await loadRecentFileBytes('one'), null);
});
await check('oversized new file also evicts cached bytes', async () => {
  const oldest = getRecentFilesList().at(-1).id;
  assert(data.has(oldest));
  await recordRecentFile('large.dwg', new Uint8Array(40 * 1024 * 1024 + 1), '2d', 'large');
  assert.equal(getRecentFilesList()[0].id, 'large');
  assert(!data.has(oldest));
  assert(!data.has('large'));
});
await check('oversized replacement cannot return stale bytes', async () => {
  await recordRecentFile('small.dwg', bytes(9), '2d', 'repeat');
  await recordRecentFile('large.dwg', new Uint8Array(40*1024*1024+1), '2d', 'repeat');
  assert.equal(await loadRecentFileBytes('repeat'), null);
});
await check('transaction abort does not publish new history', async () => {
  const before = getRecentFilesList().map(x => x.id);
  abortNext = true;
  await recordRecentFile('failed.pdf', bytes(8), 'pdf', 'failed');
  assert.deepEqual(getRecentFilesList().map(x => x.id), before);
  assert(!data.has('failed'));
});
await check('delete waits for commit and removes matching session', async () => {
  await recordRecentFile('delete.dwg', bytes(6), '2d', 'delete');
  saveActiveSession({id:'delete', name:'delete.dwg', kind:'2d'});
  localStorage.setItem(viewerKey, JSON.stringify({id:'delete',state:{zoom:2}}));
  await deleteRecentFile('delete');
  assert(!data.has('delete'));
  assert(!getRecentFilesList().some(x => x.id === 'delete'));
  assert.equal(getActiveSession(), null);
  assert.equal(localStorage.getItem(viewerKey), null);
});
await check('aborted deletion preserves data and visible history', async () => {
  await recordRecentFile('stay.dwg', bytes(5), '2d', 'stay');
  abortNext = true;
  await assert.rejects(deleteRecentFile('stay'), /abort/i);
  assert(data.has('stay'));
  assert(getRecentFilesList().some(x => x.id === 'stay'));
});
await check('delete for other file preserves current active session', async () => {
  saveActiveSession({id:'unrelated',name:'unrelated.dwg',kind:'2d'});
  localStorage.setItem(viewerKey, JSON.stringify({id:'unrelated',state:{zoom:3}}));
  await deleteRecentFile('stay');
  assert.equal(getActiveSession().id, 'unrelated');
  assert.equal(JSON.parse(localStorage.getItem(viewerKey)).id, 'unrelated');
});
await check('queued delete cannot race with an earlier record', async () => {
  await Promise.all([recordRecentFile('race.dwg', bytes(4), '2d', 'race'), deleteRecentFile('race')]);
  assert(!data.has('race'));
  assert(!getRecentFilesList().some(x => x.id === 'race'));
});
await check('invalid metadata handled safely', async () => {
  localStorage.setItem(key, '{"broken":true}');
  assert.deepEqual(getRecentFilesList(), []);
  localStorage.setItem(key, '[null,{},{"id":"bad"}]');
  assert.deepEqual(getRecentFilesList(), []);
});
await check('all database handles are closed after commit or abort', async () => {
  assert.equal(opened, closed);
});
console.log(`Recent cache regression: ${checks.length}/${checks.length} PASS`);
