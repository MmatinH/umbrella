// Browser check: node ui.test.js  (stubs the page's model so no real call is made)
const { chromium } = require('playwright'), assert = require('assert'), http = require('http'), fs = require('fs'), path = require('path');
(async () => {
  const srv = http.createServer((q, r) => { const f = path.join(__dirname, q.url === '/' ? 'index.html' : path.basename(q.url)); if (!fs.existsSync(f)) return r.writeHead(404).end(); r.setHeader('content-type', { '.html': 'text/html', '.js': 'text/javascript', '.css': 'text/css' }[path.extname(f)]); r.end(fs.readFileSync(f)); }).listen(0);
  const url = 'http://localhost:' + srv.address().port + '/', b = await chromium.launch(), shots = process.env.SHOTS, errs = [];
  const open = async (o, plan) => { const c = await b.newContext(o), p = await c.newPage(); p.on('pageerror', e => errs.push(e.message)); if (plan) await p.addInitScript(pl => { window.claude = { use: async n => n === 'sample' ? { json: async () => pl } : null }; }, plan); await p.goto(url); await p.waitForTimeout(500); return p; };
  const log = p => p.locator('#log li').allTextContents(), idle = p => p.waitForFunction(() => document.getElementById('stop').hidden), say = p => p.textContent('#say');
  const cmd = async (p, s) => { await p.fill('#cmd', s); await p.click('#run'); };
  const p = await open({ viewport: { width: 1360, height: 860 } });
  if (shots) await p.screenshot({ path: shots + '/1.png' });
  await cmd(p, 'فردا ساعت ۵ عصر جلسه با امیر بگذار و هزینهٔ تاکسی ۲۵۰ هزار تومان اضافه کن'); if (shots) { await p.waitForTimeout(1300); await p.screenshot({ path: shots + '/2.png' }); }
  await idle(p); console.log(await say(p));
  assert.match(await p.textContent('#b-cal'), /۱۷:۰۰.*جلسه با امیر/); assert.strictEqual(await p.textContent('#s-total'), '۲٬۸۷۰٬۰۰۰'); assert.strictEqual((await log(p)).length, 2);
  await p.click('#undo'); assert.strictEqual(await p.textContent('#s-total'), '۲٬۶۲۰٬۰۰۰'); await p.click('#redo'); assert.strictEqual(await p.textContent('#s-total'), '۲٬۸۷۰٬۰۰۰');
  // risky step waits; refusing leaves everything as it was
  await cmd(p, 'به سارا ایمیل بزن: فایل رسید، ممنون.'); await p.waitForSelector('#ask:not([hidden])'); if (shots) await p.screenshot({ path: shots + '/3.png' });
  await p.click('#no'); await idle(p); assert.strictEqual((await log(p)).length, 2); assert.doesNotMatch(await p.textContent('#b-mail'), /ارسال‌شده/);
  await cmd(p, 'به سارا ایمیل بزن: فایل رسید، ممنون.'); await p.click('#yes'); await idle(p); assert.match(await p.textContent('#b-mail'), /ارسال‌شده/);
  await p.click('#undo'); assert.match(await p.textContent('#b-mail'), /ارسال‌شده/, 'undo must not pretend to un-send');
  // Esc and the person's own hand both stop it before the change lands
  await p.selectOption('#speed', '0'); let n = (await log(p)).length; await cmd(p, 'یادداشت کن: تست توقف'); await p.waitForTimeout(500); await p.keyboard.press('Escape'); await p.waitForTimeout(1500); assert.doesNotMatch(await p.textContent('#b-note'), /تست توقف/);
  await cmd(p, 'یادداشت کن: تست دست'); await p.waitForTimeout(400); await p.mouse.click(900, 300); await p.waitForTimeout(1500); assert.doesNotMatch(await p.textContent('#b-note'), /تست دست/);
  await cmd(p, 'یک شعر بگو'); await idle(p); assert.match(await say(p), /متوجه نشدم/);
  // teach: the person presses, not the agent
  await p.click('#mTeach'); await cmd(p, 'جدول را مرتب کن'); await p.waitForSelector('#ring:not([hidden])'); if (shots) await p.screenshot({ path: shots + '/4.png' }); await p.click('#s-by-amount'); await idle(p); assert.match(await say(p), /خودتان/); await p.click('#mDo');
  await p.click('#save'); assert.match(await p.textContent('#chips'), /روال/); await p.reload(); await p.waitForTimeout(400); assert.match(await p.textContent('#chips'), /روال/); assert.match(await p.textContent('#b-cal'), /جلسه با امیر/);
  // model path: good plan runs, bad plan changes nothing, injected delete still needs approval
  const m = await open({ viewport: { width: 1360, height: 860 } }, { steps: [{ tool: 'mail_delete', args: { mail: 'سارا مرادی' } }], reply: '<img src=x onerror=alert(1)>' }); await cmd(m, 'کاری بکن'); await m.waitForSelector('#ask:not([hidden])'); await m.click('#no'); await idle(m); assert.match(await m.textContent('#b-mail'), /سارا/); assert.strictEqual(await m.locator('#say img').count(), 0);
  const x = await open({}, { steps: [{ tool: 'note_add', args: { text: 'a' } }, { tool: 'rm', args: {} }] }); await cmd(x, 'کاری بکن'); await idle(x); assert.match(await x.textContent('#log'), /هر قدم/);
  for (const w of [360, 720]) { const q = await open({ viewport: { width: w, height: 780 }, colorScheme: w === 720 ? 'dark' : 'light' }); assert(await q.evaluate(() => document.documentElement.scrollWidth <= innerWidth), 'overflow ' + w); await q.click('#lang'); await cmd(q, 'Add a meeting with Amir tomorrow at 5pm and add taxi expense 25'); await idle(q); assert.strictEqual(await q.textContent('#s-total'), '287'); if (shots) await q.screenshot({ path: `${shots}/w${w}.png` }); }
  assert.deepStrictEqual(errs, []); console.log('ui ok'); await b.close(); srv.close();
})().catch(e => { console.error(e.message.slice(0, 900), e.stack.split('\n').find(l => l.includes('ui.test'))); process.exit(1); });
