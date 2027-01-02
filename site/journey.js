// The top of the home page: scrolling moves through rendered frames on one sticky canvas.
// The large words, the headings and the text are HTML. Without this file the page shows six still pictures.
// data.js gives T = {base, d: {w, h, n, t, hold, shown, text, words, copy}, p: {...}}: d for wide screens, p for tall ones.
// Memory: every frame is kept as its compressed file; only a small window around the current frame is decoded.
// For tests: ?rec lets a recorder step the page with window.step().
(async () => {
  const q = new URLSearchParams(location.search), rec = q.has('rec'), conn = navigator.connection;
  // stills only: less motion asked for, data saver, very little memory, or an old browser
  if (matchMedia('(prefers-reduced-motion: reduce)').matches || (conn && conn.saveData) ||
      navigator.deviceMemory <= 2 || !window.createImageBitmap || !window.fetch || typeof T === 'undefined') return;
  const trip = document.querySelector('.trip'), bar = document.querySelector('.bar');
  // the picture fills the largest window (browser bars away), the text stays inside the smallest: bars that come and go move nothing.
  // The smallest height also says which frames to take, tall or wide, so a bar that hides never changes them.
  const small = trip.appendChild(document.createElement('div'));
  small.className = 'small';
  const pick = () => innerWidth / small.clientHeight < 0.62 ? 'p' : 'd';
  const grab = async (name, i) => {
    const r = await fetch(`${T.base}${name}/${String(i).padStart(4, '0')}.avif`);
    if (!r.ok) throw 0;
    const blob = await r.blob();
    return [blob, await createImageBitmap(blob)];
  };
  // the frames are AVIF: a browser that cannot decode the first one keeps the stills
  let first;
  const name0 = pick();
  try { first = await grab(name0, 0); } catch (e) { return; }
  // that took long and the visitor reads further down already: the stills stay, nothing jumps
  if (scrollY > innerHeight / 2) return first[1].close();
  document.documentElement.classList.add('anim');
  const BACK = 4, AHEAD = 10, COARSE = 8, LOADS = 6;      // decoded window in frames, first pass of loading, parallel downloads
  const view = trip.querySelector('.view'), canvas = view.querySelector('canvas'), ctx = canvas.getContext('2d');
  const sections = [...trip.querySelectorAll('section')];
  const words = sections.map(s => s.querySelector('.word')), copies = sections.map(s => s.querySelector('.copy'));
  let set, next, S, n, blobs, loading, bmp, busy, box, stack, cur = 0, dir = 1, drawn = -1, raf = 0, pause = 0, wait = 0;
  const stat = window.stat = {draws: 0, decodes: 0, bytes: 0, loaded: 0, ticks: 0, decoded: () => bmp.size, n: () => n};

  // how far the base line is under the top of a box with line-height 1
  const probe = document.createElement('canvas').getContext('2d');
  let base = 0.85;

  // the frames for this shape of screen, starting with one frame that is there already
  function use(name, i, blob, b) {
    if (bmp) bmp.forEach(x => x.close());
    set = name; S = T[set]; n = S.n; cur = i; drawn = -1;
    blobs = new Array(n); loading = 0; bmp = new Map(); busy = new Set();
    blobs[i] = blob; bmp.set(i, b); stat.loaded = 1;
    clearTimeout(pause); pause = 0;
    load();
  }

  function layout() {
    const vw = innerWidth, vh = view.clientHeight, low = small.clientHeight, under = bar.offsetHeight + 8, now = pick();
    // the screen was turned: the old frames stay until the first frame of the other set is there
    if (now === set) next = '';
    else if (now !== next) {
      const i = Math.round(cur / (n - 1) * (T[now].n - 1));
      next = now;
      grab(now, i).then(([blob, b]) => {
        if (next !== now) return b.close();
        next = ''; use(now, i, blob, b); layout();
      }, () => { if (next === now) next = ''; });
    }
    // between tall and wide (a tablet held upright): the whole wide picture at the top, the text under it
    stack = set === 'd' && vw / vh < 1.15;
    const html = document.documentElement;
    html.classList.toggle('stack', stack); html.classList.toggle('upright', set === 'p'); html.classList.toggle('low', low <= 800);
    // wide: cover. Tall: the whole height that stays when the browser's bars are out, so nothing is cut at the bottom where the text stands
    const k = stack ? vw / S.w : set === 'p' ? low / S.h : Math.max(vw / S.w, vh / S.h);
    box = {w: S.w * k, h: S.h * k};
    box.x = (vw - box.w) / 2; box.y = stack ? Math.max(under, (low - box.h - 0.28 * low) / 2) : set === 'p' ? 0 : (vh - box.h) / 2;
    html.classList.toggle('slim', box.w < vw - 2);
    const cw_ = Math.round(Math.min(S.w, box.w * Math.min(devicePixelRatio || 1, 2)));
    if (canvas.width !== cw_) { canvas.width = cw_; canvas.height = Math.round(cw_ * S.h / S.w); }   // setting it clears the canvas
    Object.assign(canvas.style, {left: box.x + 'px', top: box.y + 'px', width: box.w + 'px', height: box.h + 'px'});
    probe.font = '800 100px "Be Vietnam Pro"';
    const mx = probe.measureText('x');
    if (mx.fontBoundingBoxAscent) base = (50 + (mx.fontBoundingBoxAscent - mx.fontBoundingBoxDescent) / 2) / 100;
    const far = trip.offsetHeight - vh;
    sections.forEach((sec, i) => {
      // where the page stands when this section is in view: links to it and the Tab key scroll there
      const in_ = S.t.map((t, f) => t >= S.hold[i][0] && t <= S.hold[i][1] ? f : -1).filter(f => f >= 0);
      sec.style.top = (in_[0] + in_[in_.length - 1]) / 2 / (n - 1) * far + 'px';
      // the first section has two words in one element: they are set as two lines
      const ws = S.words.filter(w => w.section === i), w = ws[0], m = probe.measureText(w.text), el = words[i];
      const px = 100 * w.width * box.w / (m.actualBoundingBoxLeft + m.actualBoundingBoxRight);   // as wide as in the render
      const lh = ws[1] ? (ws[1].base - w.base) * box.h : px;
      el.style.fontSize = px + 'px';
      el.style.lineHeight = lh / px;
      el.style.left = box.x + w.left * box.w + m.actualBoundingBoxLeft * px / 100 + 'px';
      el.style.top = box.y + w.base * box.h - (lh - px) / 2 - base * px + 'px';
      const [x, y, cw] = S.copy[i], c = copies[i];
      const full = set === 'p';                           // on a tall screen the text takes its place from the screen, not from a picture that may be narrower
      c.style.width = Math.min(stack ? 0.7 * vw : cw * (full ? vw : box.w), vw - 32) + 'px';
      c.style.left = Math.max(16, Math.min(stack ? 0.06 * vw : full ? x * vw : box.x + x * box.w, vw - 16 - c.offsetWidth)) + 'px';
      const top = stack ? box.y + box.h + 8 : box.y + y * box.h, room = low - c.offsetHeight - 12;
      c.style.top = Math.max(under, Math.min(top, room)) + 'px';
      c.classList.toggle('veil', room < top - 4);        // no room under the things in the picture: the text gets a soft ground
    });
    drawn = -1;
    draw(cur);                                           // at once: no empty canvas between this and the next frame of the screen
    wake();
  }

  // downloads: every 8th frame first, then the frames nearest to the reader, ahead before behind
  // A frame that the server does not have (404) is not asked for again. Any other failure is the network: wait, then go on,
  // first after a second, then twice as long each time up to half a minute, or as soon as the browser says it is online again.
  function load() {
    if (pause) return;
    const mine = blobs, here = Math.round(cur);
    while (loading < LOADS) {
      let i = -1;
      for (let k = 0; k < n && i < 0; k += COARSE) if (mine[k] === undefined) i = k;
      for (let d = 0; d < n && i < 0; d++) {
        const a = here + d * dir, b = here - d * dir;
        if (a >= 0 && a < n && mine[a] === undefined) i = a;
        else if (b >= 0 && b < n && mine[b] === undefined) i = b;
      }
      if (i < 0) return;
      mine[i] = null; loading++;
      fetch(`${T.base}${set}/${String(i).padStart(4, '0')}.avif`).then(r => { if (r.status === 404) return false; if (!r.ok) throw 0; return r.blob(); }).then(b => {
        if (mine !== blobs) return;
        mine[i] = b; stat.loaded++;
        if (b) { stat.bytes += b.size; wait = 0; }
      }).catch(() => {
        if (mine !== blobs) return;
        mine[i] = undefined;
        if (!pause) { wait = Math.min(wait * 2 || 1000, 30000); pause = setTimeout(resume, wait); }
      }).finally(() => { if (mine === blobs) { loading--; load(); wake(); } });
    }
  }
  function resume() { clearTimeout(pause); pause = 0; load(); }

  // decoded frames: only a window around the current one, more of it in the direction of the scroll
  function decode(f) {
    const lo = f - (dir > 0 ? BACK : AHEAD), hi = f + (dir > 0 ? AHEAD : BACK);
    bmp.forEach((b, k) => { if (k < lo || k > hi) { b.close(); bmp.delete(k); } });
    const mine = bmp, work = busy, from = blobs, jobs = [];   // a turn of the screen replaces all three: an answer for the old ones must not touch the new
    const one = k => {
      if (k < lo || k > hi || k < 0 || k >= n || !from[k] || mine.has(k) || work.has(k)) return;
      work.add(k);
      jobs.push(createImageBitmap(from[k]).then(b => {
        work.delete(k); stat.decodes++;
        if (mine !== bmp) return b.close();
        bmp.set(k, b); wake();
      }, () => { work.delete(k); from[k] = false; }));
    };
    one(f);                                            // the frame in view first
    for (let d = 1; d <= AHEAD; d++) { one(f + d * dir); one(f - d * dir); }
    return jobs;
  }

  function draw(at) {
    const f = Math.round(at), i0 = Math.floor(at), u = Math.round((at - i0) * 16) / 16;
    // between two frames: both, weighted (an exact mix, also of the transparency). Only while the camera stands in a section:
    // on the way between sections things move too far from one frame to the next, and a mix would show them twice.
    if (u > 0 && u < 1 && bmp.has(i0) && bmp.has(i0 + 1) && S.hold.some(h => S.t[i0] >= h[0] && S.t[i0 + 1] <= h[1])) {
      if (drawn === i0 + u) return true;
      ctx.globalCompositeOperation = 'copy'; ctx.globalAlpha = 1 - u;
      ctx.drawImage(bmp.get(i0), 0, 0, canvas.width, canvas.height);
      ctx.globalCompositeOperation = 'lighter'; ctx.globalAlpha = u;
      ctx.drawImage(bmp.get(i0 + 1), 0, 0, canvas.width, canvas.height);
      ctx.globalCompositeOperation = 'source-over'; ctx.globalAlpha = 1;
      drawn = i0 + u; stat.draws++;
      return true;
    }
    let best = -1;                                     // the nearest decoded frame; what is on the canvas stays until then
    bmp.forEach((b, k) => { if (best < 0 || Math.abs(k - f) < Math.abs(best - f)) best = k; });
    if (best < 0 || best === drawn) return best === f;
    ctx.clearRect(0, 0, canvas.width, canvas.height);
    ctx.drawImage(bmp.get(best), 0, 0, canvas.width, canvas.height);
    drawn = best; stat.draws++;
    return best === f;
  }

  function move() {
    const r = trip.getBoundingClientRect();
    const want = Math.max(0, Math.min(1, -r.top / (r.height - view.clientHeight))) * (n - 1);
    if (want !== cur) dir = want > cur ? 1 : -1;
    cur += (want - cur) * 0.14;                        // the picture follows the scroll with a little weight
    if (Math.abs(want - cur) < 0.01) cur = want;
    const i0 = Math.floor(cur), u = cur - i0;
    const at = s => s[i0] + (s[Math.min(i0 + 1, n - 1)] - s[i0]) * u;
    S.shown.forEach((s, i) => {
      const a = at(S.text[i]);                         // the text comes later and goes sooner than the word: nothing crosses it while it can be read
      words[i].style.opacity = at(s);
      copies[i].style.opacity = a;
      copies[i].style.transform = `translateY(${(1 - a) * 24}px)`;
      copies[i].classList.toggle('off', a < 0.02);
    });
    return want === cur;
  }

  function tick() {
    raf = 0; stat.ticks++;
    const still = move(), f = Math.round(cur);
    decode(f);
    const sharp = draw(cur);
    if (!still || (!sharp && busy.size)) wake();       // nothing moves and the right frame is drawn: the loop sleeps
  }
  function wake() { if (!raf && !rec && !document.hidden) raf = requestAnimationFrame(tick); }

  // for a recorder: one step is one 60 Hz frame of the page, and it waits for the decoder
  window.step = async () => { move(); const f = Math.round(cur); await Promise.all(decode(f)); draw(cur); return f; };

  addEventListener('scroll', wake, {passive: true});
  addEventListener('resize', layout);
  addEventListener('online', resume);
  document.addEventListener('visibilitychange', () => { if (document.hidden) { cancelAnimationFrame(raf); raf = 0; } else wake(); });
  // the Tab key reaches a link of a section that is not in view, or of the last section when the page stands below the journey: go there
  trip.addEventListener('focusin', e => {
    const sec = e.target.closest('section');
    if (sec && (sec.querySelector('.copy.off') || trip.getBoundingClientRect().bottom < view.clientHeight)) scrollTo(0, scrollY + sec.getBoundingClientRect().top);
  });
  use(name0, 0, ...first);
  layout();
  document.fonts.ready.then(layout);
})();
