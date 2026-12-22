/* Проигрыватель: по данным и времени решает, какой план показать, и рисует карточку целиком.
   Порядок планов и причины берёт из scene.js, рисунок из art.js. */
(root => {
const A = root.ART, { FW, FH, clamp, ease, push, text, box, fill, stroke, oval, lin, rad } = A, S = root.SCENE, R = root.RULES;
const VW = S.size.width - S.size.table; // ширина правой камеры; комната шире, чем видно
let c;

/** Спрайт рисуется своим контекстом: на это время подменяем и здешний c. */
const sprite = (key, x, y, w, h, draw) => A.sprite(key, x, y, w, h, ctx => { const old = c; c = ctx; draw(); c = old; });

/** Монтажёр одной карточки. Время подаётся снаружи, поэтому любой кадр можно повторить. */
class Director {
  constructor() { this.n = 0; this.u = 0; this.t = 0; this.event = null; this.state = null; this.done = false; this.seen = null; }
  step(dt, d) {
    const st = R.state(d), was = this.state;
    if (was && st.id !== was) { this.n = 0; this.u = 0; this.done = false; if (st.id === 'week0') this.fire('unmask'); }
    this.state = st.id;
    // Стоп-кадр: время стоит вместе с данными.
    if (st.pose === 'freeze') return;
    this.t += dt;
    if (this.event) { this.event.u += dt / S.events[this.event.id].seconds; if (this.event.u >= 1) this.event = null; return; }
    if (!st.phrases || this.done) return;
    this.u += dt / this.length(d);
    if (this.u >= 1) { this.u = 0; this.n++; if (st.once && this.n >= S.phrases[st.phrases].reduce((q, p) => q + p.shots.length, 0)) this.done = true; }
  }
  fire(id) { this.event = { id, u: 0 }; }
  length(d) { return R.state(d).once ? S.tempo[0].shot : R.tempo(d.pace).shot; }
  /** Что показать сейчас. */
  frame(d, wear) {
    const st = R.state(d), base = { state: st, svc: d.svc, wear: wear.id, t: this.t, ...R.plate(d), cam: 'wide', bad: [], tempo: S.tempo[0] };
    if (st.pose === 'bars') return { ...base, pose: 'bars' };
    if (this.event) { const id = this.event.id; return { ...base, event: id, pose: id === 'unmask' ? 'unmask' : 'cheer', u: this.event.u, does: S.events[id].name }; }
    if (st.phrases && !this.done) {
      const tempo = st.once ? S.tempo[0] : R.tempo(d.pace), shot = R.shot(st.phrases, this.n, wear), level = d.glitch ?? tempo.glitches;
      return { ...base, tempo, shot, tool: shot.tool, cam: shot.cam, u: this.u, bad: level && !shot.opening ? R.glitches(this.n, level) : [], does: shot.does };
    }
    if (st.pose === 'freeze') return { ...base, tool: 'fork', cam: 'mid', u: .52, still: true };
    return { ...base, pose: st.pose, cam: st.pose === 'idle' ? 'wide' : 'mid' };
  }
}

function film(f) {
  const cam = S.cameras[f.cam];
  push(() => {
    c.beginPath(); c.rect(0, 0, VW, FH); c.clip();
    if (f.pose === 'bars') return bars(f.t);
    push(() => {
      c.translate(VW / 2, FH / 2); if (cam.mirror) c.scale(-1, 1); if (cam.angle) c.rotate(cam.angle * Math.PI / 180);
      c.scale(cam.zoom, cam.zoom); const w = VW / 2 / cam.zoom, h = FH / 2 / cam.zoom; // камера не выезжает за край декорации
      c.translate(-clamp(cam.x, w - 30, FW - w + 30), -clamp(cam.y, h - 6, FH - h));
      A.setPiece(f);
    });
    grade(f);
  });
}
function bars(t) { ['#c9c9c9', '#c8c13a', '#45bdb8', '#45b34a', '#b549ad', '#bc3a36', '#3c4bb0'].forEach((q, i) => { c.fillStyle = q; c.fillRect(i * VW / 7, 0, VW / 7 + 1, 180); }); c.fillStyle = '#15181b'; c.fillRect(0, 180, VW, 90); c.fillStyle = 'rgba(8,10,12,.45)'; c.fillRect(0, 0, VW, FH); box(VW / 2 - 80, 92, 160, 62, 4); fill('#0b0d10'); text('НЕТ ДАННЫХ', VW / 2, 122, 20, '#f4efe4', 'center', 700); text('съёмка не началась', VW / 2, 141, 11, '#b9b2a4', 'center'); A.grain(t, .14); }
/** Плёнка поверх кадра. */
function grade(f) {
  const el = c.canvas, m = c.getTransform(), z = m.a;
  const strip = (y, h, dx) => c.drawImage(el, m.e, m.f + y * z, VW * z, h * z, dx, y, VW, h);
  if (f.bad.includes('melt')) for (let y = 0; y < FH; y += 3) strip(y, 3, Math.sin(y * .045 + f.t * 6) * 6);
  if (f.bad.includes('slices')) for (let i = 0; i < 5; i++) strip(Math.floor(30 + A.H(i + Math.floor(f.t * 6)) * 200), 5 + A.H(i + 4) * 9, (A.H(i + Math.floor(f.t * 6) + 30) - .5) * 34);
  push(() => { c.globalCompositeOperation = 'soft-light'; c.fillStyle = lin(0, 0, VW, FH, 'rgba(255,190,110,.5)', 'rgba(150,90,60,.22)', 'rgba(20,50,90,.45)'); c.fillRect(0, 0, VW, FH); });
  c.fillStyle = rad(VW / 2, FH / 2 - 6, 205, 'rgba(0,0,0,0)', 'rgba(0,0,0,0)', 'rgba(0,0,0,.12)', 'rgba(0,0,0,.68)'); c.fillRect(0, 0, VW, FH);
  A.grain(f.t, .13);
  if (f.bad.includes('slices')) push(() => { c.globalAlpha = .42; c.translate(VW / 2, 190); c.rotate(-.2); text('ЛИМИТСТОК', 0, 0, 30, '#fff', 'center', 800); });
  if (f.pose === 'gone') { c.fillStyle = 'rgba(8,10,22,.42)'; c.fillRect(0, 0, VW, FH); }
  if (f.still) { push(() => { c.globalCompositeOperation = 'saturation'; c.fillStyle = '#777'; c.fillRect(0, 0, VW, FH); }); c.fillStyle = 'rgba(12,14,18,.28)'; c.fillRect(0, 0, VW, FH); for (const x of [VW / 2 - 13, VW / 2 + 4]) { box(x, 116, 9, 34, 2); fill('rgba(255,255,255,.85)'); } }
}

const LOW = '#ff9184', INK = '#f7efdf', DIM = '#c3b59f', AMBER = '#ffc45c';
const pct = v => Math.round(v) + '%';
/** Шапка на всю карточку: чей это лимит, видно с первого взгляда. Цвет сервиса тот же, что в настройках виджета. */
function header(d, f) {
  const w = S.size.width, h = S.size.header, v = S.services[d.svc], { box: [x, y, size], d: outline } = EMBLEMS[d.svc];
  c.fillStyle = '#0d1113'; c.fillRect(0, 0, w, h); push(() => { c.globalAlpha = .3; c.fillStyle = lin(0, 0, w, 0, v.color, v.color, 'rgba(0,0,0,0)'); c.fillRect(0, 0, w, h); }); c.fillStyle = v.color; c.fillRect(0, h - 2, w, 2);
  push(() => { const k = 20 / size; c.translate(9, 4); c.scale(k, k); c.translate(-x, -y); c.fillStyle = { claude: '#D97757', codex: '#fff', ag: '#3186FF' }[d.svc]; c.fill(new Path2D(outline), 'evenodd'); });
  text(v.name, 36, 22.5, 24, '#fff', 'left', 800);
  if (d.working && d.pace >= .05 && f.state.phrases && !f.state.once) text(`-${d.pace.toFixed(1)}%/мин`, w - 9, 20, 14, INK, 'right', 600);
}
/** Левая часть: сверху числа и запасы, снизу вторая камера. Рука не выходит за её рамку и числа не закрывает. */
const CAM = 156;
function table(d, f) {
  const st = f.state, w = S.size.table, known = d.known, X = [58, 148];
  c.fillStyle = lin(0, 0, 0, CAM, '#1b2226', '#2b3233'); c.fillRect(0, 0, w, CAM);
  push(() => { c.beginPath(); c.rect(0, CAM, w, FH - CAM); c.clip(); c.translate(0, CAM); if (st.id === 'stale') c.globalAlpha = .55;
    if (A.plateCam({ ...f, known, u: f.uLeft ?? f.u }, w, FH - CAM) === 'cloche') push(() => { c.translate(w * .45, (FH - CAM) * .5); cloche(0, 0); }); });
  c.fillStyle = '#080a0c'; c.fillRect(0, CAM - 1, w, 2);
  push(() => { if (st.id === 'stale') c.globalAlpha = .55;
    push(() => { c.translate(X[0], 119); c.scale(.92, .92); bowl(0, 0, known ? d.week / 100 : 0, known ? d.weekEven / 100 : null); });
    push(() => { c.filter = 'blur(2px)'; oval(X[1], 119, 19, 4); fill('rgba(0,0,0,.5)'); }); push(() => { c.translate(X[1], 119); A.ketchupBottle(0, 0, known ? d.short / 100 : 0); if (known) even(18, -58 * d.shortEven / 100); }); });
  const num = (v, x) => { const low = known && v <= 10; text(known ? (low ? '! ' : '') + pct(v) : '--', x, 30, 27, low ? LOW : INK, 'center', 700); }; num(d.week, X[0]); num(d.short, X[1]);
  [['неделя', d.weekReset], ['5 часов', d.shortReset]].forEach(([name, reset], i) => { text(name, X[i], 134, 12, DIM, 'center', 400); text(known ? reset : '--', X[i], 148, 13, INK, 'center', 600); });
  const note = { nodata: ['Нет данных', LOW], week0: ['Неделя исчерпана', LOW], short0: ['Соус через ' + d.shortReset, LOW], stale: [`Данные ${Math.floor((d.age ?? 0) / 60)} мин назад`, AMBER], lowWeek: ['Неделя на исходе', LOW], lowShort: ['5 часов на исходе', LOW] }[st.id] ?? (d.short - R.plate(d).pasta * 100 >= 3 ? ['Неделя кончится раньше', AMBER] : ['', INK]);
  if (note[0]) { box(6, 250, w - 12, 16, 4); fill('rgba(12,8,5,.8)'); text(note[0], w / 2, 262, 12.5, note[1], 'center', 600); }
}
function even(x, y) { push(() => { c.setLineDash([3, 2.4]); c.beginPath(); c.moveTo(-x, y); c.lineTo(x, y); stroke('rgba(10,8,6,.8)', 3); stroke('#ffe9b0', 1.5); }); }
function bowl(x, y, level, ev) {
  const inner = () => { c.beginPath(); c.moveTo(x - 42, y - 62); c.bezierCurveTo(x - 41, y - 22, x - 26, y - 5, x - 15, y - 4); c.lineTo(x + 15, y - 4); c.bezierCurveTo(x + 26, y - 5, x + 41, y - 22, x + 42, y - 62); c.closePath(); };
  push(() => { c.filter = 'blur(3px)'; oval(x + 3, y, 34, 6); fill('rgba(0,0,0,.55)'); });
  oval(x, y - 62, 42, 9); fill('rgba(190,220,235,.13)'); inner(); fill(lin(x - 42, 0, x + 42, 0, 'rgba(210,235,245,.25)', 'rgba(200,225,240,.06)', 'rgba(200,225,240,.18)'));
  const top = y - 4 - 58 * level, half = 15 + 27 * Math.pow(level, .55);
  if (level > .004) { push(() => { inner(); c.clip(); c.beginPath(); c.rect(x - 50, top, 100, 80); c.clip(); c.translate(x, y); sprite('spaghetti', -48, -70, 96, 74, () => { c.fillStyle = '#a3661d'; c.fillRect(-48, -70, 96, 74); for (let i = 0; i < 150; i++) { const px = -46 + A.H(i) * 92, py = -68 + A.H(i + 200) * 70, r = 9 + A.H(i + 400) * 15, a = A.H(i + 600) * 6.3; A.strand(() => c.ellipse(px, py, r, r * .5, A.H(i + 800) * 1.2 - .6, a, a + 2 + A.H(i + 50) * 2.5), 'plain', 2.5); } }); });
    push(() => { c.beginPath(); c.ellipse(x, top, half, half * .2, 0, 0, 7); c.clip(); A.nest(x, top, half, half * .24, 'plain', 26, 5); }); }
  inner(); stroke('rgba(225,242,250,.75)', 1.2); oval(x, y - 62, 42, 9); stroke('rgba(235,248,255,.9)', 1.5); box(x - 17, y - 4, 34, 4.5, 2); fill(lin(x - 17, 0, x + 17, 0, '#e4f1f7', '#8fa5b0')); c.lineCap = 'round'; c.beginPath(); c.moveTo(x - 35, y - 47); c.bezierCurveTo(x - 32, y - 27, x - 26, y - 17, x - 21, y - 13); stroke('rgba(255,255,255,.6)', 2.6);
  if (ev != null) { const yy = y - 4 - 58 * ev, h = 15 + 27 * Math.pow(ev, .55); push(() => { c.translate(x, yy); even(h, 0); }); }
}
function cloche(x, y) { c.beginPath(); c.moveTo(x - 50, y + 4); c.bezierCurveTo(x - 50, y - 58, x + 50, y - 58, x + 50, y + 4); c.quadraticCurveTo(x, y + 20, x - 50, y + 4); c.closePath(); fill(lin(x - 50, y - 40, x + 50, y, '#f4f7f9', '#aab4bb', '#56616a', '#9aa5ad')); stroke('#39434a', .8); oval(x, y - 46, 6, 5); fill(lin(x - 6, 0, x + 6, 0, '#fff', '#66717a')); c.lineCap = 'round'; c.beginPath(); c.moveTo(x - 36, y - 12); c.quadraticCurveTo(x - 32, y - 32, x - 14, y - 39); stroke('rgba(255,255,255,.8)', 4); text('?', x + 8, y - 8, 26, 'rgba(25,32,38,.7)', 'center', 700); }

root.PLAYER = { Director,
  /** Рисует карточку 480 x 300 в canvas любого размера. */
  draw(el, d, f, wear) { c = el.getContext('2d'); A.use(c); const z = el.width / S.size.width; c.setTransform(z, 0, 0, z, 0, 0); c.filter = 'none'; c.globalAlpha = 1;
    push(() => { const top = S.size.header * z; c.setTransform(z, 0, 0, z, S.size.table * z, top); film(f); });
    push(() => { c.translate(0, S.size.header); push(() => { c.beginPath(); c.rect(0, 0, S.size.table, FH); c.clip(); table(d, f); }); c.fillStyle = '#080a0c'; c.fillRect(S.size.table - 1, 0, 3, FH); }); header(d, f); },
  /** Отдельный план для раскадровки. */
  still(d, wear, over) { return { state: R.state(d), svc: d.svc, wear: wear.id, t: 1.1, ...R.plate(d), cam: 'mid', bad: [], u: .59, uLeft: .24, tempo: S.tempo[0], ...over }; } };
})(globalThis);
