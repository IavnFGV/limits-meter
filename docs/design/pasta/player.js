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
      const zoom = 1 + (cam.zoom - 1) * .5; c.scale(zoom, zoom); const w = VW / 2 / zoom, h = FH / 2 / zoom; // колонка узкая, поэтому наезд вдвое слабее
      // камера не выезжает за край декорации
      c.translate(-clamp(cam.x, w - 30, FW - w + 30), -clamp(cam.y, h - 6, FH - h));
      A.setPiece(f);
    });
    grade(f);
  });
}
function bars(t) { ['#c9c9c9', '#c8c13a', '#45bdb8', '#45b34a', '#b549ad', '#bc3a36', '#3c4bb0'].forEach((q, i) => { c.fillStyle = q; c.fillRect(i * VW / 7, 0, VW / 7 + 1, 180); }); c.fillStyle = '#15181b'; c.fillRect(0, 180, VW, 90); c.fillStyle = 'rgba(8,10,12,.45)'; c.fillRect(0, 0, VW, FH); box(VW / 2 - 80, 92, 160, 62, 4); fill('#0b0d10'); text('НЕТ ДАННЫХ', VW / 2, 122, 19, '#f4efe4', 'center', 700); text('съёмка не началась', VW / 2, 141, 11, '#b9b2a4', 'center'); A.grain(t, .14); }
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
}
/** Главная часть. Слева столбик чисел, справа запасы друг над другом: соус капает сверху на вилку, вилка берёт из салатника. */
const SPOUT = { x: 220, y: 116, kx: 1.95, ky: 1.36 }, BOWL = { x: 220, y: 241, k: 1.42 }, EDGE = 148; // левее EDGE рука не рисуется никогда
function table(d, f) {
  const st = f.state, w = S.size.table, known = d.known, u = f.uLeft ?? f.u ?? 0, eats = !f.pose && !f.still && known;
  const flip = !!S.services[d.svc].flip, over = f => push(() => { if (flip) { c.translate(0, 246); c.scale(1, -1); } f(); }); // невесомость: вся посуда вверх дном, числа прямые
  const now = d.shown ?? d, week = known ? now.week / 100 : 0, short = known ? now.short / 100 : 0;
  c.fillStyle = lin(0, 0, 0, 220, '#171d20', '#2a3233'); c.fillRect(0, 0, w, FH);
  over(() => sprite('desk-' + f.wear, 0, 214, w, 56, () => { c.fillStyle = f.wear === 'space' ? lin(0, 214, 0, 270, '#6d7982', '#434d55') : f.wear === 'halloween' ? lin(0, 214, 0, 270, '#4b2c3b', '#1f101a') : lin(0, 214, 0, 270, '#613b20', '#3a2110'); c.fillRect(0, 214, w, 56); if (f.wear !== 'space') for (let i = 0; i < 24; i++) { const y = 216 + A.H(i) * 54; c.beginPath(); c.moveTo(-5, y); c.bezierCurveTo(90, y + 3 * A.H(i + 1), 200, y - 3 * A.H(i + 2), w + 5, y); stroke(`rgba(${i % 2 ? '20,8,2' : '235,175,115'},${.05 + A.H(i + 9) * .1})`, .9); } c.fillStyle = 'rgba(255,225,180,.3)'; c.fillRect(0, 214, w, 1); }));
  c.fillStyle = lin(0, 0, EDGE + 14, 0, '#1b2225', '#1b2225', '#1b2225', '#1b2225', 'rgba(27,34,37,0)'); c.fillRect(0, 0, EDGE + 14, 247); // под числами ровный фон
  over(() => {
    if (st.id === 'stale') c.globalAlpha = .55; if (!known) c.globalAlpha = .45;
    A.decor(f.wear, 163, 229);
    c.beginPath(); c.rect(EDGE, 0, w - EDGE, FH); c.clip();
    const pour = eats && short > .001 && f.tool !== 'bottle' && u > .3 && u < .41 ? Math.sin((u - .3) / .11 * Math.PI) : 0, shake = eats && f.tool === 'bottle' ? Math.sin(f.t * 26) * .04 : 0, dig = eats && f.tool !== 'bottle' && u > .15 && u < .3 ? Math.sin((u - .15) / .15 * Math.PI) : 0;
    const top = BOWL.y - (4 + 58 * week) * BOWL.k, rim = BOWL.y - 62 * BOWL.k;
    bowl(BOWL, Math.max(0, week - dig * .012), known ? d.weekEven / 100 : null, () => {
      if (f.event === 'refillWeek') push(() => { c.beginPath(); c.rect(BOWL.x - 58, SPOUT.y, 116, Math.max(0, top - SPOUT.y + 6)); c.clip(); c.translate(BOWL.x - 65, SPOUT.y); A.rainOf(u, 130, 120, 22); });
      if (eats) A.scoop({ ...f, u }, { x: BOWL.x, rim, top });
    });
    if (pour > .05) { const y1 = rim - 12; c.lineCap = 'round'; for (const [q, z, dx] of [['#7d1208', 7, 0], ['#d8341b', 5, 0], ['rgba(255,185,165,.7)', 1.2, -1.2]]) { c.beginPath(); c.moveTo(SPOUT.x + dx, SPOUT.y - 2); c.lineTo(SPOUT.x + dx + Math.sin(f.t * 20) * .8, y1); stroke(q, z * (.5 + .5 * pour)); } }
    // Держатель на стене и перевёрнутая бутылка: соус всегда у носика.
    c.fillStyle = '#4a555b'; c.fillRect(w - 38, 40, 38, 7); c.fillStyle = '#6c7980'; c.fillRect(w - 38, 40, 38, 2);
    push(() => { c.translate(SPOUT.x, SPOUT.y); c.rotate(Math.PI + shake); c.scale(SPOUT.kx * (1 - pour * .06), SPOUT.ky); A.ketchupBottle(0, 0, Math.max(0, short - pour * .008), true); if (known) even(18, 19 + 58 * d.shortEven / 100); });
    box(SPOUT.x - 38, 38, 76, 11, 3); fill(lin(0, 38, 0, 49, 'rgba(150,165,173,.95)', 'rgba(70,82,89,.95)')); 
  });
  if (!known) { text('?', SPOUT.x, flip ? 202 : 72, 40, 'rgba(255,255,255,.75)', 'center', 700); text('?', BOWL.x, flip ? 62 : 212, 40, 'rgba(255,255,255,.75)', 'center', 700); }
  c.fillStyle = 'rgba(255,255,255,.13)'; c.fillRect(12, 122, EDGE - 24, 1);
  const moves = d.working && known && st.id !== 'stale' && !st.pose;
  [['5 часов', d.short, now.short, d.shortReset, d.pace], ['неделя', d.week, now.week, d.weekReset, d.pace * S.share]].forEach(([name, told, value, reset, pace], i) => {
    const y = (flip ? 1 - i : i) * 121, low = known && told <= 10, ink = low ? LOW : '#fff';
    text((low ? '! ' : '') + name, 12, y + 15, 14, low ? LOW : DIM, 'left', 600);
    counter(known ? value : null, 8, y + 79, ink);
    text('сброс', 12, y + 97, 13, DIM, 'left', 400); text(known ? reset : '--', 51, y + 97, 13, INK, 'left', 600);
    if (moves) text(`-${pace.toFixed(pace < .1 ? 2 : 1)}%/мин`, 12, y + 113, 13, low ? LOW : AMBER, 'left', 600);
  });
  const excess = known ? [['Неделя', d.weekEven - d.week], ['5 часов', d.shortEven - d.short]].filter(q => q[1] >= 3).sort((a, b) => b[1] - a[1])[0] : null;
  const note = { nodata: ['Нет данных', LOW], week0: ['Неделя исчерпана до ' + d.weekReset, LOW], short0: ['Соус через ' + d.shortReset, LOW], stale: [`Данные ${Math.floor((d.age ?? 0) / 60)} мин назад`, AMBER], lowWeek: ['Неделя на исходе', LOW], lowShort: ['5 часов на исходе', LOW] }[st.id]
    ?? (d.short - R.plate(d).pasta * 100 >= 3 ? ['Неделя кончится раньше 5 часов', AMBER] : excess ? [`${excess[0]}: перерасход ${Math.round(excess[1])}%`, AMBER] : ['Расход в пределах графика', '#b9dca6']);
  c.fillStyle = 'rgba(10,8,6,.82)'; c.fillRect(0, 247, w, 23); text(note[0], w / 2, 263.5, 15, note[1], 'center', 600);
}
/** Счётчик, как на табло заправки: целые во всю высоту, десятые барабаном над знаком процента. */
function counter(v, x, y, ink) {
  if (v == null) return text('--', x, y, 84, ink, 'left', 700);
  const { whole, tenth, next, roll } = R.drum(v), size = whole > 99 ? 64 : 84;
  text(String(whole), x, y, size, ink, 'left', 700); const q = x + c.measureText(String(whole)).width + 1;
  if (whole < 100 && v > 0) {
    text('.', q, y - 32, 32, ink, 'left', 700);
    push(() => { c.beginPath(); c.rect(q + 8, y - 58, 22, 30); c.clip(); // цифра уходит вниз, следующая меньшая приходит сверху
      text(String(tenth), q + 9, y - 32 + roll * 30, 32, ink, 'left', 700); if (roll > 0) text(String(next), q + 9, y - 62 + roll * 30, 32, ink, 'left', 700); });
  }
  text('%', q + 1, y, 28, ink, 'left', 700);
}
function even(x, y) { push(() => { c.setLineDash([3, 2.4]); c.beginPath(); c.moveTo(-x, y); c.lineTo(x, y); stroke('rgba(10,8,6,.8)', 3); stroke('#ffe9b0', 1.5); }); }
/** between рисуется внутри посуды: за передним стеклом и передними макаронами. */
function bowl(at, level, ev, between) {
  const x = 0, y = 0, top = -4 - 58 * level, half = 15 + 27 * Math.pow(level, .55), strands = () => sprite('spaghetti', -48, -70, 96, 74, () => { c.fillStyle = '#a3661d'; c.fillRect(-48, -70, 96, 74); for (let i = 0; i < 150; i++) { const px = -46 + A.H(i) * 92, py = -68 + A.H(i + 200) * 70, r = 9 + A.H(i + 400) * 15, a = A.H(i + 600) * 6.3; A.strand(() => c.ellipse(px, py, r, r * .5, A.H(i + 800) * 1.2 - .6, a, a + 2 + A.H(i + 50) * 2.5), 'plain', 2.5); } });;
  const inner = () => { c.beginPath(); c.moveTo(x - 42, y - 62); c.bezierCurveTo(x - 41, y - 22, x - 26, y - 5, x - 15, y - 4); c.lineTo(x + 15, y - 4); c.bezierCurveTo(x + 26, y - 5, x + 41, y - 22, x + 42, y - 62); c.closePath(); };
  const scaled = f => push(() => { c.translate(at.x, at.y); c.scale(at.k, at.k); f(); });
  scaled(() => {
  push(() => { c.filter = 'blur(3px)'; oval(x + 3, y, 34, 6); fill('rgba(0,0,0,.55)'); });
  oval(x, y - 62, 42, 9); fill('rgba(190,220,235,.13)'); inner(); fill(lin(x - 42, 0, x + 42, 0, 'rgba(210,235,245,.25)', 'rgba(200,225,240,.06)', 'rgba(200,225,240,.18)'));
  if (level > .004) { push(() => { inner(); c.clip(); c.beginPath(); c.rect(x - 50, top, 100, 80); c.clip(); strands(); });
    push(() => { c.beginPath(); c.ellipse(x, top, half, half * .2, 0, 0, 7); c.clip(); A.nest(x, top, half, half * .24, 'plain', 26, 5); }); }
  });
  between();
  scaled(() => {
  if (level > .004) push(() => { inner(); c.clip(); c.beginPath(); c.moveTo(-50, top + 2); c.quadraticCurveTo(0, top + 2 + half * .34, 50, top + 2); c.lineTo(50, 10); c.lineTo(-50, 10); c.closePath(); c.clip(); strands(); });
  inner(); stroke('rgba(225,242,250,.75)', 1.2); oval(x, y - 62, 42, 9); stroke('rgba(235,248,255,.9)', 1.5); box(x - 17, y - 4, 34, 4.5, 2); fill(lin(x - 17, 0, x + 17, 0, '#e4f1f7', '#8fa5b0')); c.lineCap = 'round'; c.beginPath(); c.moveTo(x - 35, y - 47); c.bezierCurveTo(x - 32, y - 27, x - 26, y - 17, x - 21, y - 13); stroke('rgba(255,255,255,.6)', 2.6);
  if (ev != null) { const yy = y - 4 - 58 * ev, h = 15 + 27 * Math.pow(ev, .55); push(() => { c.translate(x, yy); even(h, 0); }); }
  });
}

root.PLAYER = { Director,
  /** Рисует карточку 480 x 300 в canvas любого размера. */
  draw(el, d, f, wear) { c = el.getContext('2d'); A.use(c); const z = el.width / S.size.width; c.setTransform(z, 0, 0, z, 0, 0); c.filter = 'none'; c.globalAlpha = 1;
    push(() => { const top = S.size.header * z; c.setTransform(z, 0, 0, z, S.size.table * z, top); film(f); });
    push(() => { c.translate(0, S.size.header); push(() => { c.beginPath(); c.rect(0, 0, S.size.table, FH); c.clip(); table(d, f); }); c.fillStyle = '#080a0c'; c.fillRect(S.size.table - 1, 0, 3, FH); }); header(d, f); },
  /** Отдельный план для раскадровки. */
  still(d, wear, over) { return { state: R.state(d), svc: d.svc, wear: wear.id, t: 1.1, ...R.plate(d), cam: 'mid', bad: [], u: .59, uLeft: .335, tempo: S.tempo[0], ...over }; } };
})(globalThis);
