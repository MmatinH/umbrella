// Chatr engine: turns a Persian or English sentence into steps, with no model and no DOM.
(function (root) {
  const FA = '۰۱۲۳۴۵۶۷۸۹', AR = '٠١٢٣٤٥٦٧٨٩';
  const HOURS = ['یک', 'دو', 'سه', 'چهار', 'پنج', 'شش', 'هفت', 'هشت', 'نه', 'ده', 'یازده', 'دوازده'];
  function norm(s) {
    return String(s).replace(/[۰-۹]/g, d => FA.indexOf(d)).replace(/[٠-٩]/g, d => AR.indexOf(d))
      .replace(/ي/g, 'ی').replace(/ك/g, 'ک').replace(/\u200c/g, ' ').replace(/(\d)[,٬](?=\d{3})/g, '$1')
      .replace(/بعد ?از ?ظهر/g, 'عصر').replace(/پس ?فردا/g, 'پسفردا').replace(/جا ?به ?جا/g, 'جابجا')
      .replace(/(یک|دو|سه|چهار|پنج) ?شنبه/g, '$1شنبه')
      .replace(/ساعت (یازده|دوازده|یک|دو|سه|چهار|پنج|شش|هفت|هشت|نه|ده)(?=\s|$)/g, (_, w) => 'ساعت ' + (HOURS.indexOf(w) + 1))
      .replace(/ساعت (\d{1,2}) و نیم/g, 'ساعت $1:30').replace(/ساعت (\d{1,2}) و ربع/g, 'ساعت $1:15')
      .replace(/\s+/g, ' ').trim();
  }
  const VERB = /ایمیل|بنویس|بفرست|پاسخ|جواب|بگذار|بذار|اضافه|ثبت|حذف|پاک کن|منتقل|جابجا|ببر|مرتب|بایگانی|آرشیو|یادداشت|باز کن|جمع|\b(email|write|send|reply|add|schedule|delete|remove|move|reschedule|sort|archive|note|open|put|total)\b/i;
  // Text after a colon is the person's own words: never split or reinterpret it.
  const COLON = /:(?!\d)/;
  function split(s) {
    const c = s.search(COLON), head = c < 0 ? s : s.slice(0, c), tail = c < 0 ? '' : s.slice(c);
    const parts = head.split(/\s*[،,;؛.]?\s*(?:(?:^|\s)(?:و )?(?:بعدش|بعد|سپس)(?= )|\b(?:and )?then\b)\s*/i).filter(Boolean);
    const out = [];
    for (const p of parts) for (const q of p.split(/(?:\s*[،,;؛]\s*(?:و |and )?|\s(?:و|and)\s)/i).map((t, i) => [t, i])) {
      const last = out.length - 1;
      if (q[1] && !(VERB.test(q[0]) && VERB.test(out[last]))) out[last] += (/[؀-ۿ]/.test(q[0]) ? ' و ' : ' and ') + q[0];
      else out.push(q[0]);
    }
    if (tail) out[out.length - 1] = (out[out.length - 1] || '') + tail;
    return out.map(x => x.trim()).filter(Boolean);
  }
  const WEEK = [['یکشنبه', 'sunday'], ['دوشنبه', 'monday'], ['سهشنبه', 'tuesday'], ['چهارشنبه', 'wednesday'], ['پنجشنبه', 'thursday'], ['جمعه', 'friday'], ['شنبه', 'saturday']];
  function day(s, today) {
    let m;
    if ((m = s.match(/پسفردا|day after tomorrow/i))) return [2, m[0]];
    if ((m = s.match(/فردا|tomorrow/i))) return [1, m[0]];
    if ((m = s.match(/امروز|امشب|today|tonight/i))) return [0, m[0]];
    for (let i = 0; i < 7; i++) if ((m = s.match(new RegExp(WEEK[i][0] + '|\\b' + WEEK[i][1] + '\\b', 'i')))) return [(i - today + 7) % 7, m[0]];
    return null;
  }
  function time(s) {
    const m = s.match(/(?:ساعت |\bat )(\d{1,2})(?::(\d{2}))?(?: ?(صبح|ظهر|عصر|شب|am|pm)\b| (صبح|ظهر|عصر|شب))?/i) || s.match(/(\d{1,2})(?::(\d{2}))? ?(am|pm)\b/i) || s.match(/(\d{1,2}):(\d{2})/);
    if (!m) return null;
    let h = +m[1], p = (m[3] || m[4] || '').toLowerCase();
    if (h > 23 || +(m[2] || 0) > 59) return null;
    if (!p) p = (s.match(/صبح|عصر|شب/) || [''])[0];
    if (/عصر|شب|ظهر|pm/.test(p) && h < 12 && !(p === 'ظهر' && h === 11)) h += 12;
    else if (/صبح|am/.test(p) && h === 12) h = 0;
    else if (!p && h >= 1 && h <= 6) h += 12;
    return [String(h).padStart(2, '0') + ':' + (m[2] || '00'), m[0]];
  }
  const STOP = new Set('صبح ظهر عصر شب را رو یک یه برای در به از تو توی من لطفا تقویم تقویمم کن بکن بگذار بذار اضافه ثبت حذف پاک منتقل جابجا ببر موکول بایگانی آرشیو ایمیل ردیف رویداد هزینه خرج تومان هزار میلیون جدول a an the to my in on for of from please calendar add put schedule create set up delete remove move reschedule postpone archive email mail row event expense spent sheet'.split(' '));
  const words = s => norm(s).toLowerCase().split(/[^\p{L}\p{N}]+/u).filter(Boolean);
  const clean = s => s.split(' ').filter(w => w && !STOP.has(w.replace(/ٔ/g, '').toLowerCase())).join(' ').trim();
  // Best word-overlap match; a tie or no overlap returns null, so the agent asks instead of guessing.
  function find(list, key, text) {
    const w = new Set(words(text).filter(x => !STOP.has(x)));
    let best = null, top = 0, tie = false;
    for (const it of list) {
      const n = [...new Set(words(key(it)))].filter(x => w.has(x)).length;
      if (n > top) { best = it; top = n; tie = false; } else if (n && n === top) tie = true;
    }
    return tie ? null : best;
  }
  const evKey = e => e.title, mailKey = m => m.from + ' ' + m.subject, rowKey = r => r.item;
  function clause(c, d, today) {
    const cut = c.search(COLON), body = cut < 0 ? '' : c.slice(cut + 1).trim(), h = cut < 0 ? c : c.slice(0, cut);
    const who = d.contacts.find(p => words(h).some(w => w === words(p.name)[0]));
    const mailish = /ایمیل|نامه|جواب|پاسخ|\b(e?mail|reply)\b/i.test(h);
    if (/منتقل|جابجا|ببر|موکول|\b(move|reschedule|postpone)\b/i.test(h)) {
      const e = find(d.events, evKey, h), dd = day(h, today), t = time(h);
      return e && (dd || t) ? { tool: 'cal_move', args: { event: e.title, day: dd ? dd[0] : null, time: t ? t[0] : null } } : null;
    }
    if (/بایگانی|آرشیو|\barchive\b/i.test(h)) {
      const m = find(d.mails.filter(x => x.box === 'in'), mailKey, h); return m && { tool: 'mail_archive', args: { mail: mailKey(m) } };
    }
    if (/حذف|پاک کن|\b(delete|remove)\b/i.test(h)) {
      const hits = [
        [mailish || !/جلسه|قرار|ردیف|هزینه|meeting|event|row|expense/i.test(h), 'mail_delete', 'mail', find(d.mails.filter(x => x.box === 'in'), mailKey, h), mailKey],
        [!mailish && !/ردیف|هزینه|row|expense/i.test(h), 'cal_remove', 'event', find(d.events, evKey, h), evKey],
        [!mailish, 'sheet_remove', 'item', find(d.rows, rowKey, h), rowKey]].filter(x => x[0] && x[3]);
      return hits.length === 1 ? { tool: hits[0][1], args: { [hits[0][2]]: hits[0][4](hits[0][3]) } } : null;
    }
    if (/مرتب|\bsort\b/i.test(h)) return { tool: 'sheet_sort', args: { by: /نام|عنوان|شرح|name|item/i.test(h) ? 'item' : 'amount' } };
    if (mailish || (who && /بنویس|بفرست|\b(write|send|tell)\b/i.test(h))) {
      if (who && body) return { tool: 'mail_write', args: { to: who.name, subject: '', body } };
      return null; // no wording given: a model has to draft it
    }
    if (/یادداشت|\bnote\b/i.test(h)) return body ? { tool: 'note_add', args: { text: body } } : null;
    const amt = h.match(/(\d+(?:\.\d+)?) ?(هزار|میلیون|k\b)?/i);
    if (amt && /هزینه|خرج|تومان|\b(expense|spent|cost)\b/i.test(h)) {
      const item = clean(h.replace(amt[0], ' '));
      return item ? { tool: 'sheet_add', args: { item, amount: Math.round(+amt[1] * ({ هزار: 1e3, k: 1e3, میلیون: 1e6 }[(amt[2] || '').toLowerCase()] || 1)) } } : null;
    }
    if (/جمع|مجموع|\b(total|sum)\b/i.test(h)) return { tool: 'sheet_total', args: {} };
    const dd = day(h, today), t = time(h);
    if ((dd || t) && /بگذار|بذار|اضافه|ثبت|جلسه|قرار|نوبت|\b(add|schedule|put|set|meeting|appointment|lunch|call)\b/i.test(h)) {
      let title = h; if (dd) title = title.replace(dd[1], ' '); if (t) title = title.replace(t[1], ' ');
      title = clean(title);
      return title ? { tool: 'cal_add', args: { title, day: dd ? dd[0] : 0, time: t ? t[0] : '10:00' } } : null;
    }
    if (/باز کن|نشان بده|برو به|\b(open|show|go to)\b/i.test(h)) {
      const a = [['mail', /ایمیل|نامه|mail|inbox/i], ['cal', /تقویم|calendar/i], ['note', /یادداشت|notes?/i], ['sheet', /جدول|هزینه|sheet|expense/i]].find(x => x[1].test(h));
      return a ? { tool: 'open', args: { app: a[0] } } : null;
    }
    return null;
  }
  // All or nothing: if one part is unclear, none of it runs locally.
  function plan(text, data, today) {
    const s = norm(text), steps = [];
    if (/^(باز|نشان)/.test(s) === false && /ایمیل.*باز کن|باز کن.*ایمیل|open.*mail/i.test(s) && s.length < 30) return [{ tool: 'open', args: { app: 'mail' } }];
    for (const c of split(s)) { const r = clause(c, data, today); if (!r) return null; steps.push(r); }
    return steps.length ? steps : null;
  }
  // Checks a plan that came from a model before anything runs.
  const SPEC = { open: { app: 's' }, mail_write: { to: 's', subject: 's?', body: 's' }, mail_archive: { mail: 's' }, mail_delete: { mail: 's' }, cal_add: { title: 's', day: 'd', time: 't' }, cal_move: { event: 's', day: 'd?', time: 't?' }, cal_remove: { event: 's' }, note_add: { text: 's' }, sheet_add: { item: 's', amount: 'n' }, sheet_sort: { by: 's' }, sheet_remove: { item: 's' }, sheet_total: {} };
  const OK = { s: v => typeof v === 'string' && v.trim() && v.length < 2000, d: v => Number.isInteger(v) && v >= 0 && v < 7, t: v => typeof v === 'string' && /^([01]\d|2[0-3]):[0-5]\d$/.test(v), n: v => Number.isFinite(v) && v >= 0 };
  function check(steps) {
    if (!Array.isArray(steps) || steps.length > 10) return null;
    const out = [];
    for (const st of steps) {
      const spec = st && Object.hasOwn(SPEC, st.tool) && SPEC[st.tool]; if (!spec) return null;
      const args = {};
      for (const k in spec) {
        const v = (st.args || {})[k], opt = spec[k][1] === '?';
        if (v == null || v === '') { if (!opt) return null; args[k] = spec[k][0] === 's' ? '' : null; } else if (OK[spec[k][0]](v)) args[k] = v; else return null;
      }
      out.push({ tool: st.tool, args });
    }
    return out;
  }
  root.Engine = { norm, split, plan, check, find, evKey, mailKey, rowKey, day, time };
})(typeof window === 'undefined' ? globalThis : window);
