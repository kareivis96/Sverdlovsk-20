// Отдаёт браузерную версию вместе со страницей выгрузки и складывает присланные ею файлы в Assets/Resources.
// Запуск: node Tools/export-server.mjs <папка браузерной версии> [порт], затем открыть http://localhost:<порт>/export
// Части перечисляются в адресе: /export?only=props,extra,actors,guns,textures,icons,gunicons
import { createServer } from 'node:http';
import { readFile, writeFile, mkdir } from 'node:fs/promises';
import { extname, join, normalize, dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url)), root = process.argv[2], port = +(process.argv[3] || 5180), out = resolve(here, '../Assets/Resources');
const types = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript; charset=utf-8', '.mjs': 'text/javascript; charset=utf-8', '.css': 'text/css; charset=utf-8', '.json': 'application/json' };
createServer(async (q, r) => {
  const u = new URL(q.url, 'http://x');
  try {
    if (q.method === 'POST' && u.pathname === '/save') {
      const name = u.searchParams.get('name'); if (!/^[\w][\w/.-]*$/.test(name) || name.includes('..')) { r.writeHead(400).end(); return; }
      const parts = []; for await (const c of q) parts.push(c); const file = join(out, name); await mkdir(dirname(file), { recursive: true }); await writeFile(file, Buffer.concat(parts)); r.writeHead(200).end('ok'); return;
    }
    if (u.pathname === '/export') { r.writeHead(200, { 'content-type': types['.html'], 'cache-control': 'no-store' }); r.end('<!doctype html><meta charset="utf-8"><title>Выгрузка</title><pre id="log"></pre><script type="module" src="/export-page.mjs"></script>'); return; }
    if (u.pathname === '/export-page.mjs' || u.pathname === '/guns.mjs' || u.pathname === '/bar-props.mjs') { r.writeHead(200, { 'content-type': types['.mjs'], 'cache-control': 'no-store' }); r.end(await readFile(join(here, u.pathname.slice(1)))); return; }
    if (u.pathname === '/data.json') { r.writeHead(200, { 'content-type': types['.json'], 'cache-control': 'no-store' }); r.end(await readFile(join(out, 'data.json'))); return; }
    const p = normalize(decodeURIComponent(u.pathname)).replace(/^([/\\]|\.\.)+/, ''), f = await readFile(join(root, p)); r.writeHead(200, { 'content-type': types[extname(p)] || 'application/octet-stream', 'cache-control': 'no-store' }); r.end(f);
  } catch { r.writeHead(404); r.end('404'); }
}).listen(port, '127.0.0.1', () => console.log(`Выгрузка: http://localhost:${port}/export`));
